using System; // 가격 판정용 난수와 실패 알림
using ProjectGamma.Market; // 실제 게임 시장·계좌·캠페인

internal static class RankUnlockChecks // 단계별 등급 해금과 실제 주문 검증
{
    internal static void Run() // 다섯 등급 경계와 추가 기능 검증
    {
        var thresholds = new[] { 5000000L, 20000000L, 50000000L, 100000000L, 200000000L }; // 기획서의 누적 실현수익 기준
        for (var index = 0; index < thresholds.Length; index++) // D부터 S까지 직전과 정확한 경계 확인
        {
            Require((int)StockCatalog.EarnedRank(thresholds[index] - 1) == index && (int)StockCatalog.EarnedRank(thresholds[index]) == index + 1, "등급 실현수익 경계 불일치"); // 문턱 전후의 계좌 등급 비교
        }
        Require(StockCatalog.EarnedRank(-1) == StockUnlockRank.E && StockCatalog.EarnedRank(0) == StockUnlockRank.E, "기본 E등급 경계 불일치"); // 초기와 손실의 기본 등급
        CheckAlertAndFees(); // 실제 A·S 매매와 선행 알림 확인
        CheckLimitOrders(); // D등급 지정가 자금 확보와 틱별 처리 확인
        Console.WriteLine("Day 29 등급 경계, A·S 수수료·알림·유지, D 지정가 접수·체결·취소 검증 통과"); // 실제 검증 결과
    }

    private static void CheckAlertAndFees() // 실제 수익을 낸 계좌에서 A와 S 및 한 틱 예고 검증
    {
        var random = new MarketMoveRandom(); // 통제된 상승세와 하락세
        var early = new MarketNews("DBEN", "알림 시험 기사", MarketNewsSource.Disclosure, 15, 0.05d); // 15틱에 발행하는 시험 기사
        var campaign = new TradingCampaign(new MarketEngine(random, new[] { early }), startingCash: 500000000L); // 실체결 후 A를 검증할 초기 조건
        var account = campaign.Account; // 수수료와 실현 등급을 함께 확인할 계좌
        var shares = BuyMaximum(campaign); // 평가 수익 시험에 쓸 실제 매수
        campaign.AdvanceMinutes(100); // 가격을 상한가까지 진행
        Require(account.Rank == StockUnlockRank.E, "미실현 이익으로 등급 해금"); // 보유 주식의 평가 이익을 제외
        campaign.AdvanceMinutes(40); // 기사 공개 바로 전 틱까지 이동
        Require(campaign.GetEarlyNewsAlert() == null, "A 미만의 선행 알림 노출"); // E등급이 보지 못하는 바로 다음 기사
        Sell(campaign, shares); // 처음으로 큰 이익 실현
        Require(account.Rank == StockUnlockRank.A && account.FeeRate == 0.0005m, "A등급 승급 또는 수수료 불일치"); // 실현 수익으로 A 혜택 적용
        Require(campaign.GetEarlyNewsAlert()?.Headline == early.Headline && campaign.Engine.PublishedNews.Count == 0, "한 틱 예고 또는 원래 발행 시각 불일치"); // 실제 발행을 바꾸지 않은 조기 열람
        campaign.AdvanceMinutes(10); // 예정 기사 한 틱 진행
        Require(campaign.GetEarlyNewsAlert() == null && campaign.Engine.PublishedNews.Count == 1, "공개 후 선행 알림 중복"); // 조기 보기와 발행 기사 구분
        var feeTrade = account.ExecuteMarketOrder(OrderSide.Buy, 0, 10, confirmed: true); // A등급 이후 실제 체결
        Require(feeTrade.Fee == Math.Round(feeTrade.Amount * 0.0005m, MidpointRounding.AwayFromZero), "실제 A등급 매수 수수료 불일치"); // 선언 값과 체결 원장의 수수료 비교
        Sell(campaign, 10); // 다음 날 수익을 내기 전에 잔여 시험 주식 정리
        campaign.AdvanceMinutes(240); // 당일 남은 24틱 마감
        Require(campaign.TrySleep(), "S 검증의 다음 거래일 실패"); // 정상 취침으로 시가 시작
        shares = BuyMaximum(campaign); // 새 장에서 실제 매수
        campaign.AdvanceMinutes(380); // 두 번째 날의 실제 가격 상승
        Sell(campaign, shares); // 누적 수익 2억원 이상 실현
        Require(account.Rank == StockUnlockRank.S && account.FeeRate == 0.0005m && account.RankTitle.Length > 0, "S등급·칭호·A 수수료 유지 불일치"); // S 표시와 혜택 상속 확인
        campaign.AdvanceMinutes(10); // 두 번째 날 마감
        Require(campaign.TrySleep(), "손실 후 등급 유지 검증의 다음 거래일 실패"); // 실현 손실을 낼 새 장
        shares = BuyMaximum(campaign); // 하락 전 시장가 매수
        random.Falling = true; // 하락 가격 입력으로 전환
        campaign.AdvanceMinutes(380); // 현재 투자에 손실 발생
        Sell(campaign, shares); // 하락 후 손실 실현
        Require(account.RealizedProfit < 200000000L && account.Rank == StockUnlockRank.S && account.FeeRate == 0.0005m, "실현 손실 뒤 최고 등급이 내려감"); // 이미 연 등급과 혜택 유지
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 1, 1000, out _).Error == MarketOrderError.None, "종료 전에 대기할 주문 접수 실패"); // 낮은 가격에 도달하지 않을 대기 주문 등록
        Require(campaign.TryRepayDebt(campaign.DebtBalance) && account.ReservedCash == 0 && account.LimitOrders.Count == 0, "장중 원금 상환 뒤 준비금 유지"); // 캠페인 종료에서 남은 주문의 반환
    }

    private static void CheckLimitOrders() // 지정가 매수·매도와 장 마감 자산 반환 검증
    {
        var random = new MarketMoveRandom(); // 등급을 올린 뒤 방향을 바꿀 시험 시세
        var campaign = new TradingCampaign(new MarketEngine(random), startingCash: 40000000L); // 첫날에 D를 달성할 실제 거래 캠페인
        var account = campaign.Account; // 같은 계좌에서 자산 이동을 비교
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 1, 35000, out _).Error == MarketOrderError.LimitLocked, "E등급에서 지정가 허용"); // 계좌의 D등급 제한 검증
        var shares = BuyMaximum(campaign); // D 승급용 시장가 매수
        campaign.AdvanceMinutes(380); // 첫 거래일에 실제 가격 상승
        Sell(campaign, shares); // 수익을 확정해 D 도달
        Require(account.Rank == StockUnlockRank.D, "D등급 진입 조건 불일치"); // 지정가 기능이 열리는 최소 등급
        campaign.AdvanceMinutes(10); // 마감 이후 지정가 제출 제한 확인
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 1, 1000, out _).Error == MarketOrderError.MarketClosed, "장 마감 지정가 허용"); // 시가 예약과 지정가의 접수 시간 분리
        Require(campaign.TrySleep(), "지정가 검증 장 개장 실패"); // 실제 다음 날의 시가 생성

        var open = campaign.Engine.Quotes[0].Price; // 장중 주문의 현재 종목 가격
        var cash = account.Cash; // 첫 지정가 전 가용 현금
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 2, 0, out var rejectedId).Error == MarketOrderError.InvalidLimitPrice && rejectedId == 0, "0원 지정가 접수 또는 번호 발급"); // 잘못된 가격은 자산과 목록을 변경하지 않음
        var pending = campaign.PlaceLimitOrder(OrderSide.Buy, 0, 2, open - 1, out var buyId); // 현 시세보다 낮은 가격에 매수 대기
        Require(pending.Error == MarketOrderError.None && pending.Amount + pending.Fee == account.ReservedCash && account.Cash + account.ReservedCash == cash, "지정가 매수 준비금 불일치"); // 보유 현금을 이중 사용하지 못하도록 확보
        Require(campaign.CancelReservedOrder(buyId) && !campaign.CancelReservedOrder(buyId) && account.Cash == cash, "지정가 매수 취소 또는 이중 반환"); // 기존 주문 취소 경로로 지정가 해제
        var fill = campaign.PlaceLimitOrder(OrderSide.Buy, 0, 3, open + 1, out _); // 현재 더 좋은 가격에 즉시 매수할 수 있는 주문
        Require(fill.UnitPrice == open && account.GetShares(0) == 3 && account.ReservedCash == 0 && LastTrade(account).Kind == MarketTradeKind.Limit, "지정가 즉시 체결 가격 또는 분류 불일치"); // 지정가보다 유리한 현재 매수가로 원장 반영
        Require(campaign.PlaceLimitOrder(OrderSide.Sell, 0, 2, open + 1, out _).Error == MarketOrderError.None && account.GetAvailableShares(0) == 1, "지정가 매도 수량 확보 실패"); // 중복 매도할 수 없도록 두 주 묶기
        Require(campaign.PlaceLimitOrder(OrderSide.Sell, 0, 2, open + 1, out _).Error == MarketOrderError.InsufficientShares, "지정가 매도 수량 이중 사용"); // 이미 묶인 주식은 다음 매도 불가
        campaign.AdvanceMinutes(10); // 가격이 제한을 넘어 오르는 실제 틱
        Require(account.GetShares(0) == 1 && account.LimitOrders.Count == 0 && LastTrade(account).UnitPrice == campaign.Engine.Quotes[0].Price, "시세 도달 후 지정가 매도 미체결"); // 해당 틱의 가격으로 전량 체결

        random.Quiet = true; // 종가 직전까지 가격을 고정
        campaign.AdvanceMinutes(370); // 남은 장을 마감 직전까지 진행
        var finalPrice = campaign.Engine.Quotes[0].Price; // 38틱의 마지막 장중 가격
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 1, finalPrice - 1, out _).Error == MarketOrderError.None, "종가에 체결할 주문 접수 실패"); // 마지막 틱에서만 유효해질 지정가
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 1, 1000, out _).Error == MarketOrderError.None, "마감 취소할 지정가 접수 실패"); // 시세가 도달할 수 없는 매수 대기
        random.Quiet = false; // 마지막 틱에서만 가격 변경
        random.Falling = true; // 종가에 하락을 발생시켜 첫 주문 체결
        campaign.AdvanceMinutes(10); // 종가 체결과 미체결 취소 처리
        Require(account.LimitOrders.Count == 0 && account.ReservedCash == 0 && account.GetShares(0) == 2 && LastTrade(account).Timestamp.Minute == 930, "종가 체결 또는 마감 주문 반환 실패"); // 종가 체결 원장과 남은 준비금 확인
    }

    private static int BuyMaximum(TradingCampaign campaign) // 실제 수수료를 고려한 전체 가용 시장가 매수
    {
        var account = campaign.Account; // 수수료와 현금이 있는 실제 계좌
        var shares = (int)(account.Cash / (campaign.Engine.Quotes[0].Price * (1m + account.FeeRate))); // 가용 현금 내의 정수 주식 수
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, shares, confirmed: true).Error == MarketOrderError.None, "시장가 매수 실패"); // 실제 체결의 성공 확인
        return shares; // 이후 실현 매도에 사용할 매수 수량
    }

    private static void Sell(TradingCampaign campaign, int shares) => Require(campaign.Account.ExecuteMarketOrder(OrderSide.Sell, 0, shares, confirmed: true).Error == MarketOrderError.None, "실현수익 시험 매도 실패"); // 정상 시장가 매도로 등급 변화

    private static MarketTrade LastTrade(MarketAccount account) => account.TradeHistory[account.TradeHistory.Count - 1]; // 가장 최근 실제 체결 원장

    private static void Require(bool condition, string message) // 실제 결과의 검증 실패 전달
    {
        if (!condition) // 기대 조건과 실제 결과 비교
        {
            throw new InvalidOperationException(message); // 재현할 수 있는 실패 내용 출력
        }
    }

    private sealed class MarketMoveRandom : Random // 상승, 정지, 하락을 재현하는 가격 난수
    {
        private int draws; // 정규 난수의 각도와 반지름 구분
        internal bool Quiet { get; set; } // 충격이 없는 상태
        internal bool Falling { get; set; } // 하락 시간을 위한 각도 선택

        public override double NextDouble() => Quiet ? 0d : Falling && draws++ % 2 == 1 ? 0.5d : 0.999999d; // 틱별 가격 방향을 재현할 고정 입력
    }
}
