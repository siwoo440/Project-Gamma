using System; // 실제 가격 방향과 수익률 계산 비교
using System.Linq; // 수량과 체결 금액의 일괄 확인
using ProjectGamma.Market; // 실제 캠페인·차트·주문 도메인

internal static class RankToolsChecks // C·B등급의 분산 매수와 시장 분석 검증
{
    internal static void Run() // 순서와 상관 결과의 실제 검증
    {
        CheckDiversifiedBuy(); // 전체 배분 계산과 체결 및 거절
        CheckIndustryCorrelation(); // 확인 가능한 캔들 상관과 B등급 해금
        Console.WriteLine("분산 매수·산업 수익률 상관 검증 통과"); // 추가 경계 검증 결과
    }

    private static void CheckDiversifiedBuy() // C등급의 매수 배분과 비용 한도 확인
    {
        var campaign = new TradingCampaign(new MarketEngine(new ReservedOrderChecks.RallyRandom()), startingCash: 110000000L); // 실제 수익 매매로 C에 도달할 캠페인
        var account = campaign.Account; // 시세와 잔고를 확인할 실계좌
        const long budget = 1000000L; // 두 종목 예산으로 주문할 총 원화
        var targets = new[] { new DiversifiedBuyTarget(0, 70), new DiversifiedBuyTarget(1, 30) }; // 종목마다 다른 목표 비중
        Require(account.PreviewDiversifiedBuy(budget, targets).Error == MarketOrderError.DiversifiedBuyLocked, "등급 미달의 분산 매수 허용"); // E등급 및 기본 종목의 기능 잠금
        EarnRank(campaign); // 장중 실제 매도 이익으로 거래 등급 승급
        Require(account.Rank == StockUnlockRank.C && account.CanUseDiversifiedBuy, "C등급의 분산 매수 미해금"); // C 기준의 실제 기능 해금
        var initialCash = account.Cash; // 지원 범위와 체결 차액을 확인할 현금
        var initialTrades = account.TradeHistory.Count; // 부분 체결을 검증할 시작 원장
        var invalid = new[] { new DiversifiedBuyTarget(0, 50), new DiversifiedBuyTarget(1, 40) }; // 합계가 모자란 비중
        Require(account.ExecuteDiversifiedBuy(budget, invalid, confirmed: true).Error == MarketOrderError.InvalidAllocation, "90% 비중의 분산 매수 접수"); // 잘못된 합계의 전체 체결 거절
        var duplicate = new[] { new DiversifiedBuyTarget(0, 50), new DiversifiedBuyTarget(0, 50) }; // 하나를 중복 선택한 대상
        Require(account.ExecuteDiversifiedBuy(budget, duplicate, confirmed: true).Error == MarketOrderError.InvalidAllocation, "중복 종목으로 분산 매수 허용"); // 서로 다른 두 개 이상 조건
        var locked = new[] { new DiversifiedBuyTarget(0, 50), new DiversifiedBuyTarget(5, 50) }; // B등급 전에는 잠긴 아르카코인
        Require(account.ExecuteDiversifiedBuy(budget, locked, confirmed: true).Error == MarketOrderError.StockLocked, "잠긴 종목을 포함한 묶음 체결"); // 기존 종목 해금 규칙 적용
        Require(account.ExecuteDiversifiedBuy(50000L, targets, confirmed: true).Error == MarketOrderError.InsufficientCash, "한 주를 살 수 없는 비중 허용"); // 전체 주문 무효 확인
        Require(account.ExecuteDiversifiedBuy(budget, targets).Error == MarketOrderError.ConfirmationRequired && account.Cash == initialCash && account.TradeHistory.Count == initialTrades, "미확인 또는 실패한 묶음의 부분 체결"); // 전체 확인 전 하나도 체결하지 않는 상태
        var preview = account.PreviewDiversifiedBuy(budget, targets); // 실제 시세와 비용으로 준비한 주문 확인
        Require(preview.Error == MarketOrderError.None && preview.Legs.Count == 2 && preview.Legs[0].Cost <= 700000L && preview.Legs[1].Cost <= 300000L, "비중별 수수료 포함 예산 초과"); // 각 목표 비중의 지출 한도 검사
        var result = account.ExecuteDiversifiedBuy(budget, targets, confirmed: true); // 실제 두 종목 시장가 체결
        Require(result.Error == MarketOrderError.None && account.Cash == initialCash - preview.TotalCost && account.TradeHistory.Count == initialTrades + 2, "분산 매수 현금 또는 체결 원장 불일치"); // 묶음의 전체 비용과 실제 잔고 비교
        Require(result.Legs.All(leg => account.GetShares(leg.StockIndex) == leg.Shares), "분산 매수의 실제 보유량 불일치"); // 종목별 정수 배분 확인
        campaign.AdvanceMinutes(10); // 현재 거래일의 시장 마감 시점
        Require(account.PreviewDiversifiedBuy(budget, targets).Error == MarketOrderError.MarketClosed, "마감 뒤 분산 시장가 주문 허용"); // 기존 개장 제약 적용
    }

    private static void CheckIndustryCorrelation() // 예상값이 분명한 캔들과 실제 등급으로 통계 확인
    {
        var positive = Candles(110, 95, 120); // 방향과 크기가 다른 첫 종목 수익률
        var negative = Candles(90, 105, 80); // 각 시점에서 정확히 반대로 움직이는 두 번째 종목
        var flat = Candles(100, 100, 100); // 분산 자체가 없는 다른 시계열
        Require(Math.Abs(MarketChartAnalytics.GetCorrelation(positive, negative).Value + 1d) < 1e-10d, "반대 수익률 상관 불일치"); // 정확히 역방향인 수익률의 계수
        Require(Math.Abs(MarketChartAnalytics.GetCorrelation(positive, positive).Value - 1d) < 1e-10d, "동일 수익률 상관 불일치"); // 동일 표본의 최대 계수
        Require(MarketChartAnalytics.GetCorrelation(positive, flat) == null && MarketChartAnalytics.GetCorrelation(positive, Candles(100, 90)) == null, "표본 부족 또는 평탄한 시세의 계수 노출"); // 통계가 정의되지 않는 조건 확인
        var campaign = new TradingCampaign(new MarketEngine(new ReservedOrderChecks.RallyRandom()), startingCash: 250000000L); // B등급까지 실제 거래할 계좌
        Require(campaign.Account.GetIndustryCorrelation(0, 1) == null, "초기 등급의 상관 보기 허용"); // 통계가 있어도 잠긴 계정은 접근 차단
        EarnRank(campaign); // 실제 시장가 매도로 B에 도달
        Require(campaign.Account.Rank == StockUnlockRank.B && campaign.Account.CanUseAdvancedChart && campaign.Account.GetIndustryCorrelation(0, 1).HasValue, "B등급 상관 보기의 실제 시세 연결 실패"); // 관측 가능한 다른 산업의 계수 공개
    }

    private static MarketCandle[] Candles(params int[] closes) // 같은 시각과 같은 시작 가격을 갖는 통계 입력 만들기
    {
        return closes.Select((close, index) => new MarketCandle(TimeSpan.FromMinutes(index * 10), 100, close)).ToArray(); // 확정 종가의 실제 10분봉 배열
    }

    private static void EarnRank(TradingCampaign campaign) // 첫 장의 수익을 시장가 매도에서 실현
    {
        var account = campaign.Account; // 실제 현금과 비용 확인
        var shares = (int)(account.Cash / (campaign.Engine.Quotes[0].Price * (1m + account.FeeRate))); // 모든 비용을 감당하는 정수 수량
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, shares, confirmed: true).Error == MarketOrderError.None, "등급 검증 시장가 매수 실패"); // 처음 보유량 확보
        campaign.AdvanceMinutes(380); // 상승을 반영하고 종가 직전까지 진행
        Require(account.ExecuteMarketOrder(OrderSide.Sell, 0, shares, confirmed: true).Error == MarketOrderError.None, "등급 검증 실현 매도 실패"); // 검증 대상의 실제 누적 수익 확보
    }

    private static void Require(bool condition, string message) // 다음 검증 전에 위반된 조건을 알림
    {
        if (!condition) // 예상한 가격·해금·계좌 상태와 결과 비교
        {
            throw new InvalidOperationException(message); // 재현할 수 있는 구체적인 실패 출력
        }
    }
}
