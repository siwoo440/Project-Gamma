using System; // 뉴스 목록 페이지 계산
using UnityEngine; // 상세 창 배치와 색상
using UnityEngine.EventSystems; // 뉴스 목록과 상세 창 포커스
using UnityEngine.UI; // 뉴스 선택과 기사 연결 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자 화면에서 지난 뉴스와 일정 조회
    {
        private const int NewsPageSize = 6; // 한 페이지에 같은 높이로 표시할 기사 수
        private readonly Button[] archivedNewsRows = new Button[NewsPageSize]; // 최근 발행순으로 채울 기사 선택 버튼
        private RectTransform newsDetailOverlay; // 상세 창과 시장 입력 차단 영역
        private Button newsArchiveButton; // 투자 화면에서 뉴스 아카이브 열기
        private Button newsDetailClose; // 원래 투자 화면으로 돌아가는 닫기 버튼
        private Button relatedNewsButton; // 선행 기사나 확인 공시로 연결하는 버튼
        private Button newsChartButton; // 기사의 단일 종목 차트로 이동하는 버튼
        private Button previousNewsPage; // 더 최근 기사 페이지 표시
        private Button nextNewsPage; // 더 이전 기사 페이지 표시
        private Text newsPageLabel; // 전체 페이지 수와 현재 페이지 번호
        private Text newsDetailTitle; // 선택한 기사의 전체 제목
        private Text newsDetailMeta; // 공개 시각과 대상 및 출처
        private Text newsDetailBody; // 선택한 기사의 전체 본문
        private Text newsDetailForecast; // 아직 결과가 공개되지 않은 일정 제공
        private Text newsArchiveEmpty; // 발행된 기사가 없을 때 안내
        private MarketNews selectedNews; // 사용자가 선택한 과거 또는 현재 기사
        private MarketNews relatedNews; // 현재 선택과 연결되어 실제로 발행된 기사
        private int newsPage; // 최근 기사부터 시작하는 현재 목록 페이지
        private int newsArchiveCount; // 마지막 화면 갱신의 공개 기사 수
        private bool showingNewsDetail; // 종목과 주문 입력 대신 뉴스 화면이 열린 상태

        private void BuildNewsDetails(RectTransform frame) // 기사 목록과 본문의 읽기 전용 창 생성
        {
            var shade = Block(frame, "News detail overlay", 0, 0, frame.sizeDelta.x, frame.sizeDelta.y, new Color32(4, 9, 17, 182)); // 투자 화면과 확인 창을 가르는 배경
            shade.raycastTarget = true; // 뒤의 시장 조작으로 클릭이 전달되지 않도록 설정
            newsDetailOverlay = shade.rectTransform; // 전체 뉴스 상세 화면 영역 저장
            newsDetailOverlay.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true; // 뉴스 상세 내부의 목록 탐색 허용
            var panel = Block(newsDetailOverlay, "News detail panel", 184, 89, 1072, 632, Panel).rectTransform; // 기사 목록과 본문을 나란히 배치
            Label(panel, "News archive title", "장중 뉴스·발표 일정", 24, 17, 610, 44, 26, Foreground, bold: true); // 뉴스 이력과 다음 발표를 볼 수 있는 화면 제목
            newsDetailClose = OrderButton(panel, "Close news detail", "닫기", 929, 19, 118, 38, Row, CloseNewsDetail); // 투자 화면의 차트와 주문으로 복귀
            Block(panel, "News archive header divider", 24, 69, 1023, 1, Border); // 상단 조작과 기사 목록 구분선
            for (var index = 0; index < archivedNewsRows.Length; index++) // 공개 기사 목록의 고정 표시 행 생성
            {
                var slot = index; // 클릭 시 조회할 현재 화면의 행 번호
                archivedNewsRows[index] = OrderButton(panel, $"Archive news {index}", "", 24, 86 + index * 72, 324, 64, Row, () => SelectArchivedNews(slot)); // 해당 페이지에서 눌린 기사 선택
            }
            newsArchiveEmpty = Label(panel, "News archive empty", "발행된 뉴스가 없습니다.", 24, 86, 324, 92, 17, Muted, TextAnchor.MiddleCenter); // 미발행 상태 안내
            previousNewsPage = OrderButton(panel, "Newer news", "이전", 24, 525, 91, 35, Row, () => MoveNewsPage(-1)); // 목록의 최근 기사 방향으로 이동
            newsPageLabel = Label(panel, "News archive page", "", 115, 525, 142, 35, 16, Muted, TextAnchor.MiddleCenter); // 기사 기록의 페이지 번호
            nextNewsPage = OrderButton(panel, "Older news", "다음", 257, 525, 91, 35, Row, () => MoveNewsPage(1)); // 예전 기사 페이지 보기
            Block(panel, "News detail column divider", 371, 83, 1, 508, Border); // 기사 선택 목록과 본문 사이의 구분선
            newsDetailTitle = Label(panel, "News detail title", "", 396, 80, 651, 70, 24, Foreground, bold: true); // 제목의 전체 내용 표시
            newsDetailMeta = Label(panel, "News detail metadata", "", 396, 149, 651, 68, 16, Accent); // 공개·반영 시각과 출처 및 대상 표시
            newsDetailBody = BuildScrollableArticle(panel); // 본문을 읽는 기본 영역
            newsDetailForecast = Label(panel, "News detail follow-up forecast", "", 396, 414, 651, 79, 18, Muted, TextAnchor.UpperLeft); // 현재 기사로 공개된 발표 일정 표시
            relatedNewsButton = OrderButton(panel, "Related news detail", "", 396, 511, 251, 44, ActiveRow, () => DisplayNews(relatedNews)); // 선행 또는 후속 기사 상세로 이동
            newsChartButton = OrderButton(panel, "News detail chart", "종목 보기", 657, 511, 166, 44, Row, JumpToNewsChart); // 거래 가능한 대상의 차트 열기
            BuildNewsItemEffects(panel); // 선택 기사에 사용하는 진위 확인권 조작
            newsDetailOverlay.gameObject.SetActive(false); // 기본 화면에서 상세 보기 숨김
        }

        private void OpenNewsArchive() // 당시까지 공개한 최신 기사로 뉴스 목록 열기
        {
            var entries = engine.NewsHistory; // 이미 시장에 나온 기사만 조회
            OpenNewsDetail(entries.Count == 0 ? default : entries[entries.Count - 1]); // 가장 최근 기사 또는 빈 목록 표시
        }

        private void OpenNewsDetail(MarketNews item) // 헤드라인 또는 아카이브에서 뉴스 상세 열기
        {
            showingNewsDetail = true; // 현재 입력 상태를 상세 화면과 공유
            newsPage = 0; // 새로 열면 최신 기사부터 조회
            orderBackgroundInput.interactable = false; // 상세 화면 뒤의 주문과 다른 창 조작 금지
            newsDetailOverlay.SetAsLastSibling(); // 원래 투자 화면 위에 뉴스 상세 표시
            newsDetailOverlay.gameObject.SetActive(true); // 본문과 공개 목록을 같이 표시
            DrawNewsArchive(); // 발행 시각순으로 현재 목록 채우기
            DisplayNews(item); // 선택한 헤드라인의 전체 내용 표시
            articleScroll.verticalNormalizedPosition = 1f; // 새 기사 진입에서 맨 위부터 읽기
            EventSystem.current?.SetSelectedGameObject(newsDetailClose.gameObject); // 닫기 버튼을 기본 키보드 포커스로 설정
        }

        private void CloseNewsDetail() // 상세 화면만 닫고 시장 조작으로 복귀
        {
            showingNewsDetail = false; // 종목 키와 일반 투자 조작 복귀
            newsDetailOverlay.gameObject.SetActive(false); // 기사 창과 뒤의 차단막 숨김
            orderBackgroundInput.interactable = !showingDebtRepayment && !showingAccount && !showingReservationList && !confirmingOrder; // 다른 화면의 입력 상태를 유지
            EventSystem.current?.SetSelectedGameObject(newsArchiveButton.gameObject); // 아카이브 조작으로 키보드 포커스 이동
        }

        private void MoveNewsPage(int offset) // 최신 또는 오래된 기사 페이지로 이동
        {
            newsPage += offset; // 선택한 방향으로 페이지 적용
            DrawNewsArchive(); // 현재 발행 수 안에서 목록 갱신
        }

        private void DrawNewsArchive() // 실제 발행 기사를 최신순으로 한 페이지씩 표시
        {
            var entries = engine.NewsHistory; // 날짜와 시각이 확인된 전체 기사
            newsArchiveCount = entries.Count; // 새 기사 발행을 감지할 현재 공개 건수
            var pages = Math.Max(1, (entries.Count + NewsPageSize - 1) / NewsPageSize); // 빈 목록도 포함한 페이지 수 계산
            newsPage = Mathf.Clamp(newsPage, 0, pages - 1); // 선택 페이지를 전체 목록 범위로 제한
            newsPageLabel.text = $"{newsPage + 1} / {pages}"; // 현재 표시 페이지와 전체 수 표시
            previousNewsPage.interactable = newsPage > 0; // 가장 최근 목록에서 이전 조작 제한
            nextNewsPage.interactable = newsPage + 1 < pages; // 더 오래된 기사가 없으면 다음 조작 제한
            newsArchiveEmpty.enabled = entries.Count == 0; // 공개된 뉴스가 없을 때만 빈 상태 표시
            for (var index = 0; index < archivedNewsRows.Length; index++) // 현재 기사 목록의 고정 행 순회
            {
                var itemIndex = entries.Count - 1 - newsPage * NewsPageSize - index; // 기존 공개 이력을 최근 순으로 뒤집어 행과 연결
                var row = archivedNewsRows[index]; // 클릭할 해당 목록 버튼
                row.gameObject.SetActive(itemIndex >= 0); // 남는 표시 행 숨김
                if (itemIndex >= 0) // 이 행에서 표시할 기사 확인
                {
                    var item = entries[itemIndex]; // 행에 연결할 시각과 제목 조회
                    row.GetComponentInChildren<Text>().text = $"{LocalizedDay(item.TradingDay, $"{item.TradingDay}일")} {TimeText(item.PublishedTime)} · {LocalizedNewsTarget(item)}\n{LocalizedArticleTitle(item)}"; // 같은 시각과 선택 언어의 제목으로 기사 구분
                }
            }
        }

        private void SelectArchivedNews(int slot) // 목록에서 고른 기사 한 건의 상세 표시
        {
            var entries = engine.NewsHistory; // 캠페인에서 발행한 기사 목록
            var index = entries.Count - 1 - newsPage * NewsPageSize - slot; // 현재 페이지의 행을 아카이브 인덱스로 변환
            if (index >= 0) // 실제 기사가 할당된 행인지 확인
            {
                DisplayNews(entries[index]); // 기사 본문과 연결된 발표 조회
            }
        }

        private void RefreshNewsDetails() // 상세 창이 보일 때 공개 기사와 공시의 상태 갱신
        {
            if (!showingNewsDetail) // 감춰진 창 갱신 여부 확인
            {
                return; // 안 보이는 기사 목록 갱신 생략
            }
            if (newsArchiveCount != engine.NewsHistory.Count) // 시장에서 실제로 발행 건수가 바뀐 상태 확인
            {
                DrawNewsArchive(); // 새로 발행된 기사 목록에 추가
                if (selectedNews.TradingDay == 0) // 원래 빈 목록에서 첫 기사가 발행된 경우 확인
                {
                    selectedNews = engine.NewsHistory[engine.NewsHistory.Count - 1]; // 새로 공개된 첫 기사 선택
                }
            }
            DisplayNews(selectedNews); // 선택한 원본과 현재 시점의 반영·관련 기사 갱신
        }

        private void DisplayNews(MarketNews item) // 헤드라인 이력과 공개된 관련 기사로 상세 구성
        {
            var articleChanged = !selectedNews.Equals(item); // 같은 기사 갱신은 이전 읽기 위치 유지
            selectedNews = item; // 다른 기사 발행 이후에도 사용자의 선택 유지
            var valid = item.TradingDay > 0; // 아카이브에서 선택 가능한 실제 기사인지 확인
            newsDetailTitle.text = LocalizedArticleTitle(item); // 선택한 뉴스의 전체 제목 또는 원문 표시
            var credibility = valid && marketSession.ShowNewsReliability ? $" · {item.ReliabilityPercent}%" : ""; // 해금 전에는 출처만 표시
            newsDetailMeta.text = valid ? $"{LocalizedDay(item.TradingDay, $"{item.TradingDay}거래일")} {TimeText(item.PublishedTime)} · {LocalizedNewsTarget(item)} · {LocalizedNewsSource(item)}{credibility}\n{NewsTimingText(item)}" : ""; // 같은 기사 공개 시각과 번역한 출처 및 시장 상태
            newsDetailBody.text = LocalizedArticleBody(item); // 실제로 공개한 한국어 또는 영어 본문 표시
            if (articleChanged) // 다른 기사로 이동했을 때만 읽기 위치 초기화
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(newsDetailBody.rectTransform); // 새 기사의 줄 수로 먼저 본문 높이 확정
                articleScroll.verticalNormalizedPosition = 1f; // 처음 선택한 기사의 제목 아래부터 읽기
            }
            newsDetailForecast.text = item.FollowUpDay > 0 ? LocalizedNewsForecast(item) : ""; // 선행 기사가 공개한 날짜와 일반 발표 제목
            relatedNews = FindRelatedNews(item, out var caption); // 이미 공개된 선행 또는 확인 기사 검색
            relatedNewsButton.gameObject.SetActive(relatedNews.TradingDay > 0); // 연결된 뉴스가 발행된 경우에만 이동 허용
            relatedNewsButton.GetComponentInChildren<Text>(true).text = caption; // 아직 숨은 관련 기사 버튼의 문구도 안전하게 갱신
            newsChartButton.gameObject.SetActive(valid && !string.IsNullOrEmpty(item.Ticker)); // 단일 종목 뉴스에서만 차트 이동 표시
            RefreshNewsItemEffects(item); // 확인권 재고와 사용한 기사의 진위 결과 표시
            newsChartButton.interactable = FindUnlockedNewsStock(item.Ticker) >= 0; // 계좌에 아직 잠긴 종목은 차트 이동 제한
        }

        private MarketNews FindRelatedNews(MarketNews selected, out string caption) // 실제 공개 이력에서 정확한 연속 기사 또는 정정 조회
        {
            caption = ""; // 연결된 공개 뉴스가 없을 때의 문구
            if (selected.Id == null) // 선택한 원본 기사가 있는지 확인
            {
                return default; // 빈 화면에서는 관련 기사 없음
            }
            var entries = engine.NewsHistory; // 발행된 기사를 통해서만 다음 결과 탐색
            for (var index = entries.Count - 1; index >= 0; index--) // 최신 뉴스부터 관련 기사 조회
            {
                var item = entries[index]; // 원문 또는 이후 발행한 뉴스 한 건
                if (selected.Predecessor.Id != null && selected.Predecessor.Matches(item)) // 현재 기사가 다른 원문을 가리키는지 확인
                {
                    caption = selected.IsCorrection ? "보도 원문 보기" : "선행 뉴스 보기"; // 실제 관련 기사의 종류 표시
                    return item; // 관련 원문을 같은 상세 영역에 표시
                }
                if (item.Predecessor.Id != null && item.Predecessor.Matches(selected)) // 현재 기사에서 실제 후속 또는 확인 기사 연결 확인
                {
                    caption = item.IsCorrection ? "확인 뉴스 보기" : "후속 결과 보기"; // 공개가 끝난 뒤에만 정정이나 결과 제공
                    return item; // 발행한 후속 기사를 같은 상세 영역에 표시
                }
            }
            return default; // 후속이 아직 공개되지 않은 상태 유지
        }

        private int FindUnlockedNewsStock(string ticker) // 뉴스가 가리킨 단일 종목의 거래 가능 여부 확인
        {
            for (var index = 0; index < engine.Quotes.Count; index++) // 현재 시장에 있는 종목만 확인
            {
                if (engine.Quotes[index].Ticker == ticker && account.IsStockUnlocked(index)) // 기사 대상이면서 해금된 종목인지 확인
                {
                    return index; // 이동할 차트의 실제 종목 번호 반환
                }
            }
            return -1; // 전체 시장 기사나 잠긴 종목은 이동 제한
        }

        private void JumpToNewsChart() // 선택한 기사에서 단일 종목의 실제 차트로 이동
        {
            var index = FindUnlockedNewsStock(selectedNews.Ticker); // 발표 이후 최신 거래 해금 조건 재검증
            if (index >= 0) // 바로 차트를 열 수 있는 대상인지 확인
            {
                CloseNewsDetail(); // 기사 창의 입력 차단 해제 후 차트 선택
                showingSettlement = false; // 정산에서 열었을 때도 실제 종목 차트 표시
                RefreshSettlement(); // 기존과 같은 종목이어도 정산 화면을 숨김
                SelectStock(index); // 차트와 주문 종목을 함께 변경
            }
        }
    }
}
