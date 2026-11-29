using System; // 가격 추적 해시와 실행 오류
using System.Collections.Generic; // 뉴스 정의 목록
using ProjectGamma.Market; // 실제 거래일·계좌·시장 규칙

internal sealed record SimulationResult( // 캠페인별 확정 통계
    BotKind Kind, // 사용한 매매 전략
    int Seed, // 시장과 봇의 재현 시드
    CampaignOutcome Outcome, // 실제 캠페인 종료 유형
    BankruptcyReason Reason, // 실제 파산 원인
    int Day, // 최종 거래일
    long NetAssets, // 채무 차감 후 최종 순자산
    long DebtBalance, // 종료 시 남아 있는 원금
    long InterestPaid, // 캠페인 전체 이자 납부액
    int TradeCount, // 계좌의 실제 체결 수
    ulong Trace); // 시간·가격·주문·잔고의 재현값

internal static class MarketSimulation // 게임 규칙으로 완주하는 헤드리스 실행
{
    internal static SimulationResult Run(BotKind kind, int seed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains) // 단일 전략과 시드에 대한 캠페인 실행
    {
        var engine = CreateEngine(seed, definitions, chains); // 재사용하는 게임 데이터로 현재 시드의 시장 생성
        var campaign = new TradingCampaign(engine); // 보통 난이도의 초기 게임 규칙 사용
        var bot = new TradingBot(kind, seed, engine.Quotes.Count); // 시세 시드와 분리한 봇 상태 초기화
        var trace = 14695981039346656037UL; // FNV-1a 방식 추적값의 초기값
        while (!campaign.IsComplete) // 실제 상환·파산·만기까지 거래일 진행
        {
            if (engine.IsOpen) // 정규 시장에서 주문 가능한 구간 확인
            {
                if (!TryClear(campaign)) // 기존 자산으로 원금을 갚을 수 있는지 검사
                {
                    bot.Trade(campaign); // 현재 공개된 정보만으로 매매
                    campaign.AdvanceMinutes(MarketEngine.MinutesPerTick); // 다음 실제 10분봉과 정산 진행
                }
                trace = TraceStep(trace, campaign); // 이번 틱의 가격과 주문 상태 기록
                continue; // 상환·장 마감 또는 다음 장중 틱 확인
            }

            if (campaign.InterestPaymentAvailable) // 실제 이자 납부가 가능한 마감 확인
            {
                campaign.TryPayInterest(); // 현금과 강제 매도 경로로 월 이자 납부 시도
            }
            trace = TraceStep(trace, campaign); // 장 마감 이후 이자 납부 상태 기록
            if (!TryClear(campaign) && !campaign.TrySleep()) // 저녁 원금 상환 또는 정상 취침 처리
            {
                throw new InvalidOperationException($"{kind} 시드 {seed}의 {campaign.TradingDay}거래일 취침 실패"); // 날짜 전환 오류의 위치 표시
            }
        }
        var result = campaign.Result; // 게임이 확정한 캠페인 결과 사용
        return new SimulationResult(kind, seed, result.Outcome, result.Reason, result.Day, result.NetAssets, result.DebtBalance, campaign.TotalInterestPaid, result.TradeCount, TraceStep(trace, campaign)); // 원본 결산과 재현 지표 반환
    }

    internal static MarketEngine CreateEngine(int seed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains) // 게임과 같은 초기화에 이미 읽은 입력 사용
    {
        return new MarketEngine(new Random(seed), newsTimeline: new MarketNewsTimeline(seed, definitions, chains)); // 동일한 가격·뉴스·연속 이벤트 난수 연결
    }

    private static bool TryClear(TradingCampaign campaign) // 거래 비용까지 감당할 수 있을 때 원금 전액 상환
    {
        var debt = campaign.DebtBalance; // 이번 판단에 사용할 남은 원금
        var account = campaign.Account; // 주문과 잔액을 검증할 실제 계좌
        if (account.Cash >= debt) // 보유 주식을 팔 필요 없는 전액 상환 확인
        {
            return campaign.TryRepayDebt(debt); // 실제 채무 상환 처리
        }
        if (!campaign.Engine.IsOpen || account.TotalValue < debt) // 장중 청산 가능성과 평가액 검사
        {
            return false; // 아직 원금 전액을 낼 수 없는 상태
        }

        var cashAfterSales = account.Cash; // 지금 주식을 모두 팔았을 때의 잔고 계산
        for (var index = 0; index < campaign.Engine.Quotes.Count; index++) // 순자산으로 상환 전에 실제 매도 비용 점검
        {
            var shares = TradingBot.SellableQuantity(account, index); // 현재 시장가로 낼 수 있는 수량
            if (shares > 0) // 보유 주식이 있는 종목 확인
            {
                var preview = account.PreviewMarketOrder(OrderSide.Sell, index, shares); // 수수료와 세금을 반영한 예상 매도 가격
                cashAfterSales += preview.CashAfter - account.Cash; // 종목별 예상 순매도액 누적
            }
        }
        if (cashAfterSales < debt) // 매도 시 원금보다 가용 현금이 적은지 확인
        {
            return false; // 상환할 수 있을 때까지 보유 유지
        }

        for (var index = 0; index < campaign.Engine.Quotes.Count && account.Cash < debt; index++) // 상환할 현금이 충분할 때까지만 확인
        {
            TradingBot.SellAll(account, index); // 보유량의 실제 시장가 매도
        }
        return campaign.TryRepayDebt(debt); // 자산 배분 변경 후 실제 전액 상환
    }

    private static ulong TraceStep(ulong trace, TradingCampaign campaign) // 시간·가격·잔고·거래 상태의 순서 비교
    {
        trace = Mix(trace, campaign.TradingDay); // 거래일 추가
        trace = Mix(trace, campaign.Engine.TickCount); // 현재 거래일의 진행 틱 추가
        trace = Mix(trace, campaign.Account.Cash); // 체결과 납부 이후 가용 현금 추가
        trace = Mix(trace, campaign.Account.TradeHistory.Count); // 체결 건수의 현재 누계 추가
        trace = Mix(trace, campaign.DebtBalance); // 실제 상환 후 원금 추가
        trace = Mix(trace, campaign.TotalInterestPaid); // 실제 이자 납부 누계 추가
        for (var index = 0; index < campaign.Engine.Quotes.Count; index++) // 모든 종목의 현재 시세와 주문 결과 확인
        {
            trace = Mix(trace, campaign.Engine.Quotes[index].Price); // 현재 가격 추가
            trace = Mix(trace, campaign.Account.GetShares(index)); // 체결 후 보유량 추가
        }
        return trace; // 현재까지의 순서와 값에 대한 추적값 반환
    }

    private static ulong Mix(ulong trace, long value) => unchecked((trace ^ (ulong)value) * 1099511628211UL); // 숫자를 64비트 추적값에 추가
}
