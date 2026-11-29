using System; // 고정 난수와 검증 예외
using System.Linq; // 종목별 시세와 해금 목록 비교
using ProjectGamma.Market; // 실제 게임 시장과 계좌

internal static class StockCatalogChecks // 여섯 종목의 가격과 거래 해금 검사
{
    internal static void Run() // 종목 데이터의 통합 검사 실행
    {
        CheckLockedStocksTrackMarket(); // 잠긴 종목의 거래 제한과 시장 기록 검사
        CheckWeightedRealizedProfit(); // 분할 매도의 매입 원가 및 실현 손익 검사
        CheckEarnedUnlocks(); // 세 해금 조건과 해금 유지 검사
        CheckVolatilityAndPriceFloor(); // 변동성, 가격 하한과 회복 검사
        CheckNewsSensitivity(); // 출처별 종목 민감도 검사
        Console.WriteLine("여섯 종목·해금 검증 5개 통과"); // 종목 검사 결과 출력
    }

    private static void CheckLockedStocksTrackMarket() // E등급의 시장 접근 제한
    {
        var campaign = new TradingCampaign(42); // 기본 상태의 게임 캠페인
        var account = campaign.Account; // 실제 주문 및 해금 모델
        Require(account.Rank == StockUnlockRank.E && Enumerable.Range(0, 6).Select(account.IsStockUnlocked).SequenceEqual(new[] { true, true, true, false, false, false }), "E등급의 종목 해금 목록 오류"); // 처음 열린 세 종목의 순서 확인
        var rejected = account.ExecuteMarketOrder(OrderSide.Buy, 3, 1, confirmed: true); // 잠긴 태림반도체에 바로 주문
        Require(rejected.Error == MarketOrderError.StockLocked && rejected.UnitPrice == 0 && account.Cash == 5000000 && account.GetShares(3) == 0, "잠긴 종목의 주문 또는 시세 미리보기 노출"); // 실제 주문 거절과 계좌 보존 확인
        campaign.AdvanceRealTime(4d); // 해금이 없는 상태에서 두 틱 진행
        Require(Enumerable.Range(0, 6).All(index => campaign.Engine.GetCandles(index).Count == 2), "잠긴 종목의 시세 이력이 누락됨"); // 여섯 종목의 동시 시세 계산 확인
    }

    private static void CheckWeightedRealizedProfit() // 두 가격의 매수와 분할 매도
    {
        var market = new MarketEngine(new DirectionalRandom()); // 주가를 움직이는 결정적 시장
        var account = new MarketAccount(market); // 종목별 원가와 손익 기억
        var initial = account.ExecuteMarketOrder(OrderSide.Buy, 0, 2, confirmed: true); // 시가로 두 주 매입
        market.Advance(2d); // 다음 틱의 새로운 주가
        var nextPrice = market.Quotes[0].Price; // 두 번째 매입의 체결 시세
        var added = account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true); // 두 번째 시세로 한 주 매입
        Require(account.RealizedProfit == 0 && account.Rank == StockUnlockRank.E, "미실현 이익 또는 매입으로 해금됨"); // 매입과 평가 손익의 분리 확인
        market.Advance(4d); // 매도가가 다시 바뀌는 구간
        var salePrice = market.Quotes[0].Price; // 두 매도에 사용할 시가
        var cost = 2L * 35000 + nextPrice + initial.Fee + added.Fee; // 수수료를 포함한 세 주 매입 원가
        var first = account.ExecuteMarketOrder(OrderSide.Sell, 0, 1, confirmed: true); // 첫 한 주의 가중평균 원가 실현
        Require(account.RealizedProfit == salePrice - (long)Math.Round(cost / 3m, MidpointRounding.AwayFromZero) - first.Fee - first.Tax, "부분 매도의 가중평균 원가 오류"); // 원가 배분과 차감한 비용 확인
        var last = account.ExecuteMarketOrder(OrderSide.Sell, 0, 2, confirmed: true); // 남은 두 주와 원가 정리
        Require(account.RealizedProfit == 3L * salePrice - cost - first.Fee - first.Tax - last.Fee - last.Tax && account.GetShares(0) == 0, "분할 매도 전체의 원가 또는 손익 불일치"); // 반올림 이후에도 전체 원가 보존 확인
    }

    private static void CheckEarnedUnlocks() // 누적 매도 손익에 따른 D·C·B 변경
    {
        var random = new DirectionalRandom(); // 상승과 하락을 바꿀 수 있는 시세 입력
        var campaign = new TradingCampaign(new MarketEngine(random)); // 실제 거래로 등급을 올릴 캠페인
        var market = campaign.Engine; // 틱과 다음 거래일 진행
        var account = campaign.Account; // 보유량과 실현 손익
        var ranks = new[] { StockUnlockRank.D, StockUnlockRank.C, StockUnlockRank.B }; // 기획서 해금 순서
        var thresholds = new[] { 5000000L, 20000000L, 50000000L }; // 종목별 실현 이익 문턱
        for (var index = 0; index < ranks.Length; index++) // 각 해금의 정확한 금액 비교
        {
            Require(StockCatalog.EarnedRank(thresholds[index] - 1) < ranks[index] && StockCatalog.EarnedRank(thresholds[index]) == ranks[index], "해금 실현 수익의 경계 오류"); // 문턱 바로 이전과 같은 금액 확인
        }
        var unlocked = 0; // 실체결로 달성한 신규 등급 수
        for (var day = 0; day < 15 && unlocked < ranks.Length; day++) // 수익을 재투자하여 단계별 등급 달성
        {
            var quantity = (int)(account.Cash / (market.Quotes[0].Price * (1m + account.FeeRate))); // 수수료를 감안한 매수 수량
            Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, quantity, confirmed: true).Error == MarketOrderError.None, "해금 시험 매수 실패"); // 장중 시장가 매수 확인
            campaign.AdvanceMinutes(380); // 닫히기 직전까지 상승 틱 처리
            var previousRank = account.Rank; // 현재 보유 주식의 미실현 상태
            Require(account.ExecuteMarketOrder(OrderSide.Sell, 0, quantity, confirmed: true).Error == MarketOrderError.None, "해금 시험 매도 실패"); // 보유 전량 매도
            if (account.Rank != previousRank) // 실현 손익으로 문턱 통과 확인
            {
                Require(account.Rank == ranks[unlocked] && account.RealizedProfit >= thresholds[unlocked] && account.IsStockUnlocked(unlocked + 3), "실제 매도 후 종목 해금 순서 오류"); // 단계별 새 종목의 거래 허용 확인
                Require(account.CanSeeNewsReliability == (ranks[unlocked] >= StockUnlockRank.C), "뉴스 신뢰도 수치의 해금 등급 불일치"); // 실제 매도에 따른 D·C·B등급의 수치 표시 확인
                Require(account.PreviewMarketOrder(OrderSide.Buy, unlocked + 3, 1).Error == MarketOrderError.None && market.GetCandles(unlocked + 3).Count == 38, "해금 즉시 가격, 이력 또는 주문 누락"); // 기존 이력과 현재가로 새 종목 거래 가능 확인
                unlocked++; // 다음 해금 단계 확인
            }
            campaign.AdvanceMinutes(10); // 해당 거래일의 정산까지 진행
            Require(campaign.TrySleep(), "해금 검사의 다음 거래일 진행 실패"); // 계좌와 등급 유지한 다음 장
        }
        Require(unlocked == 3 && Enumerable.Range(0, 6).All(account.IsStockUnlocked), "실제 거래로 여섯 종목 전체가 열리지 않음"); // 캠페인에서 실제 해금 가능 확인
        random.Falling = true; // 손실 실현 후 이전 종목을 계속 사용할지 검증
        var lossQuantity = (int)(account.Cash / (market.Quotes[0].Price * (1m + account.FeeRate))); // 하락 전 수수료를 낼 수 있는 매입 수량
        account.ExecuteMarketOrder(OrderSide.Buy, 0, lossQuantity, confirmed: true); // 하락 직전 시장가 매입
        campaign.AdvanceMinutes(380); // 하락 시세 장중 처리
        account.ExecuteMarketOrder(OrderSide.Sell, 0, lossQuantity, confirmed: true); // 하락장에서 손실 확정
        Require(account.RealizedProfit < thresholds[2] && account.Rank == StockUnlockRank.B && account.IsStockUnlocked(5), "손실 후 이미 열린 종목이 다시 잠김"); // 캠페인 동안 해금 유지 확인
        Require(account.FeeRate == 0.0008m, "B등급의 수수료 인하 누락"); // 등급을 유지하는 수수료 우대 확인
    }

    private static void CheckVolatilityAndPriceFloor() // 종목별 변동 폭과 5% 최저가
    {
        var random = new DirectionalRandom { Falling = true }; // 모든 종목에 동일 방향 변동 입력
        var market = new MarketEngine(random); // 가격 하한 검사 시장
        market.Advance(2d); // 종목별 변동성 비교용 첫 틱
        var gaonLoss = 1d - market.Quotes[1].Price / 25000d; // 저위험 리츠의 변동률
        var arcaLoss = 1d - market.Quotes[5].Price / 50000d; // 초고위험 암호화폐의 변동률
        Require(arcaLoss > 4 * gaonLoss, "종목별 변동성 차이가 가격에 적용되지 않음"); // 같은 난수에서도 위험도별 폭 차이
        for (var day = 0; day < 15; day++) // 여러 하락장을 지나 기준가의 5% 도달
        {
            market.AdvanceGameMinutes(390); // 해당 장의 마감까지 진행
            Require(market.Quotes.Select((quote, index) => quote.Price >= StockCatalog.All[index].PriceFloor).All(value => value), "장중 시세가 종목 최저가 아래로 내려감"); // 여섯 종목 장중 하한 검사
            Require(market.TryOpenNextTradingDay() && market.Quotes[5].Price >= 2500, "새 개장가가 종목 최저가를 위반함"); // 개장 갭에도 종목 최저가 검사
        }
        Require(market.Quotes[5].Price == 2500, "아르카코인 기준가의 5%까지 도달하지 않음"); // 기준가 50,000원의 5% 확인
        random.Falling = false; // 당일 등락 제한가와 종목 최저가의 차이 검증
        market.Advance(2d); // 최저가에서 정상 상승 시세 계산
        Require(market.Quotes[5].Price > 2500, "종목 최저가에서 가격이 영구 정지됨"); // 최저가에 닿은 뒤 반등 가능 확인
    }

    private static void CheckNewsSensitivity() // 일반 이벤트와 루머의 종목별 배율
    {
        var rumor = new MarketNews("ARCA", "시험 루머", MarketNewsSource.Community, 1, 0.10d); // 40%씩 반영하는 첫 루머 틱
        var disclosure = new MarketNews("TRSC", "시험 공시", MarketNewsSource.Disclosure, 1, 0.10d); // 다음 틱에 반영하는 공시
        var market = new MarketEngine(new CalmRandom(), new[] { rumor, disclosure }); // 순수 이벤트 반영만 비교
        market.Advance(2d); // 두 기사의 공개 시점
        Require(market.Quotes[5].Price == 50000 && market.Quotes[3].Price == 80000, "민감도가 공개 시점의 가격을 먼저 바꿈"); // 첫 충격은 다음 틱 적용
        market.Advance(2d); // 종목별 민감도를 적용하는 첫 반영 틱
        Require(market.Quotes[5].Price == 54000 && market.Quotes[3].Price == 90000, "종목별 일반 뉴스 또는 루머 민감도 오류"); // 2배 루머와 1.25배 공시 결과 확인
    }

    private static void Require(bool condition, string message) // 개별 종목 검증 조건
    {
        if (!condition) // 검증 실패 확인
        {
            throw new InvalidOperationException(message); // 실패 근거 표시
        }
    }

    private sealed class DirectionalRandom : Random // 가격 한도를 검증할 양방향 입력
    {
        private bool radial; // 정규 난수의 반지름 순서
        internal bool Falling { get; set; } // 하락 방향 사용 여부

        public override double NextDouble() // 큰 가격 변동에 필요한 고정 입력
        {
            radial = !radial; // 반지름과 각도 입력을 번갈아 반환
            return Falling && !radial ? 0.5d : 0.999999d; // 크기는 일정하고 방향만 교체
        }
    }

    private sealed class CalmRandom : Random // 기본 변동 없이 뉴스만 비교
    {
        public override double NextDouble() => 0d; // 표준편차 계산의 난수 항을 0으로 설정
    }
}
