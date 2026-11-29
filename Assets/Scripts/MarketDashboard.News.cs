using UnityEngine; // 뉴스 행 좌표와 출처 색상
using UnityEngine.UI; // 기사 버튼과 제목 표시

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장 화면의 장중 뉴스 영역
    {
        private const int HeadlineCount = 2; // 동시에 표시할 최근 뉴스 개수
        private readonly Button[] newsRows = new Button[HeadlineCount]; // 최근 뉴스에 연결된 버튼
        private readonly Text[] newsSources = new Text[HeadlineCount]; // 신뢰도 표시 조건의 갱신 대상
        private readonly Text[] newsTiming = new Text[HeadlineCount]; // 기사마다 현재 시세 반영 상태 표시
        private RectTransform newsBar; // 하단 뉴스 배치 영역
        private Text emptyNews; // 개장 직후의 뉴스 대기 상태
        private int renderedNewsCount; // 현재 표시까지 발행한 전체 뉴스 수
        private int renderedNewsDay; // 전 거래일과 기사 수가 같을 때도 교체하는 기준 날짜

        private void BuildNewsBar(RectTransform frame) // 하단 뉴스 바의 화면 구성
        {
            newsBar = Block(frame, "Market news bar", 42, 750, 1356, 48, Panel).rectTransform; // 투자 화면의 가로 뉴스 바
            Label(newsBar, "News heading", "장중 뉴스", 16, 0, 97, 48, 17, Foreground, bold: true); // 뉴스 영역 제목
            emptyNews = Label(newsBar, "Empty news", "발행된 뉴스가 없습니다.", 130, 0, 600, 48, 16, Muted); // 첫 뉴스 발행 전 안내
            renderedNewsCount = 0; // 새 뉴스 영역의 최초 표시 상태
        }

        private void RebuildNewsRows() // 새 뉴스가 발행되었을 때 헤드라인 교체
        {
            var items = engine.PublishedNews; // 실제 발행된 전체 뉴스
            for (var slot = 0; slot < newsRows.Length; slot++) // 최근 뉴스의 표시 자리 순회
            {
                var previous = newsRows[slot]; // 이 자리에 표시된 이전 기사 버튼
                if (previous != null) // 교체할 기존 기사 확인
                {
                    previous.gameObject.SetActive(false); // 누르고 있던 이전 헤드라인의 클릭 취소
                    Destroy(previous.gameObject); // 이전 기사의 클릭 대상과 표시 제거
                    newsRows[slot] = null; // 제거한 기사의 버튼 참조 해제
                }
                var index = items.Count - 1 - slot; // 최근 기사부터 표시할 목록 순서
                if (index < 0) // 해당 자리에 표시할 기사가 있는지 확인
                {
                    continue; // 아직 뉴스가 없는 자리 생략
                }

                var item = items[index]; // 새 기사 버튼에 연결할 고정 뉴스
                var row = Block(newsBar, $"News row {slot}", 121 + slot * 620, 6, 609, 36, Row); // 제목과 시각을 포함하는 뉴스 버튼 영역
                row.raycastTarget = true; // 뉴스 행 클릭 허용
                var button = row.gameObject.AddComponent<Button>(); // 종목 선택용 뉴스 버튼
                button.targetGraphic = row; // 뉴스 행 배경에 클릭 상태 표시
                if (!string.IsNullOrEmpty(item.Ticker)) // 바로 선택할 단일 종목 기사가 있는 경우 확인
                {
                    button.onClick.AddListener(() => SelectNewsStock(item.Ticker)); // 눌렀던 뉴스가 가리키는 종목으로 이동
                }
                else // 시장 전체 또는 여러 종목을 대상으로 한 기사
                {
                    button.enabled = false; // 임의 종목으로 이동하지 않고 헤드라인 표시
                    row.raycastTarget = false; // 조회 버튼이 없는 일반 행 처리
                }
                Label(row.rectTransform, "News time", TimeText(item.PublishedTime), 11, 0, 48, 36, 14, Muted); // 뉴스 공개 시각
                newsSources[slot] = Label(row.rectTransform, "News source", "", 66, 0, 136, 36, 14, NewsSourceColor(item.Source), bold: true); // 출처 제목과 해금된 신뢰도
                Label(row.rectTransform, "News market target", item.TargetLabel, 209, 0, 104, 36, 14, Accent, bold: true); // 실제 대상인 종목 또는 산업군과 시장 표시
                Label(row.rectTransform, "News headline", item.Headline, 317, 0, 282, 20, 15, Foreground); // 공개된 헤드라인
                newsTiming[slot] = Label(row.rectTransform, "News timing", "", 317, 19, 282, 16, 12, Muted); // 공개 뉴스의 가격 반영 예정과 진행 상태
                newsRows[slot] = button; // 다음 뉴스 발행 시 교체할 버튼 보관
            }
            renderedNewsCount = items.Count; // 현재 헤드라인까지 처리한 전체 뉴스 수 저장
            renderedNewsDay = engine.TradingDay; // 헤드라인을 작성한 날짜 저장
        }

        private void RefreshNewsBar() // 현재 시장 틱까지 공개한 뉴스 표시
        {
            var items = engine.PublishedNews; // 발행된 뉴스 이력만 조회
            emptyNews.enabled = items.Count == 0; // 첫 발행 전까지 대기 안내 표시
            if (renderedNewsDay != engine.TradingDay || renderedNewsCount != items.Count) // 새로운 거래일 또는 기사 발행 확인
            {
                RebuildNewsRows(); // 새 기사마다 독립적인 클릭 대상 구성
            }
            for (var slot = 0; slot < Mathf.Min(items.Count, HeadlineCount); slot++) // 표시된 뉴스의 신뢰도 갱신
            {
                var item = items[items.Count - 1 - slot]; // 기사 버튼에 연결된 뉴스
                var source = item.IsCorrection ? "확인 공시" : item.SourceName; // 사실무근으로 확인한 공식 기사의 출처 구분
                newsSources[slot].text = marketSession.ShowNewsReliability ? $"{source} · {item.ReliabilityPercent}%" : source; // 해금 정책에 따른 신뢰도 표시
                newsTiming[slot].text = NewsTimingText(item); // 최신 시장 틱에 맞춘 공개 이후 가격 반영 상태
            }
        }

        private string NewsTimingText(MarketNews item) => item.GetImpactPhase(engine.TickCount) switch // 뉴스 공개와 시세 반영을 구분하는 상태 문구
        {
            MarketNewsImpactPhase.Waiting => $"반영 대기 · {TimeText(item.FirstImpactTime)} 시작", // 첫 가격 영향 전에 볼 수 있는 안내
            MarketNewsImpactPhase.Applying => $"반영 중 · {TimeText(item.LastImpactTime)}까지", // 잔여 충격을 적용하는 마지막 시각
            _ => $"반영 완료 · {TimeText(item.LastImpactTime)}" // 지정한 마지막 틱의 가격 반영 완료
        };

        private void SelectNewsStock(string ticker) // 클릭한 뉴스의 종목 선택
        {
            for (var index = 0; index < engine.Quotes.Count; index++) // 해금된 시세 목록에서 종목 검색
            {
                if (engine.Quotes[index].Ticker == ticker) // 뉴스의 대상 코드와 종목 코드 비교
                {
                    SelectStock(index); // 캔들과 주문 화면을 함께 해당 종목으로 전환
                    return; // 일치하는 종목 선택 완료
                }
            }
        }

        private static Color32 NewsSourceColor(MarketNewsSource source) => source switch // 숫자 없이도 구분되는 출처별 색상
        {
            MarketNewsSource.Disclosure => Foreground, // 공식 공시 흰색
            MarketNewsSource.EconomyArticle => new Color32(104, 168, 255, 255), // 경제지 기사 파란색
            MarketNewsSource.BreakingReport => new Color32(255, 217, 113, 255), // 속보 노란색
            MarketNewsSource.Community => new Color32(255, 171, 105, 255), // 커뮤니티 루머 주황색
            _ => new Color32(174, 181, 190, 255) // 확인되지 않은 출처 회색
        };
    }
}
