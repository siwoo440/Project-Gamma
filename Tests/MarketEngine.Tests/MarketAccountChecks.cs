using System; // 검증 실패 예외와 결과 출력
using ProjectGamma.Market; // 시장과 거래 계좌

internal static class MarketAccountChecks // 거래 계좌 검증 묶음
{
    internal static void Run() // 거래 검증 실행 순서
    {
        CheckFillAndStockBalances(); // 매수·부분 매도·전량 매도 검증
        CheckRejectedOrders(); // 주문 거절과 상태 보존 검증
        CheckConfirmationRules(); // 거래 확인 조건 검증
        CheckPreviewTracksCurrentTick(); // 새 틱의 주문 금액 검증
        CheckTradingCosts(); // 매수 원가와 세금 경계 검증
        Console.WriteLine("시장가 주문 검증 5개 통과"); // 거래 검증 결과 출력
    }

    private static void CheckFillAndStockBalances() // 즉시 체결과 종목별 잔고 검증
    {
        var engine = new MarketEngine(42); // 장중 검증 시장
        var account = new MarketAccount(engine); // 시작 투자 계좌
        Require(account.Cash == 5000000 && account.GetShares(0) == 0, "계좌 시작 상태 불일치"); // 보통 난이도 시작 잔고 확인
        var buy = account.ExecuteMarketOrder(OrderSide.Buy, 0, 3, confirmed: true); // 동보에너지 세 주 매수
        Require(buy.Error == MarketOrderError.None && buy.Amount == 105000 && account.Cash == 4894895 && account.GetShares(0) == 3, "매수 수수료 0.10%가 현금에서 차감되지 않음"); // 매수 원금과 수수료 차감 확인
        account.ExecuteMarketOrder(OrderSide.Buy, 1, 1, confirmed: true); // 가온리츠 한 주 매수
        engine.Advance(2d); // 새 체결 가격으로 진행
        var sellPrice = engine.Quotes[0].Price; // 현재 틱 매도 시세
        var partial = account.ExecuteMarketOrder(OrderSide.Sell, 0, 1, confirmed: true); // 동보에너지 한 주 일부 매도
        Require(partial.Error == MarketOrderError.None && partial.UnitPrice == sellPrice && account.GetShares(0) == 2, "일부 매도 체결 불일치"); // 새 현재가와 잔여 수량 확인
        var last = account.ExecuteMarketOrder(OrderSide.Sell, 0, 2, confirmed: true); // 남은 두 주 전량 매도
        Require(last.Error == MarketOrderError.None && account.Cash == 4869870L + 3L * sellPrice - partial.Fee - partial.Tax - last.Fee - last.Tax, "매도 대금 반영 불일치"); // 두 번의 실제 매도 비용 반영
        Require(account.GetShares(0) == 0 && account.GetShares(1) == 1 && account.GetShares(2) == 0, "다른 종목 보유 수량 변경"); // 종목별 보유량 분리 확인
    }

    private static void CheckRejectedOrders() // 거절 후 잔고와 수량 보존 검증
    {
        var engine = new MarketEngine(42); // 거절 조건 검증 시장
        var account = new MarketAccount(engine); // 빈 보유 목록의 시작 계좌
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, int.MaxValue, confirmed: true).Error == MarketOrderError.InsufficientCash, "현금 초과 매수 허용"); // 큰 주문 금액과 현금 한도 확인
        Require(account.ExecuteMarketOrder(OrderSide.Sell, 0, 1, confirmed: true).Error == MarketOrderError.InsufficientShares, "미보유 주식 매도 허용"); // 공매도 방지 확인
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, 0, confirmed: true).Error == MarketOrderError.InvalidQuantity, "0주 주문 허용"); // 최소 주문 단위 확인
        Require(account.ExecuteMarketOrder(OrderSide.Sell, 0, -1, confirmed: true).Error == MarketOrderError.InvalidQuantity, "음수 수량 주문 허용"); // 음수 수량 거절 확인
        Require(account.ExecuteMarketOrder(OrderSide.Buy, -1, 1, confirmed: true).Error == MarketOrderError.UnknownStock, "유효하지 않은 종목 허용"); // 존재하지 않는 종목 거절 확인
        Require(account.ExecuteMarketOrder((OrderSide)9, 0, 1, confirmed: true).Error == MarketOrderError.InvalidSide, "유효하지 않은 거래 구분 허용"); // 잘못된 매매 구분 거절 확인
        Require(account.Cash == 5000000 && account.GetShares(0) == 0, "거절된 주문이 잔고를 변경"); // 실패 시 계좌 무변경 확인
        account.ExecuteMarketOrder(OrderSide.Buy, 0, 2, confirmed: true); // 마감 후 보유 종목 준비
        for (var index = 0; index < MarketEngine.TicksPerSession; index++) // 마지막 거래 틱까지 경과
        {
            engine.Advance(2d); // 거래 틱 한 번 진행
        }
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true).Error == MarketOrderError.MarketClosed, "마감 후 매수 허용"); // 장 마감 매수 제한 확인
        Require(account.ExecuteMarketOrder(OrderSide.Sell, 0, 1, confirmed: true).Error == MarketOrderError.MarketClosed, "마감 후 매도 허용"); // 장 마감 매도 제한 확인
        Require(account.Cash == 4929930 && account.GetShares(0) == 2, "장 마감 후 계좌 변경"); // 수수료를 반영한 계좌 유지 확인
    }

    private static void CheckConfirmationRules() // 첫 열 건과 큰 주문의 추가 확인 검증
    {
        var engine = new MarketEngine(42); // 개장가 기준 검증 시장
        var account = new MarketAccount(engine); // 확인 건수 검증 계좌
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 1, 1).Error == MarketOrderError.ConfirmationRequired && account.GetShares(1) == 0, "첫 주문 확인 생략"); // 확인 없는 주문의 체결 방지 확인
        for (var index = 0; index < 10; index++) // 최초 열 번의 거래 확인
        {
            var side = index % 2 == 0 ? OrderSide.Buy : OrderSide.Sell; // 한 주 매수와 매도 교대
            Require(account.PreviewMarketOrder(side, 1, 1).RequiresConfirmation, "초반 거래 확인 누락"); // 완료 건수에 따른 확인 조건
            account.ExecuteMarketOrder(side, 1, 1, confirmed: true); // 수량과 잔고를 원상 복구할 체결
        }
        Require(!account.PreviewMarketOrder(OrderSide.Buy, 1, 59).RequiresConfirmation, "총평가액 30% 미만에 추가 확인"); // 거래 비용 이후 총평가액의 경계 확인
        Require(account.PreviewMarketOrder(OrderSide.Buy, 1, 60).RequiresConfirmation, "총평가액 30% 초과 확인 누락"); // 큰 주문의 추가 확인
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 1, 1).Error == MarketOrderError.None, "11번째 소액 주문 자동 체결 실패"); // 확인 기준 밖의 소액 체결 확인
        account.ExecuteMarketOrder(OrderSide.Sell, 1, 1); // 전액 매수 검증 전 원래 잔고 복원
        account.ExecuteMarketOrder(OrderSide.Buy, 2, 100, confirmed: true); // 현금 50만 원이 남도록 보유 자산 구성
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, 14).Error == MarketOrderError.ConfirmationRequired && account.Cash == 495200, "최대 매수 가능 수량의 추가 확인 누락"); // 추가 한 주를 살 수 없는 전액 매수 확인
        account.ExecuteMarketOrder(OrderSide.Sell, 2, 100, confirmed: true); // 시작 잔고 복구
        account.TryDebit(account.Cash - 2502500L); // 원금과 수수료를 합한 정확한 매수 잔고 구성
        var full = account.ExecuteMarketOrder(OrderSide.Buy, 1, 100, confirmed: true); // 남은 현금과 일치하는 전액 매수
        Require(full.Error == MarketOrderError.None && account.Cash == 0 && account.GetShares(1) == 100, "현금 한도와 같은 주문 거절"); // 전액 매수와 잔고 0원 확인
    }

    private static void CheckPreviewTracksCurrentTick() // 주문 미리보기와 실제 현재가 비교
    {
        var engine = new MarketEngine(42); // 가격 변동 재현용 시장
        var account = new MarketAccount(engine); // 주문 금액 검증 계좌
        var before = account.PreviewMarketOrder(OrderSide.Buy, 0, 2); // 틱 이전 예상 체결과 잔고
        Require(before.CashAfter == 4929930 && before.Fee == 70 && account.Cash == 5000000, "미리보기의 비용 또는 잔고 오류"); // 수수료만 계산하고 잔고 무변경 확인
        engine.Advance(2d); // 다음 체결 가격으로 변경
        var filled = account.ExecuteMarketOrder(OrderSide.Buy, 0, 2, confirmed: true); // 최신 시세로 주문 실행
        Require(filled.Amount != before.Amount && filled.Amount == 2L * engine.Quotes[0].Price, "이전 틱 가격으로 체결"); // 실제 체결 시세 확인
        Require(account.Cash == filled.CashAfter && account.GetShares(0) == 2, "체결 요약과 계좌 값 불일치"); // 체결 미리보기와 계좌 일관성 확인
    }

    private static void CheckTradingCosts() // 원가 포함 수수료와 매도 이익 과세
    {
        var market = new MarketEngine(new RisingRandom()); // 매도 이익을 재현할 시장
        var account = new MarketAccount(market); // 원가와 실현 이익 검사 계좌
        var buy = account.ExecuteMarketOrder(OrderSide.Buy, 0, 3, confirmed: true); // 수수료 105원의 세 주 매수
        Require(buy.Fee == 105 && buy.Tax == 0 && account.GetAverageCost(0) == 35035m, "매입 수수료·평균단가 오류"); // 매수 수수료를 평균단가에 포함
        var loss = account.ExecuteMarketOrder(OrderSide.Sell, 0, 1, confirmed: true); // 같은 시세에 한 주를 비용 손실로 매도
        Require(loss.Fee == 35 && loss.Tax == 0 && loss.RealizedProfit == -70, "손실 거래의 실현손익 또는 세금 오류"); // 수수료 손실과 과세 없음 확인
        market.Advance(2d); // 매입 단가보다 높은 시세로 진행
        var price = market.Quotes[0].Price; // 이후 두 주의 실제 매도가
        var expectedFee = (long)Math.Round(price * 2 * 0.001m, MidpointRounding.AwayFromZero); // 독립 계산한 매도 수수료
        var expectedTax = (long)Math.Round((price - 35035) * 2 * 0.22m, MidpointRounding.AwayFromZero); // 독립 계산한 매도 이익 과세
        var preview = account.PreviewMarketOrder(OrderSide.Sell, 0, 2); // 체결 전 예상 비용 계산
        var profit = account.ExecuteMarketOrder(OrderSide.Sell, 0, 2, confirmed: true); // 남은 두 주 매도
        Require(profit.Fee == expectedFee && profit.Tax == expectedTax && profit.Tax == preview.Tax && account.GetAverageCost(0) == 0m, "이익 거래의 비용 또는 전량 매도 후 원가 오류"); // 과세와 평균단가 초기화 확인
        Require(account.RealizedProfit == (price - 35035) * 2L - expectedFee - expectedTax - 70, "누적 실현손익에 거래 비용 누락"); // 세후 실현손익 합산
    }

    private sealed class RisingRandom : Random // 양의 매도 이익을 재현하는 난수
    {
        public override double NextDouble() => 0.999999d; // 상승 방향과 난수 크기 고정
    }

    private static void Require(bool condition, string message) // 개별 검증 조건 검사
    {
        if (!condition) // 검증 실패 확인
        {
            throw new InvalidOperationException(message); // 실패 조건 전달
        }
    }
}
