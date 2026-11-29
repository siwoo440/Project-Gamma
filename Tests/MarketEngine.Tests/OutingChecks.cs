using System; // 시각과 검증 예외
using System.Linq; // 장소 목록과 시장 이력 비교
using ProjectGamma.Market; // 외출 장소와 캠페인 검증 대상

internal static class OutingChecks // 외출 시간과 시장 연결 검증
{
    internal static void Run() // 외출 회귀 검사 실행
    {
        CheckPlaceCatalogAndHours(); // 네 장소의 영업시간과 소요 시간 검증
        CheckOutingUsesMarketClock(); // 장중 왕복과 시장 이력 검증
        CheckEarlyCloseAndEvening(); // 마감을 넘는 외출과 장후 외출 검증
        CheckMarketKeepsMovingWhileAway(); // 외출 중 경과 시간과 중복 체류 검증
        CheckMidnightReturnsHome(); // 편의점 귀가 중 강제 취침 검증
        CheckCampaignEndClearsOuting(); // 캠페인 종료의 외출 상태 검증
        Console.WriteLine("외출 장소·영업시간·기회비용 검증 6개 통과"); // 출발과 귀가 검증 결과 표시
    }

    private static void CheckPlaceCatalogAndHours() // 장소별 시간표와 방문 경계 확인
    {
        var places = OutingCatalog.Places; // 기획서의 외출 장소 목록
        Require(places.Select(place => place.Id).SequenceEqual(new[] { OutingPlace.Bank, OutingPlace.ConvenienceStore, OutingPlace.Bookstore, OutingPlace.ElectronicsStore }), "외출 장소 또는 순서 불일치"); // 네 장소의 식별자 확인
        Require(places.Select(place => place.PlannedMinutes).SequenceEqual(new[] { 120, 60, 120, 180 }), "외출 왕복과 체류 합계 불일치"); // 기획서의 네 왕복 시간 확인
        Require(places.Select(place => place.OpeningMinute).SequenceEqual(new[] { 540, 0, 600, 600 }), "개점 시각 불일치"); // 장소별 개점 경계 확인
        Require(places.Select(place => place.ClosingMinute).SequenceEqual(new[] { 960, 1440, 1200, 1140 }), "폐점 시각 불일치"); // 장소별 폐점 경계 확인
        Require(OutingCatalog.Preview(OutingPlace.Bookstore, 569).Error == OutingError.ClosedAtArrival, "개점 전 도착 허용"); // 09:59 서점 도착 거절 확인
        Require(OutingCatalog.Preview(OutingPlace.Bookstore, 570).CanStart, "10:00 개점과 동시에 입장 불가"); // 이동 중 개점한 서점 방문 확인
        Require(OutingCatalog.Preview(OutingPlace.Bank, 870).CanStart, "16:00 정각에 업무를 마치는 은행 방문 거절"); // 정각 폐점까지 체류 허용 확인
        Require(OutingCatalog.Preview(OutingPlace.Bank, 871).Error == OutingError.NotEnoughOpeningTime, "폐점 이후까지 이어지는 은행 업무 허용"); // 16:01 업무 종료 거절 확인
        Require(OutingCatalog.Preview(OutingPlace.Bank, 930).Error == OutingError.ClosedAtArrival, "16:00 폐점과 동시에 은행 입장 허용"); // 폐점 순간 도착 거절 확인
        Require(OutingCatalog.Preview((OutingPlace)999, 540).Error == OutingError.UnknownPlace, "정의되지 않은 장소 허용"); // 잘못된 장소 번호 거절 확인
        Require(OutingCatalog.Preview(OutingPlace.ConvenienceStore, -1).Error == OutingError.InvalidDeparture, "음수 출발 시각 허용"); // 날짜 밖 출발 거절 확인
    }

    private static void CheckOutingUsesMarketClock() // 은행 방문이 장중 12틱을 소모하는지 확인
    {
        var outing = new TradingCampaign(42); // 외출하는 캠페인
        var reference = new TradingCampaign(42); // 같은 시드의 시계 대조군
        var preview = outing.PreviewOuting(OutingPlace.Bank); // 외출 전 예상 시각과 시장 소모 시간
        Require(preview.ArrivalMinute == 570 && preview.VisitEndMinute == 630 && preview.ReturnMinute == 660 && preview.TradingMinutesAway == 120 && !preview.IncludesMarketClose, "은행 예상 일정 불일치"); // 09:00 출발의 정확한 일정 확인
        Require(!outing.TryStartOuting(OutingPlace.Bookstore) && outing.TimeOfDay == TimeSpan.FromMinutes(540), "거절된 외출로 시장 시각 변경"); // 개점 전 거절의 상태 유지 확인
        Require(outing.TryStartOuting(OutingPlace.Bank) && outing.CurrentOuting?.Place.Id == OutingPlace.Bank && outing.Engine.TickCount == 3, "은행 도착 시간이나 장소 갱신 실패"); // 편도 30분과 현재 장소 확인
        Require(outing.IsAwayFromRoom && outing.OutingReturnMinute == 660 && !outing.TryStartOuting(OutingPlace.ConvenienceStore), "외출 도중 다른 장소로 출발 가능"); // 중복 외출 거절과 귀가 시각 확인
        Require(outing.TryReturnFromOuting() && !outing.IsAwayFromRoom && outing.CurrentOuting == null && !outing.TryReturnFromOuting(), "귀가 이후 외출 상태 남음 또는 중복 귀가 허용"); // 귀가와 장소 초기화 확인
        Require(outing.Engine.TickCount == 12 && outing.TimeOfDay == TimeSpan.FromHours(11), "은행 외출에서 장중 12틱 소모 실패"); // 체류 60분과 귀가 30분 포함 확인
        reference.AdvanceMinutes(120); // 동일한 게임 시간의 일반 경과
        Require(outing.Engine.Quotes.SequenceEqual(reference.Engine.Quotes) && outing.Engine.GetCandles(0).SequenceEqual(reference.Engine.GetCandles(0)) && outing.Engine.PublishedNews.SequenceEqual(reference.Engine.PublishedNews), "외출로 장중 시세·뉴스 진행 순서 변경"); // 시장 경로의 완전한 일치 확인
    }

    private static void CheckEarlyCloseAndEvening() // 거래시간 충돌과 저녁의 시세 유지 확인
    {
        var campaign = new TradingCampaign(42); // 장중 마감 경계 검증 캠페인
        campaign.AdvanceMinutes(330); // 14:30까지 진행
        var lateBank = campaign.PreviewOuting(OutingPlace.Bank); // 마지막 가능한 은행 출발의 예상 일정
        Require(lateBank.CanStart && lateBank.IncludesMarketClose && lateBank.TradingMinutesAway == 60 && lateBank.ReturnMinute == 990, "마감 전후 은행 기회비용 산정 실패"); // 장중 60분과 16:30 귀가 확인
        Require(campaign.TryStartOuting(OutingPlace.Bank) && campaign.TryReturnFromOuting(), "폐장과 겹치는 합법적인 은행 방문 거절"); // 귀가 중 정산 수행 확인
        Require(campaign.Engine.TickCount == 39 && campaign.LastSettlement.Day == 1 && campaign.Account.Cash == 4970000 && campaign.TimeOfDay == TimeSpan.FromMinutes(990), "외출 중 시장 마감 또는 단일 생활비 정산 불일치"); // 15:30 정산과 16:30 귀가 확인
        var quotes = campaign.Engine.Quotes; // 장후 외출 이전의 종가
        var evening = campaign.PreviewOuting(OutingPlace.ElectronicsStore); // 저녁 전자상가의 시간표
        Require(evening.CanStart && evening.TradingMinutesAway == 0 && !evening.IncludesMarketClose, "저녁 외출에 시장 기회비용 표시"); // 저녁 가능 장소의 시장 손실 없음 확인
        Require(campaign.TryStartOuting(OutingPlace.ElectronicsStore) && !campaign.TrySleep() && campaign.TryReturnFromOuting(), "저녁 외출 또는 장소에서의 취침 제한 실패"); // 외출 중 방의 취침 동작 차단 확인
        Require(campaign.TimeOfDay == TimeSpan.FromMinutes(1170) && ReferenceEquals(quotes, campaign.Engine.Quotes), "저녁 외출로 종가 또는 19:30 귀가 시각 변경"); // 폐점 후 귀가 허용과 종가 유지 확인
    }

    private static void CheckMarketKeepsMovingWhileAway() // 체류 도중 실제 시간과 시장 시간 합산 확인
    {
        var campaign = new TradingCampaign(42); // 외출 중 시장이 열린 캠페인
        Require(campaign.AddGroceries(1), "방 행동 검증용 식료품 준비 실패"); // 외출 중 식사 불가 확인에 쓸 재료
        Require(campaign.TryStartOuting(OutingPlace.Bank), "은행 출발 실패"); // 체류 검증용 은행 도착
        Require(!campaign.TryReadRoomMail() && !campaign.TryEatMeal() && !campaign.TryReadNewspaper(), "외출 중 방의 소품 행동 실행 가능"); // 장소에서 우편·식사·신문 사용 차단 확인
        campaign.AdvanceRealTime(4d); // 은행 화면에 머무르는 동안 장중 20분 경과
        Require(campaign.TimeOfDay == TimeSpan.FromMinutes(590) && campaign.Engine.TickCount == 5 && campaign.OutingReturnMinute == 660, "외출 화면이 시장을 멈추거나 체류 시간을 중복 청구"); // 실시간 체류에 따른 동일 귀가 시각 확인
        Require(campaign.TryReturnFromOuting() && campaign.Engine.TickCount == 12 && campaign.TimeOfDay == TimeSpan.FromMinutes(660), "체류 시간 누락 또는 이중 진행"); // 최종 시세와 정해진 일정 확인
    }

    private static void CheckMidnightReturnsHome() // 자정 외출의 강제 취침 경계 확인
    {
        var campaign = new TradingCampaign(17); // 다음 거래일로 전환할 캠페인
        campaign.AdvanceMinutes(870); // 23:30까지 진행
        Require(campaign.PreviewOuting(OutingPlace.ConvenienceStore).Error == OutingError.ArrivalAfterMidnight && !campaign.TryStartOuting(OutingPlace.ConvenienceStore), "자정과 동시에 편의점 도착 허용"); // 강제 취침 전에 도착할 수 없는 일정 거절 확인
        var beforeMidnight = new TradingCampaign(17); // 귀가 도중 자정을 넘는 캠페인
        beforeMidnight.AdvanceMinutes(860); // 23:20까지 진행
        var plan = beforeMidnight.PreviewOuting(OutingPlace.ConvenienceStore); // 23:50 도착과 자정 이후 귀가 예상
        Require(plan.CanStart && plan.TriggersLateWake && beforeMidnight.TryStartOuting(OutingPlace.ConvenienceStore), "강제 취침 예상 안내 또는 자정 전 도착 실패"); // 야간 편의점 출발과 늦잠 예고 확인
        Require(beforeMidnight.TryReturnFromOuting() && !beforeMidnight.IsAwayFromRoom && beforeMidnight.CurrentOuting == null, "자동 취침 후에도 외출 상태 유지"); // 강제 귀가와 위치 초기화 확인
        Require(beforeMidnight.TradingDay == 2 && beforeMidnight.LateWake && beforeMidnight.Engine.TickCount == 6 && beforeMidnight.TimeOfDay == TimeSpan.FromHours(10), "자정 외출 뒤의 10:00 기상 또는 여섯 틱 누락"); // 다음 거래일 시계와 시장 진행 확인
    }

    private static void CheckCampaignEndClearsOuting() // 외출 도중 최종 결산 처리 확인
    {
        var arriving = new TradingCampaign(new MarketEngine(42), dayLimit: 1); // 나가는 중 마지막 마감을 맞는 캠페인
        arriving.AdvanceMinutes(380); // 폐장 10분 전까지 진행
        Require(arriving.TryStartOuting(OutingPlace.ConvenienceStore) && arriving.IsComplete && !arriving.IsAwayFromRoom && arriving.CurrentOuting == null, "마지막 거래일의 이동 중 종료 이후 외출 상태 유지"); // 도착 전 만기 결산과 귀가 상태 확인
        var returning = new TradingCampaign(new MarketEngine(42), dayLimit: 1); // 귀가 중 마지막 마감을 맞는 캠페인
        returning.AdvanceMinutes(340); // 폐장 50분 전까지 진행
        Require(returning.TryStartOuting(OutingPlace.ConvenienceStore) && returning.TryReturnFromOuting() && returning.IsComplete && !returning.IsAwayFromRoom, "마지막 거래일의 귀가 중 종료 이후 외출 상태 유지"); // 돌아오는 중 만기 결산과 외출 종료 확인
        Require(!returning.TryStartOuting(OutingPlace.ConvenienceStore), "캠페인 종료 뒤 출발 가능"); // 종료 상태의 새 외출 차단 확인
    }

    private static void Require(bool condition, string message) // 검증 조건 처리
    {
        if (!condition) // 예상 상태와 실제 상태의 차이 확인
        {
            throw new InvalidOperationException(message); // 실패 원인 보고
        }
    }
}
