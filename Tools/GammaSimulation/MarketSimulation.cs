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
    internal static SimulationResult Run(BotKind kind, int seed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains, CampaignDifficulty difficulty = CampaignDifficulty.Normal, MarketNewsTimeline sharedTimeline = null) // 단일 전략과 시드에 대한 캠페인 실행
    {
        var engine = CreateEngine(seed, definitions, chains, difficulty, sharedTimeline); // 재사용하는 게임 데이터로 현재 시드의 시장 생성
        var campaign = new TradingCampaign(engine); // 시세와 동일한 난이도의 초기 경제 규칙 사용
        var bot = new TradingBot(kind, seed, engine.Quotes.Count); // 시세 시드와 분리한 봇 상태 초기화
        var trace = 14695981039346656037UL; // FNV-1a 방식 추적값의 초기값
        while (!campaign.IsComplete) // 실제 상환·파산·만기까지 거래일 진행
        {
            if (engine.IsOpen) // 정규 시장에서 주문 가능한 구간 확인
            {
                var beforeBanking = campaign.TimeOfDay; // 향후 주문을 낼 수 있는 시점인지 판별할 기준
                if (!TryClear(campaign) && campaign.TimeOfDay == beforeBanking && !TryVisitBankToPayInterest(campaign)) // 금융 업무로 이미 지나간 거래 시점과 이자 방문 확인
                {
                    bot.Trade(campaign); // 현재 공개된 정보만으로 매매
                    campaign.AdvanceMinutes(MarketEngine.MinutesPerTick); // 다음 실제 10분봉과 정산 진행
                }
                trace = TraceStep(trace, campaign); // 이번 틱의 가격과 주문 상태 기록
                continue; // 상환·장 마감 또는 다음 장중 틱 확인
            }

            if (campaign.CanPayInterest(BankingChannel.Internet)) // 마감 뒤 인터넷뱅킹으로 낼 수 있는 이자 확인
            {
                campaign.TryPayInterest(BankingChannel.Internet); // 10분과 수동 납부 정책을 적용한 월 이자 처리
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

    internal static MarketEngine CreateEngine(int seed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains, CampaignDifficulty difficulty = CampaignDifficulty.Normal, MarketNewsTimeline sharedTimeline = null) // 게임과 같은 초기화에 이미 읽은 입력 사용
    {
        return new MarketEngine(new Random(seed), newsTimeline: sharedTimeline ?? new MarketNewsTimeline(seed, definitions, chains), difficulty: difficulty); // 동일한 가격·뉴스·연속 이벤트 난수 연결
    }

    private static bool TryClear(TradingCampaign campaign) // 거래 비용까지 감당할 수 있을 때 원금 전액 상환
    {
        var debt = campaign.DebtBalance; // 이번 판단에 사용할 남은 원금
        var account = campaign.Account; // 주문과 잔액을 검증할 실제 계좌
        var useInternet = campaign.CanUseBanking(BankingChannel.Internet); // 현재 방에서 인터넷뱅킹을 여는 조건
        if (!useInternet && !campaign.PreviewOuting(OutingPlace.Bank).CanStart) // 원금 납부에 이용할 수 있는 금융 경로 확인
        {
            return false; // 현재는 상환 없이 시장 또는 취침 진행
        }
        if (account.Cash >= debt) // 보유 주식을 팔 필요 없는 전액 상환 확인
        {
            return RepayThroughChannel(campaign, debt, useInternet); // 은행 또는 인터넷을 통한 실제 원금 상환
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
        return RepayThroughChannel(campaign, debt, useInternet); // 매도 뒤 현재 허용된 경로로 전액 상환
    }

    private static bool TryVisitBankToPayInterest(TradingCampaign campaign) // 온라인 거래를 쓸 수 없는 봇의 월 이자 방문
    {
        if (!campaign.InterestPaymentAvailable || campaign.InternetBankingUnlocked || campaign.DayOfMonth != TradingCampaign.InterestDueDay) // 최종 납부일에 은행으로 가야 하는 계좌 확인
        {
            return false; // 시장에서 매매를 계속할 수 있는 상태
        }
        var plan = campaign.PreviewOuting(OutingPlace.Bank); // 은행에 들러 폐점 전 업무를 마칠 일정
        if (!plan.CanStart || plan.VisitEndMinute + MarketEngine.MinutesPerTick <= plan.Place.ClosingMinute || !campaign.TryStartOuting(OutingPlace.Bank)) // 마감 전에 도착할 수 있는 마지막 장중 틱 확인
        {
            return false; // 아직 기다리거나 방문 가능한 시간을 지난 상태
        }
        campaign.TryPayInterest(BankingChannel.Bank); // 실제 은행 창구의 이자 수납과 부족 자산 처리
        ReturnFromBank(campaign); // 남은 업무 시간과 귀가 중의 장 마감 반영
        return true; // 외출로 진행된 장중 틱을 매매에서 제외
    }

    private static bool RepayThroughChannel(TradingCampaign campaign, long amount, bool useInternet) // 원금 상환에 필요한 온라인 시간 또는 은행 방문 적용
    {
        if (useInternet) // 방에서 현재 사용할 수 있는 인터넷뱅킹 확인
        {
            return campaign.TryRepayDebt(BankingChannel.Internet, amount); // 온라인 10분 뒤 원금 전액 지급
        }
        if (!campaign.TryStartOuting(OutingPlace.Bank)) // 영업 중인 은행까지 실제 이동 확인
        {
            return false; // 방문할 수 없는 시점에는 상환 보류
        }
        var paid = campaign.TryRepayDebt(BankingChannel.Bank, amount); // 은행에서만 원금 전액 지급
        ReturnFromBank(campaign); // 캠페인이 계속될 때 방으로 돌아오기
        return paid; // 은행 창구의 상환 또는 실패 결과 전달
    }

    private static void ReturnFromBank(TradingCampaign campaign) // 결산으로 끝나기 전 은행 방문을 마치는 공통 처리
    {
        if (!campaign.IsComplete && !campaign.TryReturnFromOuting()) // 진행 중 캠페인의 실제 귀가 검증
        {
            throw new InvalidOperationException($"{campaign.TradingDay}거래일 은행 방문 후 귀가 실패"); // 다음 매매 전 위치 오류 전달
        }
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
