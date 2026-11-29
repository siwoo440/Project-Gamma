using System; // 거래일 시각과 검증 예외
using System.Linq; // 최초 거래일 전용 기사의 개수 비교
using ProjectGamma.Market; // 시장·계좌·거래일 연결

internal static class TradingCampaignChecks // 프로토타입 거래일 검증 묶음
{
    internal static void Run() // 거래일 검증 실행 순서
    {
        CheckTwentyDays(); // 20거래일과 마지막 정산 검증
        CheckHoldingsPricesAndDailyRange(); // 보유량과 다음 거래일 시가 기준 검증
        CheckInterestPayment(); // 첫 달 이자 납부와 중복 차감 방지 검증
        CheckInsufficientCashAndOverdue(); // 현금 부족과 미납 기한 검증
        CheckLiquidationAndSettlement(); // 강제 매도의 가격과 자산 정산 검증
        CheckPendingOrdersAtLiquidation(); // 매수 준비금과 잠긴 주식의 최소 취소 검증
        CheckInterestAcrossMonths(); // 다음 달 이자 가산과 연체 초기화 검증
        Console.WriteLine("거래일·정산 검증 6개 통과"); // 거래일 검증 결과 출력
    }

    private static void CheckTwentyDays() // 완전한 20거래일과 종료 경계 확인
    {
        var campaign = new TradingCampaign(new MarketEngine(42), dayLimit: 20); // 20거래일 미니 캠페인의 종료 경계 확인
        var market = campaign.Engine; // 거래일에 따라 이어지는 시장 엔진
        Require(campaign.Account.Cash == 5000000 && campaign.DebtBalance == 50000000, "초기 현금·채무 불일치"); // 보통 난이도 시작값 확인
        for (var day = 1; day <= 20; day++) // 첫날부터 마지막 거래일까지 순회
        {
            Require(campaign.TradingDay == day && market.MarketTime == TimeSpan.FromHours(9) && market.GetCandles(0).Count == 0 && market.PublishedNews.Count == 0, "다음 거래일 시작 상태 불일치"); // 개장 시각과 당일 시세 데이터 초기화 확인
            Require(!campaign.TrySleep(), "장중에 거래일을 건너뜀"); // 마감 이후부터 취침 허용 확인
            Close(campaign); // 39틱을 모두 처리해 장 마감
            Require(market.PublishedNews.Count(item => item.Id.StartsWith("OPEN_", StringComparison.Ordinal)) == (day == 1 ? 5 : 0), "첫날 기사가 뒤 거래일에 다시 발행됨"); // 날짜별 일반 뉴스와 첫 거래일의 고정 기사 구분
            var cash = 5000000L - 30000L * day; // 거래 없는 정산 후 예상 현금
            Require(campaign.LastSettlement.Day == day && campaign.LastSettlement.MarketChange == 0 && campaign.LastSettlement.DailyChange == -30000 && campaign.Account.Cash == cash, "일일 정산 금액 불일치"); // 생활비 차감과 순변동 확인
            market.Advance(10d); // 같은 날의 마감 이후 경과 시간 처리
            Require(campaign.Account.Cash == cash, "마감 후 생활비 중복 차감"); // 정산이 한 번만 발생하는지 확인
            Require(campaign.IsComplete == (day == 20), "20거래일 완료 경계 불일치"); // 마지막 거래일에서만 종료 확인
            var closingQuotes = market.Quotes; // 개장 갭 검증용 종가 스냅숏
            Require(campaign.TrySleep() == (day < 20), "다음 거래일 취침 규칙 불일치"); // 마지막 날의 추가 거래일 차단 확인
            if (day < 20) // 실제 다음 거래일이 열린 경우 확인
            {
                for (var index = 0; index < closingQuotes.Count; index++) // 모든 종목의 개장 갭 검사
                {
                    var opening = market.Quotes[index].Price * 100L; // 정수 비율 비교를 위한 시가 환산
                    Require(opening >= closingQuotes[index].Price * 97L && opening <= closingQuotes[index].Price * 103L, "개장 갭이 3% 한도를 넘음"); // 원 단위 시가의 실제 범위 확인
                }
            }
        }
        Require(campaign.Account.Cash == 4400000 && campaign.DebtBalance == 50000000, "20거래일 종료 잔고 불일치"); // 거래 없는 최종 현금과 채무 확인
    }

    private static void CheckHoldingsPricesAndDailyRange() // 거래일별 보유량·시가·제한가 연결
    {
        var random = new LargeMoveRandom(); // 장중 제한가까지 움직이는 난수
        var market = new MarketEngine(random); // 장중 상한까지 상승하는 시험 시장
        var campaign = new TradingCampaign(market); // 같은 시장에 연결한 거래일 시나리오
        campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 2, confirmed: true); // 기존 계좌로 동보에너지 두 주 매수
        Close(campaign); // 첫 거래일 상한가 마감
        var closing = market.Quotes[0].Price; // 다음 개장의 기준인 첫날 종가
        Require(closing == 45500, "첫날 상한가 시험값 불일치"); // 최초 시가의 30% 상한 확인
        Require(campaign.LastSettlement.MarketChange == 2L * (closing - 35000) - 70 && campaign.LastSettlement.ClosingValue == campaign.Account.GetAccountValue(), "정산의 시장 손익 또는 자산 불일치"); // 거래 수수료와 종가의 손익 확인
        var yesterday = campaign.Account.GetAccountValue(); // 비용 차감 후 전일 총평가액
        Require(campaign.TrySleep(), "둘째 거래일 열기 실패"); // 첫 정산 후 정상 취침
        var opening = market.Quotes[0].Price; // 둘째 거래일의 시가
        Require(opening > closing && opening <= Math.Round(closing * 1.03d, MidpointRounding.AwayFromZero), "전일 종가 기준 개장 갭 불일치"); // 전일 종가와 최대 시가 갭 비교
        Require(campaign.Account.GetShares(0) == 2 && campaign.Account.Cash == 4899930 && market.IsOpen, "다음 거래일의 보유량·현금 불일치"); // 수수료를 적용한 기존 계좌 보존
        Close(campaign); // 둘째 거래일 상한가 마감
        Require(market.Quotes[0].Price == opening * 13 / 10 && market.Quotes[0].Price > closing, "둘째 거래일 상한가 재설정 실패"); // 새 시가 기준 가격 제한 확인
        Require(campaign.LastSettlement.DailyChange == campaign.Account.GetAccountValue() - yesterday, "둘째 거래일 손익 기준 불일치"); // 정산한 전일 자산을 기준으로 계산 확인
        Require(campaign.TrySleep(), "셋째 거래일 열기 실패"); // 원 단위 하락 제한가 검증 준비
        var thirdOpening = market.Quotes[0].Price; // 하한 계산 시 소수점이 생기는 시가
        Require(thirdOpening % 10 != 0, "하한의 원 단위 반올림 시험값 불일치"); // 내림과 올림 차이가 있는 시가 확인
        random.Falling = true; // 하락 방향의 큰 기본 변동 선택
        Close(campaign); // 셋째 거래일 하한가 마감
        Require(market.Quotes[0].Price == (thirdOpening * 7 + 9) / 10, "원 단위 가격이 30% 하한을 넘음"); // 정수 가격이 실제 하락 제한을 준수하는지 확인
    }

    private static void CheckInterestPayment() // 첫 달 이자의 1회 납부와 정산 반영
    {
        var campaign = new TradingCampaign(42); // 첫 달 1일차의 시작 캠페인
        Require(campaign.MonthlyInterest == 750000 && !campaign.TryPayInterest(), "초기 이자 계산 또는 납부 시점 불일치"); // 월 이자율 1.5%와 정산 전 제한 확인
        Close(campaign); // 이자를 납부할 수 있는 첫 마감 처리
        Require(campaign.TryPayInterest() && !campaign.TryPayInterest(), "같은 고지서의 이자 중복 납부"); // 한 달 한 번 납부 보장 확인
        Require(campaign.Account.Cash == 4220000 && campaign.InterestPaid && campaign.DebtBalance == 50000000, "납부 후 현금·채무 불일치"); // 원금 관리와 현금 차감 확인
        Require(campaign.LastSettlement.InterestPaid == 750000 && campaign.LastSettlement.DailyChange == -780000, "이자 수납이 정산서에 반영되지 않음"); // 납부 당일의 비용과 최종 손익 확인
        campaign.TrySleep(); // 기존 잔고로 둘째 날 09시 개장
        Close(campaign); // 둘째 날 비용 정산
        Require(campaign.LastSettlement.MarketChange == 0 && campaign.LastSettlement.DailyChange == -30000 && !campaign.TryPayInterest(), "이자를 다음 날 다시 반영"); // 전일에 납부한 이자 중복 차감 방지 확인

        var lastEligible = new TradingCampaign(42); // 납부 기한의 마지막 날 검증용 캠페인
        for (var day = 1; day <= 4; day++) // 납부하지 않고 다섯째 거래일까지 진행
        {
            Close(lastEligible); // 현재 거래일 정산
            lastEligible.TrySleep(); // 취침으로 다음 날 09시 개장
        }
        Close(lastEligible); // 납부 기한의 마지막 거래일 정산
        Require(lastEligible.TryPayInterest() && lastEligible.Account.Cash == 4100000, "5거래일 정산의 이자 납부 실패"); // 마지막 정산에서 납부할 수 있는지 확인
    }

    private static void CheckInsufficientCashAndOverdue() // 비용 부족 처리와 납부 기한 확인
    {
        var campaign = new TradingCampaign(42); // 첫 달 비용 검증용 시장
        campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 1, 199, confirmed: true); // 수수료를 포함해 생활비 미만의 현금 남김
        for (var day = 1; day <= 5; day++) // 첫 달 이자 납부 가능 다섯 거래일 진행
        {
            Close(campaign); // 생활비와 이자 납부 가능 상태 확인
            Require(campaign.LastSettlement.LivingCostPaid == 0 && campaign.Account.Cash == 20025 && campaign.Account.GetShares(1) == 199, "생활비 부족이 잔고나 보유 주식을 변경"); // 현금이 부족할 때 잔고와 수량 보존 확인
            Require(campaign.InterestPaymentAvailable && !campaign.InterestOverdue && campaign.LivingCostMissedStreak == day, "납부 기간 또는 생활비 연속 미납 표시 오류"); // 납부를 시도하기 전의 경고와 날짜 확인
            campaign.TrySleep(); // 다음 날짜까지 진행
        }
        Require(campaign.TradingDay == 6 && campaign.InterestOverdue && campaign.ConsecutiveOverdue == 1 && !campaign.TryPayInterest(), "5거래일 이후 미납 판정 실패"); // 미납 기한 경계 확인
    }

    private static void CheckPendingOrdersAtLiquidation() // 이자 지급 시 대기 주문과 체결 자산의 처리 순서
    {
        var campaign = new TradingCampaign(new MarketEngine(new FlatRandom(), Array.Empty<MarketNews>()), startingCash: 900000L, startingRank: StockUnlockRank.D); // 정액 시세와 인터넷뱅킹을 갖춘 계좌
        var account = campaign.Account; // 대기 가격과 기존 보유 주식을 입력할 계좌
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true).Error == MarketOrderError.None, "준비금 우선 처리용 주식 매수 실패"); // 강제 매도 여부를 확인할 보유 주식 생성
        Require(account.PlaceLimitOrder(OrderSide.Buy, 0, 3, 30000, out var first).Error == MarketOrderError.None, "앞선 매수 준비금 접수 실패"); // 나중 주문만 취소해도 보존 가능한 선행 준비금 확보
        Require(account.PlaceLimitOrder(OrderSide.Buy, 0, 20, 30000, out var second).Error == MarketOrderError.None, "나중 매수 준비금 접수 실패"); // 이자 부족 시 먼저 반환할 충분한 준비금 확보
        Require(account.PlaceLimitOrder(OrderSide.Sell, 0, 1, 100000, out var sell).Error == MarketOrderError.None, "보유 주식 매도 예약 실패"); // 이자 지급에 필요하지 않은 주식 잠금
        Require(campaign.TryPayInterest(BankingChannel.Internet) && account.GetShares(0) == 1 && account.TradeHistory.Count == 1, "매수 준비금으로 이자를 충당할 수 있는데 강제 매도 발생"); // 투자 주식 손실 없이 매수 준비금으로 이자 전액 납부
        Require(account.CancelReservedOrder(first) && !account.CancelReservedOrder(second) && account.CancelReservedOrder(sell), "이자와 무관한 주문 또는 최근 매수 준비금 처리 오류"); // 부족액을 충당한 가장 최근 매수만 취소된 상태

        var locked = new TradingCampaign(new MarketEngine(new FlatRandom(), Array.Empty<MarketNews>()), startingCash: 800000L, startingRank: StockUnlockRank.D); // 보유 주식 전부가 매도 주문으로 잠긴 경우
        var lockedAccount = locked.Account; // 인터넷 이자 지급에 주식 처분이 필요한 계좌
        Require(lockedAccount.ExecuteMarketOrder(OrderSide.Buy, 1, 31, confirmed: true).Error == MarketOrderError.None, "강제 매도에 쓸 주식 확보 실패"); // 이자 부족액을 충당할 주식 구매
        Require(lockedAccount.PlaceLimitOrder(OrderSide.Sell, 1, 31, 100000, out var lockedSell).Error == MarketOrderError.None, "매도 수량 잠금 실패"); // 그 주식 전량을 높은 지정가로 예약
        Require(locked.TryPayInterest(BankingChannel.Internet) && !lockedAccount.CancelReservedOrder(lockedSell), "잠긴 수량 풀기 또는 이자 납부 실패"); // 잠금만 풀어 필요한 수량의 강제 매도 진행
        Require(lockedAccount.TradeHistory.Count == 2 && lockedAccount.TradeHistory[1].Kind == MarketTradeKind.ForcedSale && lockedAccount.TradeHistory[1].UnitPrice == 24250, "기존 3% 강제 매도 단가 또는 체결 출처 변경"); // 실제 판매 때만 불리한 단가 적용 검증
    }

    private static void CheckLiquidationAndSettlement() // 납부 부족분만 정확히 매도하고 정산하는지 확인
    {
        var campaign = new TradingCampaign(new MarketEngine(new FlatRandom(), Array.Empty<MarketNews>())); // 가격 변동을 제거한 강제 청산 검증
        var account = campaign.Account; // 캠페인이 실제 사용한 계좌 참조
        account.ExecuteMarketOrder(OrderSide.Buy, 0, 20, confirmed: true); // 평가액이 작은 주식 매수
        account.ExecuteMarketOrder(OrderSide.Buy, 1, 40, confirmed: true); // 평가액이 큰 GAON 주식 매수
        Require(account.TryDebit(account.Cash - TradingCampaign.DailyLivingCost), "이자 부족 시험 계좌 준비 실패"); // 생활비에 해당하는 가용 현금만 남김
        Close(campaign); // 생활비를 차감해 가용 현금이 0원인 저녁으로 진행
        var before = account.TotalValue; // 이자와 강제 매도 직전의 평가액
        Require(campaign.TryPayInterest(), "주식 강제 매도 이후 이자 납부 실패"); // 보유 주식의 평가액을 활용한 납부 성공 확인
        var fill = account.TradeHistory[2]; // 자동으로 발생한 실제 강제 매도 한 건
        Require(fill.Kind == MarketTradeKind.ForcedSale && fill.StockIndex == 1 && fill.UnitPrice == 24250 && fill.Quantity == 31 && fill.Timestamp.Minute == 930, "강제 매도의 종목·단가·수량·시각 불일치"); // 큰 종목부터 3% 불리한 가격에서 최소 수량 체결 확인
        Require(account.Cash == 998 && account.GetShares(0) == 20 && account.GetShares(1) == 9, "강제 매도 뒤 현금·수량 불일치"); // 정확한 수수료 및 이자 차감과 남은 주식 확인
        var closing = campaign.LastSettlement; // 강제 매도와 이자를 포함한 마지막 정산
        Require(closing.ForcedSaleLoss == 24002 && closing.InterestPaid == 750000 && closing.ClosingValue == before - closing.ForcedSaleLoss - closing.InterestPaid && closing.ClosingValue == account.TotalValue, "강제 매도 정산 전후 총평가액 불일치"); // 평가액 손실을 별도 비용으로 기록한 정산 확인

        var insufficient = new TradingCampaign(new MarketEngine(new FlatRandom(), Array.Empty<MarketNews>())); // 주식을 전부 팔아도 부족한 계좌
        insufficient.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true); // 3만 원대 가치의 주식 한 주만 보유
        Require(insufficient.Account.TryDebit(insufficient.Account.Cash), "강제 매도 미달 시험 준비 실패"); // 가용 자산을 주식에만 둔 사례 생성
        Close(insufficient); // 첫 납부 기간의 마감 정산
        Require(!insufficient.TryPayInterest() && insufficient.InterestOverdue && insufficient.ConsecutiveOverdue == 1 && insufficient.Account.GetShares(0) == 0 && insufficient.Account.Cash == 33916, "강제 매도 후 이자 부족과 연체 처리 불일치"); // 부분 이자 차감 없이 실수령액과 연체 유지
        Require(!insufficient.TryPayInterest() && insufficient.ConsecutiveOverdue == 1 && insufficient.Account.TradeHistory.Count == 2, "한 달의 연체 또는 강제 매도를 중복 처리"); // 같은 고지서 반복 처리 방지
    }

    private static void CheckInterestAcrossMonths() // 연체가 다음 달에만 가산되고 납부 후 초기화되는지 확인
    {
        var campaign = new TradingCampaign(new MarketEngine(42), dayLimit: 50, startingCash: 50000000L); // 파산 기준을 넘는 두 번의 월초 검증
        for (var day = 1; day <= 21; day++) // 첫 달의 기한까지 의도적으로 미납
        {
            Close(campaign); // 첫 달의 생활비 정산
            campaign.TrySleep(); // 두 번째 달의 첫날까지 진행
        }
        Require(campaign.Month == 2 && campaign.DayOfMonth == 1 && campaign.ConsecutiveOverdue == 1 && !campaign.InterestOverdue && campaign.MonthlyInterest == 825000, "월초 고지서 갱신 또는 10% 연체 가산 실패"); // 새 달의 기본 이자와 이전 연체 가산 확인
        Close(campaign); // 둘째 달 첫 거래일 정산
        Require(campaign.TryPayInterest() && campaign.TotalInterestPaid == 825000 && campaign.ConsecutiveOverdue == 0, "가산 이자 납부·연체 초기화 실패"); // 실제 지출 및 연속 연체 초기화 확인
        for (var day = 22; day <= 42; day++) // 둘째 달의 남은 날짜까지 진행
        {
            Close(campaign); // 이미 마감한 첫날은 추가 정산 없음
            campaign.TrySleep(); // 세 번째 달 첫날 개장
        }
        Require(campaign.Month == 3 && !campaign.InterestPaid && campaign.MonthlyInterest == 750000 && campaign.InterestSurchargeCount == 0, "납부를 재개한 이후에도 연체 이자 가산"); // 정상 납부 다음 달에 기본 이자로 복귀
    }

    private static void Close(TradingCampaign campaign) // 틱 제한을 지키며 하루 마감
    {
        for (var tick = 0; tick < MarketEngine.TicksPerSession; tick++) // 거래일의 모든 틱 처리
        {
            campaign.Engine.Advance(2d); // 다음 시장 틱 진행
        }
    }

    private static void Require(bool condition, string message) // 개별 검증 조건 확인
    {
        if (!condition) // 실패한 동작 확인
        {
            throw new InvalidOperationException(message); // 검증 실패 사유 전달
        }
    }

    private sealed class LargeMoveRandom : Random // 제한가 도달과 개장 갭 재현
    {
        private bool useRadius; // 하락 난수의 반지름과 각도 구분
        public bool Falling { get; set; } // 하락 변동 선택

        public override double NextDouble() // 큰 상승 또는 하락 난수 반환
        {
            useRadius = !useRadius; // 반지름과 각도 계산 차례 교대
            return Falling && !useRadius ? 0.5d : 0.999999d; // 큰 반지름과 선택한 방향의 각도
        }
    }

    private sealed class FlatRandom : Random // 가격 변화를 제거해 체결 수량 비교
    {
        public override double NextDouble() => 0d; // 정규 난수의 반지름을 0으로 고정
    }
}
