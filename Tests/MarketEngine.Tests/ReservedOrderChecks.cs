using System; // 고정 시세 입력과 검증 예외
using ProjectGamma.Market; // 실제 캠페인과 주문 모델

internal static class ReservedOrderChecks // 예약 주문 접수·취소·체결 검증
{
    internal static void Run() // 예약 주문 검사 실행
    {
        CheckEntryGuards(); // 권한, 시간 및 주문 입력 조건
        CheckBuyReservationAndCancel(); // 자금 묶기와 한 번만 반환
        CheckSellReservationAndCancel(); // 보유량 중복 예약 차단
        CheckOpeningFillsAndRelease(); // 시가 전량 체결과 차액 반환
        CheckLateWakeAndFinalDay(); // 늦잠과 마지막 날 경계
        Console.WriteLine("예약 주문 검증 5개 통과"); // 예약 주문 검사 결과
    }

    private static void CheckEntryGuards() // 잠긴 계좌와 장중 주문 접수 제한
    {
        var campaign = new TradingCampaign(42); // 기본 E등급 계좌
        campaign.AdvanceMinutes(390); // 폐장 진행
        Require(campaign.PreviewReservedOrder(OrderSide.Buy, 0, 1).Error == MarketOrderError.ReservationLocked, "C등급 이전의 예약 주문 허용"); // 닫힌 기능의 접수 차단
        var eligible = ReachRankC(out _); // 실제 매도로 C등급 달성
        Require(eligible.PreviewReservedOrder(OrderSide.Buy, 0, 1).Error == MarketOrderError.ReservationMarketOpen, "장중 예약 주문 허용"); // 즉시 시장가와 예약 접수 시간 분리
        eligible.AdvanceMinutes(10); // 다음 날이 있는 저녁으로 전환
        Require(eligible.PreviewReservedOrder(OrderSide.Buy, -1, 1).Error == MarketOrderError.UnknownStock, "존재하지 않는 예약 종목 허용"); // 종목 검증 공유
        Require(eligible.PreviewReservedOrder(OrderSide.Buy, 5, 1).Error == MarketOrderError.StockLocked, "잠긴 예약 종목 허용"); // 예약도 종목 해금 적용
        Require(eligible.PreviewReservedOrder(OrderSide.Buy, 0, 0).Error == MarketOrderError.InvalidQuantity, "0주 예약 허용"); // 수량 검증 공유
    }

    private static void CheckBuyReservationAndCancel() // 준비금과 가용 잔고 분리
    {
        var campaign = ReachRankC(out _); // 예약 가능한 계좌 준비
        campaign.AdvanceMinutes(10); // 장 마감
        var account = campaign.Account; // 자금 예약 검증에 사용할 계좌
        var cash = account.Cash; // 접수 전 사용 가능 현금
        var value = account.GetAccountValue(); // 접수 전 총평가액
        var close = campaign.Engine.Quotes[0].Price; // 전일 종가
        var amount = close * 103L / 100L * 3L; // 가능한 최대 시가의 3주 원금
        var expected = amount + (long)Math.Round(amount * 0.001m, MidpointRounding.AwayFromZero); // 최대 시가와 C등급 수수료 포함 준비금
        Require(campaign.PlaceReservedOrder(OrderSide.Buy, 0, 3, out var id).Error == MarketOrderError.None && id > 0, "예약 매수 접수 실패"); // 유효한 예약과 고유 ID 확인
        Require(account.Cash == cash - expected && account.ReservedCash == expected && account.GetAccountValue() == value, "가용 현금·준비금·총평가액 불일치"); // 예약 후 자산은 그대로 확인
        Require(!account.TryDebit(account.Cash + 1) && campaign.PreviewReservedOrder(OrderSide.Buy, 0, int.MaxValue).Error == MarketOrderError.InsufficientCash, "묶인 예산 사용 허용"); // 기존 비용과 다음 주문의 준비금 보호
        Require(campaign.CancelReservedOrder(id) && !campaign.CancelReservedOrder(id), "예약 매수 취소 또는 중복 반환 오류"); // 한 번만 취소
        Require(account.Cash == cash && account.ReservedCash == 0 && account.ReservedOrders.Count == 0, "취소한 매수의 현금 복원 실패"); // 예약 풀림 확인
    }

    private static void CheckSellReservationAndCancel() // 같은 보유 주식의 중복 예약 차단
    {
        var campaign = ReachRankC(out _); // 예약 가능한 계좌 준비
        campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 3, confirmed: true); // 예약할 보유 주식 준비
        campaign.AdvanceMinutes(10); // 장 마감
        var account = campaign.Account; // 보유량 확인
        Require(campaign.PlaceReservedOrder(OrderSide.Sell, 0, 2, out var id).Error == MarketOrderError.None, "보유 수량 범위의 매도 예약 실패"); // 유효한 매도 접수
        Require(account.GetShares(0) == 3 && account.GetAvailableShares(0) == 1, "보유량과 예약 수량 분리 실패"); // 체결 전에 실제 보유 주식 유지
        Require(campaign.PlaceReservedOrder(OrderSide.Sell, 0, 2, out _).Error == MarketOrderError.InsufficientShares, "묶인 주식을 이중으로 예약"); // 남은 한 주의 한도 확인
        Require(campaign.CancelReservedOrder(id) && account.GetAvailableShares(0) == 3, "취소한 매도 수량의 반환 실패"); // 한 번 취소한 수량 즉시 가용
    }

    private static void CheckOpeningFillsAndRelease() // 실제 시가와 접수 순서를 검증
    {
        var campaign = ReachRankC(out var random); // 임의의 실현 손익 대신 실제 매도한 계좌
        var account = campaign.Account; // 공통 원가와 잔고 모델
        account.ExecuteMarketOrder(OrderSide.Buy, 0, 3, confirmed: true); // 매도 예약의 사전 보유량
        campaign.AdvanceMinutes(10); // 장 마감
        var cash = account.Cash; // 접수 전 계좌 가용 잔고
        var sell = campaign.PlaceReservedOrder(OrderSide.Sell, 0, 2, out var sellId); // 먼저 접수한 예약 매도
        var buy = campaign.PlaceReservedOrder(OrderSide.Buy, 1, 3, out var buyId); // 두 번째 예약 매수
        Require(sell.Error == MarketOrderError.None && buy.Error == MarketOrderError.None && sellId < buyId, "예약 번호의 접수 순서 오류"); // FIFO 처리에 사용할 접수 번호
        random.NextValue = 0.5d; // 갭 0을 만들어 매수 차액 반환 검증
        Require(campaign.TrySleep(), "예약 주문을 둔 상태에서 다음 날 개장 실패"); // 정상 취침 경로
        var openingSell = campaign.Engine.Quotes[0].Price; // 실제 매도 체결 단가
        var openingBuy = campaign.Engine.Quotes[1].Price; // 실제 매수 체결 단가
        var fills = account.OpeningFills; // 이번 개장에 기록된 체결 결과
        Require(fills.Count == 2 && fills[0].Order.Id == sellId && fills[1].Order.Id == buyId && fills[0].Result.UnitPrice == openingSell && fills[1].Result.UnitPrice == openingBuy, "체결 순서 또는 시가 불일치"); // 같은 시가에서 차례대로 체결
        var logged = account.TradeHistory[account.TradeHistory.Count - 1]; // 예약 매수의 실제 체결 원장
        Require(logged.Kind == MarketTradeKind.OpeningReservation && logged.Timestamp.Day == campaign.TradingDay && logged.Timestamp.Minute == 540 && logged.UnitPrice == openingBuy, "시가 예약 원장의 체결 시간 또는 단가 불일치"); // 접수 시각과 개장 체결 시각 구분
        Require(account.Cash == cash + 2L * openingSell - 3L * openingBuy - fills[0].Result.Fee - fills[0].Result.Tax - fills[1].Result.Fee && buy.Amount > 3L * openingBuy && account.ReservedCash == 0, "실제 매수 대금과 예약 차액 반환 불일치"); // 실제 비용과 준비금 차액 반환 확인
        Require(account.GetShares(0) == 1 && account.GetShares(1) == 3 && account.ReservedOrders.Count == 0 && !campaign.CancelReservedOrder(buyId), "체결 뒤 보유량, 대기열 또는 취소 상태 오류"); // 중복 체결·취소 방지
        campaign.AdvanceMinutes(10); // 첫 장중 틱
        Require(account.GetShares(1) == 3 && account.OpeningFills.Count == 2, "장중에 예약 주문이 다시 체결됨"); // 09시 한 번 체결 확인
    }

    private static void CheckLateWakeAndFinalDay() // 09시 예약 후 10시 지각 기상 처리
    {
        var campaign = ReachRankC(out _); // 예약 기능 사용 가능한 계좌
        var account = campaign.Account; // 수량과 시가 확인
        campaign.AdvanceMinutes(10); // 장 마감
        Require(campaign.PlaceReservedOrder(OrderSide.Buy, 4, 1, out _).Error == MarketOrderError.None, "셀리언바이오의 예약 접수 실패"); // 해금된 종목에 접수
        campaign.AdvanceMinutes(510); // 자정 강제 취침으로 10시까지 진행
        Require(campaign.LateWake && campaign.Engine.TickCount == 6 && account.GetShares(4) == 1 && account.OpeningFills[0].Result.UnitPrice == campaign.Engine.GetCandles(4)[0].Open, "늦잠에서 09시 예약 체결 누락"); // 늦잠 틱보다 먼저 시가에 체결
        while (!campaign.IsComplete) // 마지막 거래일 정산까지 진행
        {
            campaign.AdvanceMinutes(390); // 장 마감까지 진행
            campaign.TrySleep(); // 정산 다음 날 열기
        }
        Require(campaign.PlaceReservedOrder(OrderSide.Buy, 0, 1, out _).Error == MarketOrderError.ReservationFinalDay && account.ReservedCash == 0, "마지막 날 이후 예약 접수"); // 다음 거래일이 없을 때 준비금 손실 차단
    }

    private static TradingCampaign ReachRankC(out RallyRandom random) // 검증용 시장에서 실제 체결로 C등급 달성
    {
        random = new RallyRandom(); // 강한 상승이 재현되는 시장
        var campaign = new TradingCampaign(new MarketEngine(random)); // 정상 게임 캠페인
        for (var day = 1; day <= 15; day++) // 실제 거래를 반복하여 실현 수익 누적
        {
            var quantity = (int)(campaign.Account.Cash / (campaign.Engine.Quotes[0].Price * (1m + campaign.Account.FeeRate))); // 수수료까지 감안한 수량
            campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, quantity, confirmed: true); // 매수로 보유량 생성
            campaign.AdvanceMinutes(380); // 폐장 직전까지 가격 상승 적용
            campaign.Account.ExecuteMarketOrder(OrderSide.Sell, 0, quantity, confirmed: true); // 매도로 실현 수익 달성
            if (campaign.Account.Rank == StockUnlockRank.C) // 예약이 막 열린 단계 확인
            {
                return campaign; // 아직 장중인 계좌 반환
            }
            campaign.AdvanceMinutes(10); // 폐장 정산
            campaign.TrySleep(); // 다음 09시 시가 시작
        }
        throw new InvalidOperationException("시험 계좌의 C등급 달성 실패"); // 검증 준비 실패 전달
    }

    private static void Require(bool condition, string message) // 개별 시나리오 검증
    {
        if (!condition) // 기대 조건 충족 여부
        {
            throw new InvalidOperationException(message); // 실패 원인 전달
        }
    }

    internal sealed class RallyRandom : Random // 상승과 시가 변화를 재현할 난수
    {
        internal double NextValue { get; set; } = 0.999999d; // 기본 상승 입력
        public override double NextDouble() => NextValue; // 지정한 난수 값 반환
    }
}
