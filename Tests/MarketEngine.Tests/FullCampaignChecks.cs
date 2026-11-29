using System; // 회귀 검증 예외와 원화 비교
using System.Collections.Generic; // 거래일별 정산 재현 결과
using System.Linq; // 동일 시드의 전체 시세 비교
using ProjectGamma.Market; // 실제 시장·정산·캠페인

internal static class FullCampaignChecks // 252거래일 전체 시장과 경제 통합 검증
{
    private const long StartingCash = 70000000L; // 파산 유예와 별도로 장기 정산을 검증할 시험 시작 현금
    private const long StartingDebt = 50000000L; // 보통 난이도의 실제 원금
    private const int Seed = 20261129; // 동일한 시장으로 비교할 고정 시드

    internal static void Run() // 정상 마감과 늦잠 및 성공·만기 비교
    {
        Require(TradingCampaign.TradingDayLimit == 252 && TradingCampaign.TradingDaysPerMonth == 21, "캠페인의 12개월 한도 불일치"); // 기획서의 기간과 월 길이 확인
        var byMinutes = RunCampaign(tickByTick: false, repayOnLastDay: false); // 생활 시간 경과를 사용해 모든 거래일 정산
        var byFrames = RunCampaign(tickByTick: true, repayOnLastDay: false); // 실제 시간 경과를 사용해 같은 시장 재현
        Require(byMinutes.SequenceEqual(byFrames), "252거래일 중 시간 진행 방식에 따라 시세 또는 정산 변경"); // 동일 시드의 종가·거래·정산 전부 비교
        RunCampaign(tickByTick: false, repayOnLastDay: true); // 마지막 날 장중에 정상 청산하는 경로
        Console.WriteLine("252거래일 통합 검증 3회 통과"); // 실제 기간을 완주한 재현과 상환 결과 표시
    }

    private static IReadOnlyList<string> RunCampaign(bool tickByTick, bool repayOnLastDay) // 월 이자와 생활비를 검증하며 만기 또는 상환까지 실행
    {
        var campaign = new TradingCampaign(new MarketEngine(Seed), startingCash: StartingCash, startingDebt: StartingDebt); // 생산 캠페인에서 장기 검증용 초기 현금만 설정
        var account = campaign.Account; // 실제 거래도 경제 정산에 포함할 계좌
        var trace = new List<string>(TradingCampaign.TradingDayLimit); // 실행 방식이 달라도 동일해야 할 마감 비교 자료
        var accumulatedMarketChange = 0L; // 거래 비용과 가격 변동에서 발생한 전체 순변동
        var paidMonths = 0; // 실제로 납부한 월 이자 고지서 수
        var priorClose = StartingCash; // 전일에 확정한 경제 정산 기준값
        for (var day = 1; day <= TradingCampaign.TradingDayLimit; day++) // 1일부터 252일까지 순서대로 시뮬레이션
        {
            var expectedLate = day > 1 && (day - 1) % 17 == 0; // 정해진 날짜마다 자정을 넘겨 10시에 기상
            Require(day == campaign.TradingDay && campaign.Phase == TradingPhase.Trading && campaign.LateWake == expectedLate, $"{day}거래일 개장 또는 늦잠 처리 불일치"); // 달이 넘어가도 실제 날짜와 시장 상태 확인
            Require(campaign.Engine.TickCount == (expectedLate ? 6 : 0), $"{day}거래일 기상 전 틱 처리 불일치"); // 늦잠에 사용한 정확한 60분 확인
            if (campaign.DayOfMonth == 1) // 매월 첫날 새로 주식 보유 시작
            {
                Require(account.ExecuteMarketOrder(OrderSide.Buy, 1, 2, confirmed: true).Error == MarketOrderError.None, $"{day}거래일 월초 매수 실패"); // 12개월에 걸친 실제 체결 이력 추가
            }
            if (campaign.DayOfMonth == TradingCampaign.TradingDaysPerMonth) // 모든 달의 마지막 날짜 확인
            {
                Require(account.ExecuteMarketOrder(OrderSide.Sell, 1, 2, confirmed: true).Error == MarketOrderError.None, $"{day}거래일 월말 매도 실패"); // 최근 보유 원가와 매도 세금을 정산에 반영
            }
            if (day == TradingCampaign.TradingDayLimit && repayOnLastDay) // 마지막 날의 장중 상환 요청
            {
                Require(campaign.TryRepayDebt(campaign.DebtBalance), "252거래일 장중 전액 상환 실패"); // 마지막 거래일에도 가능한 상환을 실제 실행
                Require(campaign.Result.Outcome == CampaignOutcome.Repaid && campaign.Result.Day == 252 && campaign.Result.DebtBalance == 0L && campaign.Result.TradeCount == 24, "252일 정상 청산 엔딩 또는 체결 합계 불일치"); // 마지막 날 상환 성공과 모든 거래 통계 확인
                Require(campaign.LastSettlement.ClosingValue - priorClose == campaign.LastSettlement.DailyChange && campaign.TotalInterestPaid == 9000000L, "상환 성공 최종 정산의 자산 또는 이자 불일치"); // 마지막 장중 정산과 12번의 이자 확인
                break; // 종료 이후 추가 틱 없이 최종 결과 보존
            }

            CloseMarket(campaign, tickByTick); // 정상 마감까지 남은 틱 실행
            Require(campaign.TimeOfDay == TimeSpan.FromMinutes(930) && campaign.Engine.TickCount == 39 && campaign.LastSettlement.Day == day, $"{day}거래일 거래 마감 불일치"); // 15시 30분과 실제 시장 경계 확인
            if (campaign.DayOfMonth == 1) // 매달 첫 거래일의 이자 납부 확인
            {
                Require(campaign.TryPayInterest(), $"{day}거래일 월 이자 납부 실패"); // 당월 이자와 다음 날 평가 기준 반영
                paidMonths++; // 실제 성공한 월 이자 납부 횟수 누적
            }
            var settled = campaign.LastSettlement; // 마감과 오늘 납부를 모두 반영한 정산
            accumulatedMarketChange += settled.MarketChange; // 매일의 종가 변동과 매매 실현 비용 누적
            Require(settled.LivingCostPaid == TradingCampaign.DailyLivingCost && settled.ClosingValue == account.TotalValue && settled.ClosingValue - priorClose == settled.DailyChange, $"{day}거래일 정산과 총평가액 불일치"); // 모든 날짜에 동일한 총평가액 공식 적용
            Require(campaign.NetAssets == account.TotalValue - campaign.DebtBalance && campaign.ConsecutiveOverdue == 0, $"{day}거래일 순자산 또는 연체 불일치"); // 현재 평가액에서 원금을 정확히 차감
            var prices = string.Join(",", campaign.Engine.Quotes.Select(quote => quote.Price)); // 여섯 종목의 시나리오별 확정 종가
            trace.Add($"{day}|{prices}|{settled.ClosingValue}|{settled.MarketChange}|{settled.InterestPaid}|{account.TradeHistory.Count}"); // 두 시간 진행 경로에서 비교할 정산 기록
            priorClose = settled.ClosingValue; // 다음 거래일 순변동과 비교할 기준 자산
            if (day < TradingCampaign.TradingDayLimit) // 다음 거래일 진행이 허용되는 상태 확인
            {
                Require(day % 17 == 0 ? campaign.AdvanceMinutes(510) : campaign.TrySleep(), $"{day}거래일에 다음 날로 이동 실패"); // 자정 자동 취침과 정상 취침을 서로 다른 날에 검증
            }
        }

        if (!repayOnLastDay) // 만기 결과의 252거래일 전체 정산 검사
        {
            Require(paidMonths == 12 && campaign.TotalInterestPaid == 9000000L && trace.Count == 252, "12개월 이자 또는 전체 거래일 수 불일치"); // 특정 날을 생략하지 않고 실제 월 이자 12회 납부
            Require(account.TotalValue == StartingCash + accumulatedMarketChange - 7560000L - 9000000L && account.GetShares(1) == 0 && account.TradeHistory.Count == 24, "연간 지출·시장 손익·최종 계좌 불일치"); // 252일 생활비, 12개월 이자와 24건 매매를 대조
            Require(campaign.Result.Outcome == CampaignOutcome.Maturity && campaign.Result.Day == 252 && campaign.Result.DebtBalance == StartingDebt, "252일 만기 결과 불일치"); // 원금을 남기고 마감한 최종 규칙 확인
        }
        Require(campaign.IsComplete && !campaign.TrySleep() && !campaign.AdvanceMinutes(390), "완주한 캠페인에서 253거래일 진입"); // 성공과 만기 모두 종료 경계를 유지
        return trace; // 동일 시드 시간 진행 비교에 결과 전달
    }

    private static void CloseMarket(TradingCampaign campaign, bool tickByTick) // 실제 시간 경로와 생활 시간 경로를 선택해 마감
    {
        if (tickByTick) // 프레임 경과 시간으로 시세를 진행할 경우 확인
        {
            while (campaign.Engine.IsOpen) // 현재 거래일의 마지막 고정 틱까지 진행
            {
                campaign.AdvanceRealTime(2d); // 실제 시계에서 10분봉 하나에 해당하는 시간 적용
            }
            return; // 프레임 경로의 완전한 장 마감
        }
        campaign.AdvanceMinutes(930 - (int)campaign.TimeOfDay.TotalMinutes); // 늦잠으로 지나간 시간을 빼고 폐장 시각까지 이동
    }

    private static void Require(bool condition, string message) // 거래일별 실패 원인 확인
    {
        if (!condition) // 기대한 시세·정산·종료 조건 확인
        {
            throw new InvalidOperationException(message); // 틀린 거래일과 원인을 출력
        }
    }
}
