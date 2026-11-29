using UnityEngine; // 언어 전환 조작의 위치와 활성화
using UnityEngine.UI; // 설정 버튼과 기존 화면 라벨

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 저장된 한영 선택과 기사 표시 전환
    {
        private Button koreanLanguageButton; // 한국어로 표시할 전역 설정 버튼
        private Button englishLanguageButton; // 영어로 표시할 전역 설정 버튼

        private Button[] BuildLanguageChoices(RectTransform panel) // 공통 표시 설정에 언어 행 배치
        {
            Label(panel, "Language setting title", "언어", 28, 562, 215, 47, 20, Foreground, bold: true); // 배경음 아래 언어 설정 제목
            koreanLanguageButton = OrderButton(panel, "Display language Korean", "한국어", 252, 562, 134, 47, Row, () => SelectLanguage(GameLanguage.Korean)); // 선택할 언어의 원래 이름
            englishLanguageButton = OrderButton(panel, "Display language English", "English", 395, 562, 134, 47, Row, () => SelectLanguage(GameLanguage.English)); // 설정 화면을 다시 열지 않고 영어 적용
            englishLanguageButton.interactable = MarketLocale.Available; // 언어표가 손상되거나 없을 때 영어 적용 제한
            RefreshLanguageSelection(); // 현재 저장된 언어 선택색 반영
            return new[] { koreanLanguageButton, englishLanguageButton }; // 같은 설정 메뉴의 키보드 순서에 추가
        }

        private void RefreshLanguageSelection() // 선택된 언어를 같은 종류의 버튼 강조로 표시
        {
            koreanLanguageButton.image.color = MarketLocale.IsEnglish ? Row : ActiveRow; // 기본 언어 사용 시 한국어 선택 표시
            englishLanguageButton.image.color = MarketLocale.IsEnglish ? ActiveRow : Row; // 활성 영어 선택 표시
        }

        private void SelectLanguage(GameLanguage language) // 표시 중인 게임 UI와 다음 실행의 언어 즉시 변경
        {
            MarketLocale.Select(language); // 유효한 플레이어 설정을 기기에 먼저 반영
            foreach (var label in canvas.GetComponentsInChildren<LocalizedMarketText>(true)) // 열린 창과 아직 닫힌 창의 기존 문구 확인
            {
                label.RefreshLocale(); // 장중 시간이 멈춰 있어도 고정 문자열 즉시 갱신
            }
            renderedNewsDay = -1; // 같은 기사라도 새로운 언어로 하단 헤드라인 다시 구성
            if (showingNewsDetail) // 열고 읽던 목록을 그대로 번역할지 확인
            {
                DrawNewsArchive(); // 페이지와 기사 선택을 유지한 제목 목록 재표시
            }
            Refresh(); // 현재 시세·계좌·신문의 동적 문구에서 언어 다시 선택
            RefreshLanguageSelection(); // 표시 설정의 기본 값과 강조 갱신
        }

        private static void BindLocaleKey(Text label, string key, params (string Name, object Value)[] arguments) // 언어를 바꿀 때 고정 변수와 함께 다시 적용할 키 연결
        {
            if (label is LocalizedMarketText translated) // 런타임에 새로 생성한 공통 텍스트인지 확인
            {
                translated.UseKey(key, arguments); // 정확한 상품·화면 문구와 기존 숫자 연결
            }
        }

        private static string LocalizedArticleTitle(MarketNews item) => MarketLocale.Article(item.Id, item.CorrectionOfId, "title", item.Headline); // 원래 기사 제목을 수정하지 않고 표시값만 교체
        private static string LocalizedArticleBody(MarketNews item) => MarketLocale.Article(item.Id, item.CorrectionOfId, "body", item.Body); // 실제 배포 본문과 이름의 언어 선택
        private static string LocalizedDay(int day, string korean) => MarketLocale.Format("ui.common.trade_day_value", korean, ("day", day)); // 같은 날짜 값을 한국어 또는 영어로 구성
        private static string ItemLocaleKey(GameItem item, string part) => $"content.item.{item.ToString().ToLowerInvariant()}.{part}"; // 도감의 고정 상품 키와 실제 상점 문구 연결

        private static string LocalizedNewsSource(MarketNews item, bool compact = false) // 기사의 유형과 표시 공간에 맞춘 출처 이름
        {
            var key = item.IsCorrection ? "ui.news.corrected_source" : item.Source switch // 확인 기사의 문맥을 원래 효과 출처와 구분
            {
                MarketNewsSource.Disclosure => compact ? "ui.news.disclosure_short" : "ui.news.issuer_disclosure", // 공식 발표 출처
                MarketNewsSource.EconomyArticle => compact ? "ui.news.press_short" : "ui.news.source_economy", // 경제지 기사 출처
                MarketNewsSource.BreakingReport => compact ? "ui.news.breaking_short" : "ui.news.source_breaking", // 속보 출처
                MarketNewsSource.Community => "ui.news.source_community", // 온라인 커뮤니티 루머 출처
                _ => compact ? "ui.news.unknown_short" : "ui.news.source_unknown" // 알려지지 않은 출처의 기본값
            };
            return MarketLocale.Text(key, item.IsCorrection ? "확인 공시" : item.SourceName); // 기존 출처 라벨과 같은 의미 유지
        }

        private static string LocalizedNewsTarget(MarketNews item) => item.IsMarketWide ? MarketLocale.Text("ui.news.target_market", item.TargetLabel) : MarketLocale.Literal(item.TargetLabel); // 시장과 산업군 및 복수 종목 번역과 티커 보존
        private static string LocalizedPhase(TradingPhase phase) => MarketLocale.Literal(PhaseText(phase)); // 두 언어로 표시할 시장 상태 이름

        private static string LocalizedEarlyNews(MarketNews item) // 투자 등급에 따라 보이는 공개 전 기사 알림
        {
            var title = LocalizedArticleTitle(item); // 기존 허용된 선행 기사 제목의 현재 언어
            var time = TimeText(item.PublishedTime); // 같은 시각에 공개하는 원래 예정값
            return MarketLocale.Format("ui.news.early_notification", $"선행 알림 · {time} 공개 · {title}", ("time", time), ("title", title)); // 미래 정보를 추가 노출하지 않는 다국어 알림
        }

        private static string LocalizedNewsForecast(MarketNews item) // 결과를 숨긴 채 알려진 발표 시간 번역
        {
            var title = MarketLocale.Literal(item.FollowUpTitle); // 공개된 예정 제목만 실제 언어로 선택
            return MarketLocale.Format("ui.news.scheduled_item", $"발표 일정   {item.FollowUpDay}거래일\n{title}", ("day", item.FollowUpDay), ("title", title)); // 동작에서 기존 공개 허용 범위 준수
        }

        private static string LocalizedNewsTiming(string key, string korean, System.TimeSpan time) => MarketLocale.Format(key, korean, ("time", TimeText(time))); // 동일한 가격 영향 예약 시각을 화면에 적용

        private static string LocalizedPaperPreview(MarketNews? item) // 이미 구입한 경제지의 공개 제목 표시
        {
            var title = item.HasValue ? LocalizedArticleTitle(item.Value) : string.Empty; // 사용한 물품이 허용한 실제 기사 제목만 번역
            return MarketLocale.Format("ui.items.paper_preview", $"다음 거래일 예정 기사 · {title}", ("title", title)); // 영어로 전환해도 정보의 공개 시점과 내용 유지
        }
    }
}
