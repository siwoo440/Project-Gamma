using UnityEngine; // 두 번째 차트 그래픽의 위치
using UnityEngine.UI; // 듀얼 모니터와 확인권 조작

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자 화면의 장비와 소모품 표시
    {
        private RectTransform comparisonPanel; // 설치된 듀얼 모니터의 두 차트 영역
        private Button comparisonToggle; // 현재 차트와 비교 차트 사이의 전환 버튼
        private CandlestickGraphic comparisonFirst; // 기존 선택 종목의 비교용 첫 차트
        private CandlestickGraphic comparisonSecond; // 별도 종목의 비교용 두 번째 차트
        private Text comparisonFirstTitle; // 비교 화면의 왼쪽 가격과 종목명
        private Text comparisonSecondTitle; // 비교 화면의 오른쪽 가격과 종목명
        private Text activeResearchForecast; // 현재 종목의 유효 리포트 표시
        private Text chartMovingAverageLegend; // 추가된 이동평균의 라벨
        private Button verifySelectedNews; // 선택한 기사에 확인권을 쓰는 버튼
        private Text checkedNewsStatus; // 해당 확인권으로 얻은 실제 진위
        private int comparisonStock = 1; // 사용자가 마지막으로 선택한 비교 종목
        private bool showingComparison; // 원래 한 종목과 두 종목 배치의 선택

        private void BuildChartItemEffects(RectTransform panel) // 차트에 설치된 장비와 리포트 효과 표시
        {
            comparisonToggle = OrderButton(panel, "Toggle dual monitor", "듀얼 차트", 371, 75, 164, 33, ActiveRow, ToggleComparison); // 현재가 영역을 가리지 않는 비교 차트 전환
            activeResearchForecast = Label(panel, "Active research forecast", "", 495, 522, 208, 25, 14, Accent, TextAnchor.MiddleRight); // 캔들 값과 분리한 선택 종목 전망
            chartMovingAverageLegend = Label(panel, "Moving average legend", "5봉 이동평균", 326, 522, 170, 25, 15, RoomAmber); // 고성능 PC의 이동평균 색상 설명
            comparisonPanel = Block(panel, "Dual monitor charts", 12, 193, 706, 356, Panel).rectTransform; // 두 차트가 원래 차트와 겹치지 않는 동일 영역
            comparisonFirstTitle = Label(comparisonPanel, "Dual first instrument", "", 16, 10, 326, 36, 16, Foreground, bold: true); // 왼쪽 종목의 이름과 현재가
            comparisonSecondTitle = Label(comparisonPanel, "Dual second instrument", "", 369, 10, 322, 36, 16, Foreground, bold: true); // 오른쪽 비교 종목의 이름과 현재가
            comparisonFirst = Place<CandlestickGraphic>(comparisonPanel, "Dual first candle chart", 16, 56, 320, 239); // 기존 종목의 당일 차트
            comparisonSecond = Place<CandlestickGraphic>(comparisonPanel, "Dual second candle chart", 369, 56, 321, 239); // 보조 종목의 당일 차트
            comparisonFirst.raycastTarget = false; // 왼쪽 차트의 버튼 클릭 가로채기 방지
            comparisonSecond.raycastTarget = false; // 오른쪽 차트의 버튼 클릭 가로채기 방지
            Block(comparisonPanel, "Dual chart divider", 350, 11, 1, 292, Border); // 각 가격축이 다른 두 종목의 시각 구분
            OrderButton(comparisonPanel, "Cycle comparison stock", "비교 종목 변경", 514, 310, 176, 38, ActiveRow, CycleComparisonStock); // 보조 종목만 해금 목록에서 변경
            comparisonPanel.gameObject.SetActive(false); // 기본 투자 화면은 원래의 한 종목 차트
        }

        private void ToggleComparison() // 설치 장비의 듀얼 차트 상태 전환
        {
            showingComparison = !showingComparison && campaign.HasEquipment(GameItem.DualMonitor); // 장비가 있어야 비교 배치 선택
            RefreshChartItemEffects(); // 가격과 버튼을 다음 틱 전에 갱신
        }

        private void CycleComparisonStock() // 해금된 별도 비교 종목을 다음으로 변경
        {
            for (var attempt = 0; attempt < engine.Quotes.Count; attempt++) // 한 바퀴 안의 비교 대상 탐색
            {
                comparisonStock = (comparisonStock + 1) % engine.Quotes.Count; // 다음 비교 후보 종목 번호
                if (comparisonStock != selectedIndex && account.IsStockUnlocked(comparisonStock)) // 원래 종목이 아니고 거래 가능한 종목 확인
                {
                    break; // 해당 종목으로 비교 완료
                }
            }
            RefreshChartItemEffects(); // 선택된 두 종목의 캔들로 즉시 교체
        }

        private void RefreshChartItemEffects() // 설치 상태에 따른 차트와 전망을 최신 시세로 표시
        {
            var dual = campaign.HasEquipment(GameItem.DualMonitor); // 현재 거래일 실제 설치한 모니터 확인
            var pc = campaign.HasEquipment(GameItem.HighSpecPc); // 이동평균 보조지표의 장비 확인
            var forecast = campaign.ResearchForecast(selectedIndex); // 종목별 유효한 5거래일 방향 단서
            activeResearchForecast.text = forecast is ItemResearchForecast value ? $"리포트 · {value.FirstDay}~{value.LastDay}일 {ItemDirectionText(value.Direction)}" : string.Empty; // 현재 열람 가능한 종목 전망
            comparisonToggle.gameObject.SetActive(dual); // 듀얼 장비가 설치된 경우의 차트 전환 조작
            comparisonToggle.GetComponentInChildren<Text>(true).text = showingComparison ? "기본 차트" : "듀얼 차트"; // 현재 선택할 수 있는 표시 형태
            comparisonPanel.gameObject.SetActive(dual && showingComparison); // 동시에 두 종목의 그림이 보이는 영역
            chartMovingAverageLegend.gameObject.SetActive(pc && !showingComparison); // 기본 차트에서 보조지표 범례 표시
            extendedAverageLegend.enabled = account.CanUseAdvancedChart && !showingComparison; // 기본 차트에서만 등급의 장기 보조선 범례 표시
            if (!comparisonPanel.gameObject.activeSelf) // 기본 차트에서는 비교 계산 생략
            {
                return; // 비교 버튼 이외 추가 표시 없음
            }
            if (comparisonStock == selectedIndex || !account.IsStockUnlocked(comparisonStock)) // 왼쪽과 같은 종목이거나 잠긴 비교 종목 제외
            {
                CycleComparisonStock(); // 해금된 다른 종목으로 한 번 교체
                return; // 선택 변경으로 갱신을 마쳐 중복 렌더링 방지
            }
            var first = engine.Quotes[selectedIndex]; // 왼쪽 차트의 실제 현재가
            var second = engine.Quotes[comparisonStock]; // 오른쪽 차트의 실제 현재가
            comparisonFirstTitle.text = $"{first.Ticker} · {Won(first.Price)}"; // 왼쪽 종목의 최신 시세
            comparisonSecondTitle.text = $"{second.Ticker} · {Won(second.Price)}"; // 오른쪽 종목의 최신 시세
            comparisonFirst.Show(engine.GetCandles(selectedIndex), first.Price, pc ? 5 : 0, account.CanUseAdvancedChart ? 20 : 0); // 첫 차트에 장비·등급의 독립 보조선 전달
            comparisonSecond.Show(engine.GetCandles(comparisonStock), second.Price, pc ? 5 : 0, account.CanUseAdvancedChart ? 20 : 0); // 다른 종목의 독립적인 이력과 보조선
        }

        private void BuildNewsItemEffects(RectTransform panel) // 기사 본문의 정보 확인 서비스 조작 생성
        {
            verifySelectedNews = OrderButton(panel, "Use news fact-check", "진위 확인", 838, 511, 209, 44, ActiveRow, () => campaign.TryVerifyNews(selectedNews)); // 현재 선택된 공개 기사에 확인권 사용
            checkedNewsStatus = Label(panel, "News verified status", "", 397, 562, 650, 42, 17, RoomAmber); // 기존 기사 출처와 분리한 개별 검증 결과
        }

        private void RefreshNewsItemEffects(MarketNews item) // 구입한 서비스와 이미 확인한 기사 반영
        {
            var valid = item.Id != null && campaign.InternetBankingUnlocked; // D등급과 실제 발행 기사의 조작 여부 확인
            var checkedItem = valid && campaign.IsNewsChecked(item); // 이 기사에서 확인권을 사용한 상태
            verifySelectedNews.gameObject.SetActive(valid && !checkedItem && !campaign.IsComplete); // 이미 확인한 기사나 잠긴 서비스 숨김
            verifySelectedNews.interactable = campaign.ItemCount(GameItem.FactCheck) > 0; // 확인권 수량이 있을 때만 실행
            verifySelectedNews.GetComponentInChildren<Text>(true).text = $"진위 확인 · {campaign.ItemCount(GameItem.FactCheck)}회"; // 사용 가능한 확인권 표시
            checkedNewsStatus.text = checkedItem ? item.IsTrue ? "정보 확인 결과 · 사실" : "정보 확인 결과 · 허위" : string.Empty; // 해당 기사에서만 공개하는 실제 결과
        }
    }
}
