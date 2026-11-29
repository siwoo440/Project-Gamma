using System; // 결과 비교 실패와 종료 시각
using ProjectGamma.Market; // 캠페인 상환과 파산 결과

internal static class CampaignResultChecks // 정상 상환·실패와 정산 경계 검증
{
    internal static void Run() // 캠페인의 상환·파산·만기 경로 검사
    {
        CheckRepayment(); // 장중과 마감의 일부 상환 및 조기 청산
        CheckWealthAndMaturity(); // 높은 순자산의 엔딩과 원금 미상환 만기
        CheckBankruptcy(); // 생활비·순자산·연체 파산의 서로 다른 원인
        Console.WriteLine("상환·캠페인 결산 검증 3개 통과"); // 종료 유형 검증의 성공 결과
    }

    private static void CheckRepayment() // 부분 상환의 정산 및 시장의 즉시 종료 검증
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingDebt: 1000000L); // 보유 현금 안에서 상환할 수 있는 시험 계좌
        var initial = campaign.NetAssets; // 최초 현금에서 원금을 뺀 순자산
        Require(!campaign.TryRepayDebt(99999L) && !campaign.TryRepayDebt(1100000L), "단위 또는 원금보다 큰 금액이 상환됨"); // 잘못된 요청의 상태 변경 방지
        Require(campaign.TryRepayDebt(400000L) && campaign.DebtBalance == 600000L && campaign.Account.Cash == 4600000L && campaign.NetAssets == initial && campaign.MonthlyInterest == 9000L, "부분 상환 뒤 현금·순자산·이자 불일치"); // 원금과 현금의 동시 차감 및 이자율 확인
        campaign.AdvanceMinutes(390); // 장중 원금을 정산하는 첫 거래일 마감
        Require(campaign.LastSettlement.PrincipalPaid == 400000L && campaign.LastSettlement.MarketChange == 0L && campaign.LastSettlement.DailyChange == -430000L, "장중 원금이 정산 손익에서 잘못 분류됨"); // 시장 손익과 관련 없는 원금·생활비 지출 확인
        Require(campaign.TryRepayDebt(100000L) && campaign.LastSettlement.PrincipalPaid == 500000L && campaign.LastSettlement.ClosingValue == campaign.Account.TotalValue, "당일 정산에 저녁 원금이 반영되지 않음"); // 장중과 저녁 상환을 한 정산에 누적
        Require(campaign.TrySleep() && campaign.AdvanceMinutes(25), "둘째 날 장중 종료 준비 실패"); // 정확한 장중 종료 시각 준비
        var trade = campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true); // 결산에 집계할 실제 매수 한 건
        Require(trade.Error == MarketOrderError.None && campaign.TryRepayDebt(500000L), "원금 전액 상환 실패"); // 마지막 상환으로 원금 0원 도달
        Require(campaign.IsComplete && campaign.Result.Outcome == CampaignOutcome.RepaidEarly && campaign.Result.Day == 2 && campaign.Result.TradeCount == 1 && campaign.Result.NetAssets == campaign.NetAssets, "조기 청산 결과 및 체결 건수 불일치"); // 최종 날짜와 자산 및 체결 통계 확인
        Require(!campaign.Engine.IsOpen && campaign.TimeOfDay == TimeSpan.FromMinutes(565) && !campaign.AdvanceMinutes(10) && !campaign.TrySleep() && !campaign.TryRepayDebt(100000L), "종료 뒤 시간 또는 원금이 다시 변경됨"); // 장중 청산 이후에도 최종 결과와 시각 보존
        Require(campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true).Error == MarketOrderError.MarketClosed && campaign.Account.TradeHistory.Count == 1, "종료 이후 거래가 체결됨"); // 실제 거래 진입점의 종료 차단 확인
    }

    private static void CheckWealthAndMaturity() // 높은 자산 성공과 상환 기간 이후 실패 확인
    {
        var wealthy = new TradingCampaign(new MarketEngine(42), startingCash: 1000100000L, startingDebt: 100000L); // 상환 후 순자산 10억 원의 경계 조건
        Require(wealthy.TryRepayDebt(100000L) && wealthy.Result.Outcome == CampaignOutcome.TopInvestor, "최고의 투자자 엔딩 기준 불일치"); // 정확한 기준 금액에서 숨은 엔딩 판정
        var maturity = new TradingCampaign(new MarketEngine(42), dayLimit: 2, startingDebt: 1000000L); // 완납하지 않고 정산할 둘째 날 설정
        AdvanceThroughClose(maturity, 2, payInterest: true); // 정해진 기간의 마지막 거래일 정산
        Require(maturity.Result.Outcome == CampaignOutcome.Maturity && maturity.Result.DebtBalance == 1000000L && maturity.Result.Day == 2 && !maturity.TrySleep(), "만기 미상환으로 캠페인이 종료되지 않음"); // 잔여 채무와 최종 거래일 확인
        var normal = new TradingCampaign(new MarketEngine(42), startingCash: 5000000L, startingDebt: 100000L); // 126일을 넘겨 상환할 기본 엔딩 계좌
        AdvanceThroughClose(normal, 126, payInterest: true); // 연체 없이 조기 상환 기준일까지 유지
        Require(normal.TrySleep() && normal.TryRepayDebt(100000L) && normal.Result.Outcome == CampaignOutcome.Repaid && normal.Result.Day == 127, "127일째 일반 청산 조건 불일치"); // 일반과 조기 청산의 분기 확인
    }

    private static void CheckBankruptcy() // 파산 유예와 세 가지 실패 조건 검증
    {
        var negative = new TradingCampaign(42); // 순자산 기준보다 아래인 보통 난이도 시작값
        AdvanceThroughClose(negative, 21, payInterest: true); // 첫 달 모든 거래일과 보호 기간 진행
        Require(!negative.IsComplete && negative.TrySleep(), "21거래일 보호 기간 안에 파산"); // 신규 보호 기간 적용 확인
        AdvanceThroughClose(negative, 22, payInterest: false); // 보호 종료 뒤 계속 낮은 순자산 검사
        Require(negative.Result.Outcome == CampaignOutcome.Bankruptcy && negative.Result.Reason == BankruptcyReason.NegativeNetAssets, "순자산 3거래일 파산 실패"); // 시작 자산이 계속 낮은 실제 실패 경로 확인
        var living = new TradingCampaign(new MarketEngine(42), startingCash: 0L, startingDebt: 100000L); // 순자산 파산 기준은 넘지만 생활비가 없는 계좌
        AdvanceThroughClose(living, 22, payInterest: false); // 신규 보호 종료까지 생활비 부족 상태 유지
        Require(living.Result.Reason == BankruptcyReason.UnpaidLivingCosts && living.LivingCostMissedStreak == 22, "생활비 미납의 독립 파산 판정 실패"); // 동일 원인으로 장기 미납한 경우 확인
        var overdue = new TradingCampaign(new MarketEngine(42), startingDebt: 1000000L); // 순자산과 생활비 조건을 충족하는 연체 시험
        AdvanceThroughClose(overdue, 48, payInterest: false); // 세 달 각 5거래일의 이자 기한 경과
        Require(overdue.Result.Reason == BankruptcyReason.UnpaidInterest && overdue.ConsecutiveOverdue == 3 && overdue.Result.Day == 48, "3개월 연속 연체의 파산 판정 실패"); // 다른 파산 경로 없이 이자 연체 결과 확인
    }

    private static void AdvanceThroughClose(TradingCampaign campaign, int last, bool payInterest) // 목표 날짜에 도달할 때까지 정상 장 진행
    {
        while (campaign.TradingDay <= last && !campaign.IsComplete) // 종료하지 않은 거래일들을 차례로 검증
        {
            campaign.AdvanceMinutes(390); // 실제 시장 39틱과 정산 처리
            if (payInterest && campaign.InterestPaymentAvailable) // 제때 수납할 경로에서 고지서 납부 확인
            {
                Require(campaign.TryPayInterest(), "월 이자 정상 납부 실패"); // 가능한 달에는 한 번만 이자 지출
            }
            if (campaign.TradingDay == last || !campaign.TrySleep()) // 목표 마감 또는 캠페인 종료 확인
            {
                return; // 목표 정산값을 유지한 채 검증 반환
            }
        }
    }

    private static void Require(bool condition, string message) // 실패한 캠페인 경계의 상세 문구
    {
        if (!condition) // 실제 결과와 예상 조건 비교
        {
            throw new InvalidOperationException(message); // 실패한 종료 경로를 출력에 전달
        }
    }
}
