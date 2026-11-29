using System.Linq; // 공개된 뉴스 일정의 조회와 순서 정렬
using System.Text; // 달력 본문에 일정 추가

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 방 달력의 알려진 뉴스 일정
    {
        partial void AppendKnownRoomEvents(StringBuilder body) // 시장에 발표된 후속 예정 일정만 방 달력에 표시
        {
            var history = engine.NewsHistory; // 실제로 공개된 뉴스 이력
            var upcoming = history.Where(item => item.FollowUpDay >= campaign.TradingDay && item.FollowUpDay <= campaign.LastTradingDay // 유효한 남은 캠페인 일정
                && !string.IsNullOrWhiteSpace(item.FollowUpTitle) // 시장이 이미 공지한 발표 제목 확인
                && !history.Any(result => result.TradingDay == item.FollowUpDay && result.Predecessor.Matches(item))) // 발표된 결과의 예정 상태 제외
                .Select(item => (Day: item.FollowUpDay, Title: item.FollowUpTitle)).Distinct().OrderBy(item => item.Day).ToArray(); // 중복을 줄인 가까운 날짜 순서
            if (upcoming.Length == 0) // 공지된 일정의 존재 여부
            {
                return; // 비어 있는 일정 영역 생략
            }
            body.AppendLine().AppendLine().Append("공개된 발표 일정"); // 실제 공개된 일정의 표기 구분
            foreach (var item in upcoming.Take(2)) // 가까운 일정 두 건을 우선 표시
            {
                body.AppendLine().Append($"{item.Day}거래일 · {item.Title}"); // 결과 없이 알려진 예정 시점과 제목 표시
            }
            if (upcoming.Length > 2) // 고정 높이의 패널에 표시하지 못한 일정 확인
            {
                body.AppendLine().Append($"외 {upcoming.Length - 2}건"); // 추가로 공개된 일정 개수 안내
            }
        }
    }
}
