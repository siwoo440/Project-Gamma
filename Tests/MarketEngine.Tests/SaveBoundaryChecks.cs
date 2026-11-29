using System; // 저녁 시각과 테스트 예외
using System.Linq; // 복원 전후의 가격·캔들·뉴스 비교
using ProjectGamma.Market; // 실제 게임의 외출·취침·저장 진행

internal static class SaveBoundaryChecks // 시장 시간을 건너는 생활 행동의 저장 회귀 검증
{
    internal static void Run() // 외출과 월초 취침의 독립 복구 시나리오 실행
    {
        CheckAwayBeforeMarketClose(); // 장중 외출 중 상태와 복원 이후 100틱 비교
        CheckSleepAtMonthlyBoundary(); // 자정 전후와 월초 스냅샷의 정확한 시간 복구
        Console.WriteLine("외출·취침 저장 재현 검증 2개 통과"); // 확인한 생활 진행의 회귀 결과 출력
    }

    private static void CheckAwayBeforeMarketClose() // 현재 방문 장소와 다음 시장 상태가 복구되는지 확인
    {
        var original = new TradingCampaign(731); // 실제 시장과 생활 시간에 같은 시드 사용
        original.AdvanceMinutes(310); // 14시 10분의 장중 서점 출발 시각 준비
        Require(original.TryStartOuting(OutingPlace.Bookstore), "장중 서점 출발 실패"); // 폐장 이후까지 이어지는 일정의 실제 출발
        original.AdvanceRealTime(0.8d); // 체류 도중의 부분 게임 시간을 기록할 준비
        var restored = TradingCampaign.RestoreSave(original.CaptureSave()); // 같은 일차의 실제 외출 상태 복원
        Require(restored.CurrentOuting?.Place.Id == OutingPlace.Bookstore && restored.CurrentOuting?.ArrivalMinute == original.CurrentOuting?.ArrivalMinute && restored.OutingReturnMinute == original.OutingReturnMinute && restored.TimeOfDay == original.TimeOfDay, "외출 장소·실제 도착 시각·남은 귀가 시간 복원 실패"); // 다른 장소나 이미 시간이 지난 상태로 돌아오는지 검사
        Require(!restored.TryReadRoomMail() && !restored.TrySleep() && !restored.TryStartOuting(OutingPlace.Bank), "복원한 외출에서 방 행동 또는 이중 외출 허용"); // 저장을 읽어도 현재 위치의 행동 제한 적용
        original.AdvanceRealTime(1.2d); // 저장 전 남은 프레임에서 같은 다음 틱 진행
        restored.AdvanceRealTime(1.2d); // 복구한 시장 시간에서도 당시 프레임의 나머지 적용
        CompareMarket(original, restored, "외출 복구 바로 뒤"); // 장소 이동 중에도 가격·뉴스와 틱 비교
        Require(original.TryReturnFromOuting() && restored.TryReturnFromOuting() && !restored.IsAwayFromRoom && restored.LastSettlement.Day == 1 && restored.LastSettlement.ClosingValue == original.LastSettlement.ClosingValue, "귀가 중 장 마감 또는 단일 정산 복구 실패"); // 귀가 과정의 정산과 방 이동 전후 비교
        CompareNextHundredTicks(original, restored); // 이후 세 거래일에 걸친 시장 무결성 확인
    }

    private static void CheckSleepAtMonthlyBoundary() // 자정을 넘어 다음 달 첫 개장과 늦잠을 재현
    {
        var original = new TradingCampaign(new MarketEngine(731), startingCash: 65000000L); // 새 달을 통과할 수 있는 경계 검증용 잔고
        while (original.TradingDay < 21) // 첫 달의 마지막 거래일까지 정상 취침으로 이동
        {
            original.AdvanceMinutes(390); // 이전 거래일의 전체 시세와 비용 적용
            Require(original.TrySleep(), "월초 시험 전 거래일 취침 실패"); // 명시한 거래일 경계 통과 확인
        }
        original.AdvanceMinutes(895); // 월말 23시 55분의 취침 직전 상태
        var restored = TradingCampaign.RestoreSave(original.CaptureSave()); // 자정 경계 전의 생활 시각을 저장한 그대로 복원
        Require(restored.TradingDay == 21 && restored.TimeOfDay == TimeSpan.FromMinutes(1435), "자정 직전 저장의 거래일 또는 생활 시각 오류"); // 취침이 아직 시작되지 않은 상태 확인
        byte[] originalMonth = null; // 원본이 첫 개장 시 생성할 월초 상태
        byte[] restoredMonth = null; // 불러오기 이후 같은 월초 상태를 검증할 사본
        original.MonthStarted += () => originalMonth = original.CaptureSave(); // 바로 개장하는 경계에서 진행 기록
        restored.MonthStarted += () => restoredMonth = restored.CaptureSave(); // 복원된 세션의 같은 월초 진행 기록
        Require(original.AdvanceMinutes(5) && restored.AdvanceMinutes(5) && restored.TradingDay == 22 && restored.LateWake && restored.Engine.TickCount == 6, "자동 취침 뒤 다음 달의 10시 기상 복구 실패"); // 원본과 복원 모두 같은 자정 자동 취침 처리
        Require(originalMonth != null && restoredMonth != null && originalMonth.SequenceEqual(restoredMonth), "늦잠이 월초 스냅샷에 섞이거나 월초 저장 중복 발생"); // 별도로 수신한 같은 09시 월초 상태 검증
        var restoredAtOpening = TradingCampaign.RestoreSave(restoredMonth); // 새 달이 처음 열린 시간의 실제 스냅샷 복원
        Require(restoredAtOpening.TradingDay == 22 && restoredAtOpening.Engine.TickCount == 0 && restoredAtOpening.TimeOfDay == TimeSpan.FromHours(9) && !restoredAtOpening.LateWake && restoredAtOpening.DayOfMonth == 1, "스냅샷에서 늦잠 이전 월초 09시 개장 복원 실패"); // 현재 진행의 늦잠과 최초 월초 파일을 구분
        var restoredAfterWake = TradingCampaign.RestoreSave(restored.CaptureSave()); // 늦게 일어난 이후에 별도로 수동 저장
        Require(restoredAfterWake.TimeOfDay == TimeSpan.FromHours(10) && restoredAfterWake.LateWake, "늦잠 이후 저장의 시계 또는 실제 기상 상태 오류"); // 월초 스냅샷과 별도의 10시 진행 유지
        CompareNextHundredTicks(original, restoredAfterWake); // 취침 이후 복원도 이후 시세가 같아야 하는 조건 확인
    }

    private static void CompareNextHundredTicks(TradingCampaign original, TradingCampaign restored) // 여러 거래일에 걸친 같은 틱 100개를 비교
    {
        for (var count = 0; count < 100; count++) // 계획에서 정한 복귀 뒤 시세 검증 길이
        {
            if (!original.Engine.IsOpen) // 현재 거래일이 이미 정산된 경우 확인
            {
                Require(!restored.Engine.IsOpen && original.TrySleep() && restored.TrySleep(), "시장 재현 중 복원한 정산 또는 취침 전환 불일치"); // 원본과 같은 날에 정상 취침 진행
            }
            original.AdvanceMinutes(10); // 실제 다음 시장 틱에 해당하는 시간을 진행
            restored.AdvanceMinutes(10); // 불러온 시장도 같은 시세 틱까지 진행
            CompareMarket(original, restored, $"복원 이후 {count + 1}틱"); // 중간 한 틱이라도 시세와 뉴스가 달라지면 실패
        }
    }

    private static void CompareMarket(TradingCampaign original, TradingCampaign restored, string stage) // 거래일과 모든 종목 및 공개 이력을 동일한 시각에서 비교
    {
        Require(original.TradingDay == restored.TradingDay && original.Engine.TickCount == restored.Engine.TickCount && original.TimeOfDay == restored.TimeOfDay && original.Account.Cash == restored.Account.Cash, $"{stage} 시간 또는 가용 현금 불일치"); // 비용과 게임 시각의 복원 일치 확인
        Require(original.Engine.Quotes.Select(quote => quote.Price).SequenceEqual(restored.Engine.Quotes.Select(quote => quote.Price)) && original.Engine.NewsHistory.SequenceEqual(restored.Engine.NewsHistory), $"{stage} 종목별 가격 또는 발행 기사 불일치"); // 실제 가격 엔진에서 재현한 모든 결과 확인
        for (var stock = 0; stock < original.Engine.Quotes.Count; stock++) // 화면에 사용하는 6개 종목의 캔들 비교
        {
            Require(original.Engine.GetCandles(stock).SequenceEqual(restored.Engine.GetCandles(stock)), $"{stage} {stock + 1}번 종목의 10분봉 이력 불일치"); // 가격 이력의 시각·고가·저가·시가·종가 일치 확인
        }
    }

    private static void Require(bool condition, string detail) // 실패한 외출·취침 단계의 정확한 근거 전달
    {
        if (!condition) // 회귀 테스트에서 예상한 조건 확인
        {
            throw new InvalidOperationException(detail); // 확인이 필요한 생활 행동과 값 출력
        }
    }
}
