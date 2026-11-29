using System; // 시각과 검증 예외
using System.Linq; // 종목별 시세 및 10분봉 비교
using ProjectGamma.Market; // 거래일과 시장 엔진

internal static class CampaignClockChecks // 생활 시각과 시장 틱의 통합 검증
{
    internal static void Run() // 장 시작과 종료 경계 검증
    {
        CheckImmediateOpening(); // 첫날의 09시 즉시 개장
        CheckMinuteBoundaries(); // 10분 미만 행동과 실시간 틱 합산
        CheckBatchMatchesLiveTicks(); // 장중 행동과 실시간 시세의 일치
        CheckEveningAndSleep(); // 폐장 후 가격 고정과 정상 기상
        CheckMidnightAndLateWake(); // 강제 취침과 다음 날 놓친 여섯 틱
        Console.WriteLine("생활 시간·시장 틱 검증 5개 통과"); // 시간 규칙 검사 결과
    }

    private static void CheckImmediateOpening() // 첫 거래일의 시작 시각과 주문 가능 여부
    {
        var campaign = new TradingCampaign(42); // 고정 시드의 첫 거래일
        Require(campaign.Phase == TradingPhase.Trading && campaign.TimeOfDay == TimeSpan.FromHours(9), "첫 거래일이 09:00에 바로 개장하지 않음"); // 대기 없는 첫날 개장 확인
        Require(campaign.Phase == TradingPhase.Trading && campaign.Engine.TickCount == 0 && campaign.Engine.Quotes[0].Price == 35000, "첫 개장에서 틱 추가 또는 가격 갭 발생"); // 첫날 기준가와 개장 상태 확인
        var order = campaign.Account.PreviewMarketOrder(OrderSide.Buy, 0, 1); // 시작 직후 시장가 주문 확인
        Require(order.Error == MarketOrderError.None && !campaign.AdvanceMinutes(0) && !campaign.TrySleep(), "개장 직후 주문 또는 시각 규칙 불일치"); // 즉시 주문과 장중 취침 제한 확인
        campaign.AdvanceRealTime(2d); // 조작 없이 개장 첫 틱 경과
        Require(campaign.Engine.TickCount == 1 && campaign.TimeOfDay == new TimeSpan(9, 10, 0), "별도 개장 동작 없이 첫 봉이 나타나지 않음"); // 자동 시장 진행
    }

    private static void CheckMinuteBoundaries() // 수동 시간과 실시간의 같은 틱 경계 사용
    {
        var campaign = new TradingCampaign(42); // 개장 직후의 경계 시각 검증
        campaign.AdvanceMinutes(5); // 장중에 5분 행동
        Require(campaign.TimeOfDay == new TimeSpan(9, 5, 0) && campaign.Engine.TickCount == 0, "5분 경과에 첫 틱을 앞당김"); // 경과 시간만 반영
        campaign.AdvanceRealTime(0.8d); // 실시간 0.8초로 게임 4분 경과
        Require(campaign.TimeOfDay == new TimeSpan(9, 9, 0) && campaign.Engine.TickCount == 0, "10분봉이 경계 전에 닫힘"); // 분 단위 진행과 미완성 봉 유지
        campaign.AdvanceRealTime(0.2d); // 나머지 1분이 되는 프레임
        Require(campaign.TimeOfDay == new TimeSpan(9, 10, 0) && campaign.Engine.TickCount == 1, "나뉜 실제 시간과 행동 시간의 틱 합산 오류"); // 09시 10분의 첫 10분봉 확인
    }

    private static void CheckBatchMatchesLiveTicks() // 같은 시드에서 수동 경과와 실시간 결과 비교
    {
        var action = new TradingCampaign(42); // 장중 시간을 한 번에 보내는 캠페인
        var live = new TradingCampaign(42); // 실시간으로 같은 틱을 보내는 캠페인
        action.AdvanceMinutes(16 * 10); // 09시부터 16틱을 일괄 처리
        for (var tick = 0; tick < 16; tick++) // 같은 실제 시간의 순차 틱
        {
            live.AdvanceRealTime(2d); // 기본 배속으로 한 틱씩 진행
        }
        Require(action.Engine.TickCount == 16 && action.TimeOfDay == live.TimeOfDay, "일괄 진행에서 5틱 프레임 제한으로 시간을 잃음"); // 프레임 제한과 행동 진행의 분리 확인
        Require(action.Engine.Quotes.SequenceEqual(live.Engine.Quotes) && action.Engine.PublishedNews.SequenceEqual(live.Engine.PublishedNews), "행동 경과와 실시간의 가격·뉴스 불일치"); // 같은 시장 계산 순서 확인
        for (var index = 0; index < action.Engine.Quotes.Count; index++) // 모든 종목의 10분봉 비교
        {
            Require(action.Engine.GetCandles(index).SequenceEqual(live.Engine.GetCandles(index)), "행동 경과와 실시간의 캔들 불일치"); // 종목별 동일한 캔들 이력
        }
    }

    private static void CheckEveningAndSleep() // 폐장 이후 시장과 생활 시간 분리
    {
        var campaign = new TradingCampaign(42); // 정산과 취침 검증용 첫 거래일
        campaign.AdvanceMinutes(389); // 15시 29분까지 진행
        Require(campaign.Engine.IsOpen && campaign.LastSettlement.Day == 0, "15:30 이전에 정산 발생"); // 마지막 거래 분의 주문 가능 확인
        campaign.AdvanceMinutes(1); // 39번째 틱으로 장 마감
        var closingQuotes = campaign.Engine.Quotes; // 저녁에도 유지해야 할 종가
        Require(campaign.Phase == TradingPhase.Evening && campaign.Engine.TickCount == 39 && campaign.Account.Cash == 4970000, "39틱 마감 또는 생활비 정산 누락"); // 15시 30분의 단일 정산 확인
        campaign.AdvanceRealTime(80d); // 생활 시간에서의 실시간 대기
        Require(campaign.TimeOfDay == new TimeSpan(15, 30, 0), "저녁 실시간 대기로 시각이 이동함"); // 수동 행동 전 저녁 시각 유지
        campaign.AdvanceMinutes(200); // 저녁 생활 행동
        Require(campaign.TimeOfDay == new TimeSpan(18, 50, 0) && campaign.Account.Cash == 4970000 && ReferenceEquals(closingQuotes, campaign.Engine.Quotes), "저녁 진행 중 가격 또는 정산이 변경됨"); // 저녁 동안 추가 틱과 정산 차단
        Require(campaign.TrySleep() && campaign.TradingDay == 2 && campaign.TimeOfDay == TimeSpan.FromHours(9) && !campaign.LateWake, "정상 취침 후 09:00 즉시 개장 실패"); // 정상 취침 후 별도 대기 없이 시작
        Require(!ReferenceEquals(closingQuotes, campaign.Engine.Quotes), "새 거래일 개장 시가가 갱신되지 않음"); // 전일 종가 기준의 갭 시가 적용
        Require(campaign.Engine.IsOpen && campaign.Engine.TickCount == 0 && campaign.Engine.GetCandles(0).Count == 0, "새 거래일 09:00의 첫 봉 초기화 실패"); // 09시 시가와 새 거래 이력
    }

    private static void CheckMidnightAndLateWake() // 자정 강제 취침과 첫 여섯 틱
    {
        var forced = new TradingCampaign(17); // 자정에 자동 취침할 캠페인
        var normal = new TradingCampaign(17); // 다음 정상 개장부터 동일 시장을 진행할 대조 캠페인
        forced.AdvanceMinutes(899); // 23시 59분까지 한 번에 진행
        Require(forced.TradingDay == 1 && forced.TimeOfDay == new TimeSpan(23, 59, 0), "자정 이전에 거래일이 바뀜"); // 24시 경계 직전의 날짜 유지
        forced.AdvanceMinutes(30); // 자정을 넘기는 행동은 자정에서 완료
        normal.AdvanceMinutes(390); // 대조군의 첫 거래일 마감
        normal.TrySleep(); // 09시 정상 개장
        normal.AdvanceMinutes(60); // 10시까지 동일한 시장 틱 처리
        Require(forced.TradingDay == 2 && forced.TimeOfDay == TimeSpan.FromHours(10) && forced.Engine.TickCount == 6 && forced.LateWake, "자정 이후 10:00 기상 또는 장중 여섯 틱 누락"); // 다음 날 개장 후 기상 시각 확인
        Require(forced.Engine.Quotes.SequenceEqual(normal.Engine.Quotes) && forced.Engine.GetCandles(0).SequenceEqual(normal.Engine.GetCandles(0)), "늦잠으로 건너뛴 틱의 시장 상태 불일치"); // 독립적인 시장 진행 확인
    }

    private static void Require(bool condition, string reason) // 시간 규칙 검사 실패 처리
    {
        if (!condition) // 예상값과 실제 상태 비교
        {
            throw new InvalidOperationException(reason); // 실패 원인 전달
        }
    }
}
