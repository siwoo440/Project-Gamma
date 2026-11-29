using System; // 통계 계산과 필터 선택 이벤트
using System.Collections.Generic; // 산업군 합계와 행 순서
using UnityEngine; // 투자 화면의 그래픽과 사각형 배치
using UnityEngine.EventSystems; // 열기와 닫기 조작의 포커스
using UnityEngine.UI; // 자산 정보와 거래 이력 위젯

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자 창의 자산 현황과 거래 원장
    {
        private const int HistoryPageSize = 8; // 한 화면에 표시할 체결 건수
        private static readonly int[] HistoryDays = { 0, 5, 21 }; // 전체·최근 5일·최근 21일 기간 필터
        private static readonly string[] HistoryOutcome = { "전체 손익", "이익 매도", "손실 매도" }; // 체결 내역의 손익 필터 문구
        private readonly Dictionary<string, long> industryValues = new Dictionary<string, long>(); // 자산 화면의 산업별 평가액 합계
        private readonly List<MarketTrade> filteredTrades = new List<MarketTrade>(); // 최근 거래부터 나열한 현재 검색 결과
        private RectTransform accountOverlay; // 다른 투자 입력을 가리는 자산·거래 내역 화면
        private RectTransform portfolioView; // 보유 종목과 자산 비중 영역
        private RectTransform historyView; // 실제 체결과 검색 결과 영역
        private Button portfolioButton; // 투자 창에서 보유 현황 열기
        private Button historyButton; // 투자 창에서 체결 이력 열기
        private Button accountClose; // 자산 화면에서 투자 화면으로 돌아가는 버튼
        private Text portfolioBalances; // 사용 가능 현금과 준비금 및 자산 합계
        private Text portfolioRisk; // 단일 종목 쏠림 안내
        private Text portfolioEmpty; // 보유 주식이 없는 계좌 안내
        private Text industrySummary; // 투자 산업별 총자산 비중
        private Text[] portfolioLegend; // 자산별 색상과 구성 비율
        private Text[][] positionRows; // 종목별 보유 요약 행
        private long[] allocationValues; // 그래프에 전달할 현금과 보유 주식 평가액
        private PortfolioAllocationGraphic allocationChart; // 자산 구성 도넛 메시
        private Text[][] tradeRows; // 실제 체결 내역의 표
        private Text historyDaysLabel; // 조회 기간 필터 버튼 문구
        private Text historyStockLabel; // 대상 종목 필터 버튼 문구
        private Text historyOutcomeLabel; // 손익 구분 필터 버튼 문구
        private Text historyStats; // 필터된 기록의 성과 지표
        private Text historyEmpty; // 해당 조건에 맞는 기록이 없는 상태
        private Text historyPageLabel; // 내역 페이지 번호
        private Button previousTradePage; // 이전 체결 내역 페이지
        private Button nextTradePage; // 다음 체결 내역 페이지
        private int historyDayFilter; // 기간 선택 순서
        private int historyStockFilter = -1; // 전체 또는 하나의 종목 번호
        private int historyOutcomeFilter; // 전체·이익·손실 선택 번호
        private int historyPage; // 첫 페이지부터 시작하는 표시 번호
        private int displayedTradeCount; // 마지막 갱신의 체결 수
        private int displayedTradeDay; // 마지막 갱신의 거래일
        private bool showingAccount; // 조회 화면이 열린 상태
        private bool showingHistory; // 보유 현황 대신 거래 내역 선택 상태

        private void BuildAccountViews(RectTransform frame) // 보유 현황과 거래 내역의 조작 및 본문 생성
        {
            portfolioButton = OrderButton(frame, "Open portfolio", "포트폴리오", 43, 112, 104, 25, ActiveRow, () => ShowAccountView(false)); // 보유 종목 현황 열기
            historyButton = OrderButton(frame, "Open trade history", "거래 내역", 153, 112, 104, 25, ActiveRow, () => ShowAccountView(true)); // 실제 체결 이력 열기
            var shield = Block(frame, "Portfolio and history overlay", 0, 0, frame.sizeDelta.x, frame.sizeDelta.y, new Color32(4, 9, 17, 182)); // 원래 거래와 시세 입력 차단
            shield.raycastTarget = true; // 화면 밖으로 클릭 전달 방지
            accountOverlay = shield.rectTransform; // 두 조회 화면의 공통 조작 영역 저장
            accountOverlay.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true; // 조회 화면의 자체 버튼 사용 허용
            var panel = Block(accountOverlay, "Portfolio and history panel", 90, 83, 1260, 644, Panel).rectTransform; // 두 화면을 담는 공통 배경
            OrderButton(panel, "Portfolio tab", "포트폴리오", 25, 20, 160, 40, ActiveRow, () => ShowAccountView(false)); // 화면 안에서 자산 구성 전환
            OrderButton(panel, "Trade history tab", "거래 내역", 194, 20, 160, 40, ActiveRow, () => ShowAccountView(true)); // 화면 안에서 체결 기록 전환
            accountClose = OrderButton(panel, "Close portfolio and history", "닫기", 1119, 20, 114, 40, Row, CloseAccountView); // 조회를 닫고 거래 복귀
            Block(panel, "Portfolio header divider", 25, 71, 1208, 1, Border); // 전환 버튼과 조회 결과 분리
            portfolioView = Block(panel, "Portfolio view", 0, 81, 1260, 548, Panel).rectTransform; // 보유 정보 본문
            historyView = Block(panel, "Trade history view", 0, 81, 1260, 548, Panel).rectTransform; // 체결 이력 본문
            BuildPortfolioView(); // 평가액 표와 비중 그래프 배치
            BuildHistoryView(); // 원장 필터와 페이지 배치
            accountOverlay.gameObject.SetActive(false); // 투자 창을 열었을 때 정상 거래부터 시작
        }

        private void BuildPortfolioView() // 종목별 보유 현황과 자산 비중 배치
        {
            portfolioBalances = Label(portfolioView, "Portfolio balances", "", 26, 1, 1208, 36, 20, Foreground, bold: true); // 현금과 평가액을 같은 기준으로 비교
            portfolioRisk = Label(portfolioView, "Concentration warning", "", 26, 37, 1208, 32, 17, new Color32(250, 183, 91, 255)); // 단일 종목에 80% 초과 투자한 상태 표시
            allocationChart = Place<PortfolioAllocationGraphic>(portfolioView, "Portfolio allocation", 82, 89, 226, 226); // 자산 구성을 도넛으로 표시
            allocationChart.raycastTarget = false; // 그래프가 조회 버튼 입력을 막지 않도록 설정
            allocationValues = new long[engine.Quotes.Count + 1]; // 현금과 모든 종목의 평가액 배열
            portfolioLegend = new Text[allocationValues.Length]; // 자산별 색상과 실제 비율 텍스트
            for (var index = 0; index < portfolioLegend.Length; index++) // 현금 한 항목과 종목별 범례 생성
            {
                var x = 28 + (index % 2) * 182; // 왼쪽 영역 안의 두 열
                var y = 331 + index / 2 * 32; // 그래프 아래 범례 행
                portfolioLegend[index] = Label(portfolioView, $"Allocation legend {index}", "", x, y, 174, 28, 16, PortfolioAllocationGraphic.Tone(index)); // 그래프와 동일한 자산 색상
            }
            industrySummary = Label(portfolioView, "Industry allocation", "", 24, 456, 362, 80, 16, Muted); // 전체 자산 기준 산업군별 비율
            var columns = new[] { 406, 536, 625, 746, 864, 1004, 1110, 1233 }; // 보유 종목 표의 열 경계
            var headers = new[] { "종목", "수량", "평균단가", "현재가", "평가액", "평가 손익", "최초 매수" }; // 보유 종목 표의 열 제목
            positionRows = BuildAccountTable(portfolioView, "Position", columns, headers, engine.Quotes.Count, 91); // 종목별 한 행씩 보유 내역 배치
            portfolioEmpty = Label(portfolioView, "No holdings", "보유 중인 주식이 없습니다.", 406, 147, 827, 120, 19, Muted, TextAnchor.MiddleCenter); // 최초 계좌의 빈 보유 상태
        }

        private void BuildHistoryView() // 거래 원장과 세 가지 필터 배치
        {
            historyDaysLabel = OrderButton(historyView, "Trade date filter", "", 27, 3, 164, 35, Row, CycleHistoryDays).GetComponentInChildren<Text>(); // 최근 기간 순환 필터
            historyStockLabel = OrderButton(historyView, "Trade ticker filter", "", 200, 3, 164, 35, Row, CycleHistoryStock).GetComponentInChildren<Text>(); // 종목 순환 필터
            historyOutcomeLabel = OrderButton(historyView, "Trade result filter", "", 373, 3, 164, 35, Row, CycleHistoryOutcome).GetComponentInChildren<Text>(); // 매도의 손익 방향 순환 필터
            historyStats = Label(historyView, "Trade statistics", "", 27, 44, 1206, 41, 18, Foreground); // 체결 수·승률·보유 시간·최대 손익
            var columns = new[] { 27, 174, 290, 441, 524, 682, 816, 950, 1233 }; // 실제 거래 기록의 열 너비
            var headers = new[] { "체결 일시", "종목", "구분", "수량", "단가", "수수료", "세금", "실현 손익" }; // 실제 체결에 대응하는 정보
            tradeRows = BuildAccountTable(historyView, "Trade", columns, headers, HistoryPageSize, 89); // 가독성을 위해 고정 수의 체결 행 생성
            historyEmpty = Label(historyView, "No filled trades", "선택한 조건의 체결 내역이 없습니다.", 27, 144, 1206, 120, 19, Muted, TextAnchor.MiddleCenter); // 현재 필터 결과가 비어 있을 때 안내
            previousTradePage = OrderButton(historyView, "Previous trade page", "이전", 453, 478, 106, 35, Row, () => ChangeHistoryPage(-1)); // 과거 내역 페이지에서 이전으로 이동
            historyPageLabel = Label(historyView, "Trade page", "", 564, 478, 131, 35, 17, Foreground, TextAnchor.MiddleCenter); // 페이지 번호와 전체 페이지
            nextTradePage = OrderButton(historyView, "Next trade page", "다음", 701, 478, 106, 35, Row, () => ChangeHistoryPage(1)); // 다음 내역 보기
        }

        private Text[][] BuildAccountTable(RectTransform parent, string name, int[] columns, string[] headers, int count, int top) // 자산과 이력 표의 공통 행 생성
        {
            var rows = new Text[count][]; // 외부에서 행 값을 채울 텍스트 참조
            for (var column = 0; column < headers.Length; column++) // 표 열마다 정렬된 제목 배치
            {
                Label(parent, name + " heading " + column, headers[column], columns[column], top, columns[column + 1] - columns[column], 32, 16, Muted, TextAnchor.MiddleCenter, true); // 해당 값의 열 이름
            }
            for (var row = 0; row < count; row++) // 표의 최대 표시 행 생성
            {
                var group = Block(parent, name + " row " + row, columns[0], top + 34 + row * 42, columns[columns.Length - 1] - columns[0], 40, Row).rectTransform; // 제목 아래의 한 행 배경
                rows[row] = new Text[headers.Length]; // 행마다 필요한 열 참조 공간
                for (var column = 0; column < headers.Length; column++) // 열 경계에 맞춰 셀 배치
                {
                    rows[row][column] = Label(group, name + " cell " + column, "", columns[column] - columns[0] + 2, 0, columns[column + 1] - columns[column] - 4, 40, 15, Foreground, TextAnchor.MiddleCenter); // 값과 제목의 가운데 정렬
                }
            }
            return rows; // 화면 갱신에서 사용할 표
        }

        private void ShowAccountView(bool history) // 조회 화면 열기 또는 내부 화면 전환
        {
            showingAccount = true; // 키보드와 시장 화면 입력 가로막기
            showingHistory = history; // 선택한 조회 화면 기억
            orderBackgroundInput.interactable = false; // 시세·주문 버튼의 배경 키보드 조작 차단
            accountOverlay.gameObject.SetActive(true); // 조회 패널과 차단막 표시
            accountOverlay.SetAsLastSibling(); // 일반 거래 화면보다 위에 배치
            portfolioView.gameObject.SetActive(!history); // 선택된 포트폴리오 보이기
            historyView.gameObject.SetActive(history); // 선택된 거래 내역 보이기
            if (history) // 거래 내역 화면인지 확인
            {
                RefreshTradeHistory(); // 선택된 필터로 현재 체결 내역 조회
            }
            else // 자산 현황 화면
            {
                RefreshPortfolio(); // 최신 시가 기준 보유 내역 조회
            }
            EventSystem.current?.SetSelectedGameObject(accountClose.gameObject); // 조회 화면의 유효한 키보드 포커스
        }

        private void CloseAccountView() // 뒤로 가기와 창 닫기의 공통 조회 처리
        {
            showingAccount = false; // 원래 투자 화면 조작으로 돌아가기
            accountOverlay.gameObject.SetActive(false); // 조회와 차단막을 함께 숨김
            orderBackgroundInput.interactable = !confirmingOrder && !showingReservationList; // 열린 대화창 여부에 맞게 투자 입력 복원
            EventSystem.current?.SetSelectedGameObject((showingHistory ? historyButton : portfolioButton).gameObject); // 직전에 열었던 조회 버튼으로 키보드 포커스 반환
        }

        private void RefreshAccountViews() // 열려 있는 화면의 자산 또는 체결 값만 갱신
        {
            if (!showingAccount) // 조회 화면의 가시 상태 확인
            {
                return; // 숨겨진 자산 그래프와 거래 목록 갱신 생략
            }
            if (!showingHistory) // 자산 구성을 조회하는 경우 확인
            {
                RefreshPortfolio(); // 현재가 변동을 자산 현황에 반영
            }
            else if (displayedTradeCount != account.TradeHistory.Count || displayedTradeDay != campaign.TradingDay) // 새 체결 또는 날짜 필터 기준 변경 확인
            {
                RefreshTradeHistory(); // 체결 이력과 필터 결과 갱신
            }
        }

        private void RefreshPortfolio() // 시가 기준 자산·산업·집중도 갱신
        {
            var total = account.TotalValue; // 가용·예약 현금과 보유 주식 전체 평가액
            portfolioBalances.text = $"보유 현금 {Won(account.Cash)}    예약 현금 {Won(account.ReservedCash)}    총평가액 {Won(total)}    순자산 {SignedWon(campaign.NetAssets)}"; // 정산과 동일한 기준 자산 표시
            industryValues.Clear(); // 지금 보유한 산업 분류만 표시
            allocationValues[0] = account.Cash + account.ReservedCash; // 준비금을 포함한 총현금 그래프 구성
            portfolioLegend[0].text = $"현금  {AllocationPercent(allocationValues[0], total)}"; // 가용·예약 현금 합계 비율
            var usedRows = 0; // 화면에 사용한 보유 주식 행 개수
            var concentration = ""; // 80% 초과 종목이 없을 때의 안내 상태
            for (var index = 0; index < engine.Quotes.Count; index++) // 여섯 종목의 시가 및 보유 수량 조회
            {
                var position = account.GetPosition(index); // 현재가와 해당 종목의 회계 시점 결합
                var quote = engine.Quotes[index]; // 종목 이름 대신 표에 사용할 고정 식별 코드
                allocationValues[index + 1] = position.Value; // 종목별 그래프 값 준비
                var legend = portfolioLegend[index + 1]; // 색이 연결된 범례 수정
                legend.enabled = position.Quantity > 0; // 보유하지 않은 종목명 숨김
                if (position.Quantity == 0) // 거래로 보유하고 있는지 확인
                {
                    continue; // 빈 행과 빈 산업 분류 생략
                }
                legend.text = $"{quote.Ticker}  {AllocationPercent(position.Value, total)}"; // 종목별 총평가액 대비 비율
                var industry = StockCatalog.All[index].Industry; // 종목의 산업 분류 조회
                industryValues.TryGetValue(industry, out var previous); // 같은 산업의 선행 보유 금액
                industryValues[industry] = previous + position.Value; // 산업군별 시장 평가액 합계
                if (position.Value > total * 0.8m) // 한 종목의 총자산 비율이 80% 초과인지 확인
                {
                    concentration = $"⚠ {quote.Ticker} 비중 {AllocationPercent(position.Value, total)} · 단일 종목 집중"; // 거래 제한 없이 위험 정보 표시
                }
                var row = positionRows[usedRows++]; // 빈 행 없이 보유 종목을 연속으로 표시
                row[0].transform.parent.gameObject.SetActive(true); // 보유한 종목 행 표시
                row[0].text = quote.Ticker; // 보유 종목 코드
                row[1].text = $"{position.Quantity:N0}주"; // 예약 매도분을 포함한 보유량
                row[2].text = $"₩{position.AverageCost:#,0.##}"; // 수수료가 포함된 평균단가
                row[3].text = Won(position.UnitPrice); // 조회 시점의 현재가
                row[4].text = Won(position.Value); // 보유량과 현재가의 평가액
                row[5].text = SignedWon(position.UnrealizedProfit); // 아직 체결하지 않은 평가 손익
                row[5].color = position.UnrealizedProfit < 0 ? CandlestickGraphic.Falling : Foreground; // 평가 손실의 색상 표시
                row[6].text = TradeDateText(position.FirstBought); // 현재 수량의 최초 매수 시점
            }
            for (var row = usedRows; row < positionRows.Length; row++) // 현재 사용하지 않는 표 행 순회
            {
                positionRows[row][0].transform.parent.gameObject.SetActive(false); // 이전 조회에서 남은 행 숨김
            }
            portfolioEmpty.enabled = usedRows == 0; // 보유 주식이 없는 계좌 안내
            portfolioRisk.text = concentration; // 한 종목에 집중한 상태 표시
            industrySummary.text = industryValues.Count == 0 ? "산업 비중  —" : "산업 비중"; // 보유 주식 유무에 맞는 산업 항목 제목
            var separator = "\n"; // 제목과 처음 표시할 산업 사이의 줄바꿈
            foreach (var industry in industryValues) // 산업군을 종목과 같은 순서로 표시
            {
                industrySummary.text += $"{separator}{industry.Key} {AllocationPercent(industry.Value, total)}"; // 총자산에서 산업군이 차지하는 비율
                separator = "  ·  "; // 다음 산업 항목 사이의 구분점
            }
            allocationChart.Show(allocationValues, total); // 현금과 각 종목의 도넛 그래프 갱신
        }

        private void CycleHistoryDays() // 전체 또는 지정 기간으로 거래 이력 조회
        {
            historyDayFilter = (historyDayFilter + 1) % HistoryDays.Length; // 필터를 다음 기간으로 이동
            ResetHistoryPage(); // 새 기간에 해당하는 첫 페이지 조회
        }

        private void CycleHistoryStock() // 전체 또는 종목별 체결 이력 조회
        {
            do // 해금한 종목만 필터 버튼에서 선택
            {
                historyStockFilter = historyStockFilter + 1 == engine.Quotes.Count ? -1 : historyStockFilter + 1; // 마지막 종목 뒤에는 전체로 전환
            }
            while (historyStockFilter >= 0 && !account.IsStockUnlocked(historyStockFilter)); // 잠긴 종목을 건너뛰기
            ResetHistoryPage(); // 새 종목의 첫 페이지 조회
        }

        private void CycleHistoryOutcome() // 전체 거래 또는 이익·손실 매도로 변경
        {
            historyOutcomeFilter = (historyOutcomeFilter + 1) % HistoryOutcome.Length; // 다음 손익 구분 선택
            ResetHistoryPage(); // 새 손익 조건의 첫 페이지 조회
        }

        private void ResetHistoryPage() // 필터를 바꿀 때 첫 페이지로 복귀
        {
            historyPage = 0; // 이전 조회의 페이지 번호 초기화
            RefreshTradeHistory(); // 현재 필터에서 다시 조회
        }

        private void RefreshTradeHistory() // 최신순 필터와 통계를 같은 체결 목록에서 계산
        {
            var allTrades = account.TradeHistory; // 계좌가 실제로 체결한 전체 거래
            var days = HistoryDays[historyDayFilter]; // 선택한 기간의 거래일 수
            var earliest = days == 0 ? 1 : Math.Max(1, campaign.TradingDay - days + 1); // 필터에 포함하는 첫 거래일
            displayedTradeCount = allTrades.Count; // 조회에 사용한 원장의 체결 수
            displayedTradeDay = campaign.TradingDay; // 최근 날짜 범위의 기준 거래일
            filteredTrades.Clear(); // 변경한 필터의 결과 재구성
            var sells = 0; // 승률과 평균 보유 기간의 매도 수
            var wins = 0; // 실현 손익이 양수인 매도 수
            var maxProfit = 0L; // 가장 큰 양수 실현 수익
            var maxLoss = 0L; // 가장 낮은 음수 실현 손실
            var holdingMinutes = 0L; // 매도 기록의 전체 보유 시간
            for (var index = allTrades.Count - 1; index >= 0; index--) // 체결 순서의 역순으로 최근 거래부터 검사
            {
                var trade = allTrades[index]; // 실제 체결 한 건의 원장 기록
                if (trade.Timestamp.Day < earliest) // 필터 기간보다 오래된 기록 검사
                {
                    break; // 이전 기록 모두 제외
                }
                var selling = trade.Side == OrderSide.Sell; // 매도에만 적용하는 손익 필터 구분
                var selectedStock = historyStockFilter < 0 || trade.StockIndex == historyStockFilter; // 전체 또는 선택 종목 확인
                var selectedOutcome = historyOutcomeFilter == 0 || selling && (historyOutcomeFilter == 1 ? trade.RealizedProfit > 0 : trade.RealizedProfit < 0); // 선택한 매도 손익 방향 확인
                if (!selectedStock || !selectedOutcome) // 현재 검색 조건의 해당 여부 확인
                {
                    continue; // 조회 결과와 통계에서 제외
                }
                filteredTrades.Add(trade); // 기간·종목·손익 필터를 통과한 체결 저장
                if (selling) // 매도로 확정된 성과만 통계에 포함
                {
                    sells++; // 승률과 기간 통계의 분모 추가
                    wins += trade.RealizedProfit > 0 ? 1 : 0; // 이익 매도일 때 승리 수 추가
                    maxProfit = Math.Max(maxProfit, trade.RealizedProfit); // 최대 이익 갱신
                    maxLoss = Math.Min(maxLoss, trade.RealizedProfit); // 최대 손실 갱신
                    holdingMinutes += trade.HoldingMinutes; // 매도 시점까지의 보유 시간 합산
                }
            }
            historyDaysLabel.text = days == 0 ? "전체 기간" : $"최근 {days}거래일"; // 조회 기간 표시
            historyStockLabel.text = historyStockFilter < 0 ? "전체 종목" : engine.Quotes[historyStockFilter].Ticker; // 선택 종목 표시
            historyOutcomeLabel.text = HistoryOutcome[historyOutcomeFilter]; // 매도 손익 조건 표시
            var winRate = sells == 0 ? "—" : $"{wins / (decimal)sells:P1}"; // 매도가 없을 때 비어 있는 승률 표시
            var averageHolding = sells == 0 ? "—" : $"{holdingMinutes / (decimal)sells / 60m:N1}시간"; // 매도 한 건당 평균 보유 시간
            historyStats.text = $"체결 {filteredTrades.Count:N0}건    매도 승률 {winRate}    평균 보유 {averageHolding}    최대 이익 {Won(maxProfit)}    최대 손실 {SignedWon(maxLoss)}"; // 필터 결과 기준의 손익 통계
            ChangeHistoryPage(0); // 선택 페이지를 현재 결과 크기에 맞춰 갱신
        }

        private void ChangeHistoryPage(int offset) // 현재 필터 안에서 체결 페이지 이동
        {
            var pages = Math.Max(1, (filteredTrades.Count + HistoryPageSize - 1) / HistoryPageSize); // 한 페이지의 체결 건수 기준 전체 개수
            historyPage = Mathf.Clamp(historyPage + offset, 0, pages - 1); // 결과 범위 내에서 페이지 이동
            historyPageLabel.text = $"{historyPage + 1} / {pages}"; // 선택한 페이지와 결과의 전체 페이지
            previousTradePage.interactable = historyPage > 0; // 첫 페이지에서 이전 버튼 차단
            nextTradePage.interactable = historyPage + 1 < pages; // 마지막 페이지에서 다음 버튼 차단
            historyEmpty.enabled = filteredTrades.Count == 0; // 결과가 없을 때 표의 빈 상태 안내
            for (var index = 0; index < tradeRows.Length; index++) // 한 페이지의 고정 표시 행 순회
            {
                var entry = historyPage * HistoryPageSize + index; // 전체 결과에서 현재 행의 기록 번호
                var row = tradeRows[index]; // 해당 거래의 표시 셀
                row[0].transform.parent.gameObject.SetActive(entry < filteredTrades.Count); // 해당 체결이 있는 행만 표시
                if (entry >= filteredTrades.Count) // 마지막 페이지에 남은 빈 행 확인
                {
                    continue; // 사용하지 않는 체결 행 생략
                }
                var trade = filteredTrades[entry]; // 선택한 결과의 실제 체결
                var side = trade.Side == OrderSide.Buy ? "매수" : "매도"; // 체결 방향 표시
                row[0].text = TradeDateText(trade.Timestamp); // 거래일과 시각 표시
                row[1].text = engine.Quotes[trade.StockIndex].Ticker; // 선택한 체결 종목
                row[2].text = trade.Kind switch // 실제 체결 경로와 매매 방향 표시
                {
                    MarketTradeKind.OpeningReservation => "시가 " + side, // 다음 날 시가에 체결한 예약
                    MarketTradeKind.Limit => "지정가 " + side, // 장중 가격 조건을 충족한 주문
                    MarketTradeKind.ForcedSale => "강제 매도", // 이자 부족 시 강제로 체결한 매도
                    _ => side // 일반 시장가 주문 방향
                };
                row[3].text = $"{trade.Quantity:N0}주"; // 체결 주식 수
                row[4].text = Won(trade.UnitPrice); // 실제 거래 단가
                row[5].text = Won(trade.Fee); // 실제 수수료
                row[6].text = Won(trade.Tax); // 실제 세금
                row[7].text = trade.Side == OrderSide.Sell ? SignedWon(trade.RealizedProfit) : "—"; // 실현 손익 또는 매수의 미해당 표시
                row[7].color = trade.RealizedProfit < 0 ? CandlestickGraphic.Falling : Foreground; // 손실 체결의 색상 강조
            }
        }

        private static string TradeDateText(TradeTimestamp time) => $"{time.Day}일 {TimeText(time.TimeOfDay)}"; // 포트폴리오와 내역의 동일한 게임 시각 표기
        private static string AllocationPercent(long value, long total) => total > 0 ? $"{value / (decimal)total:P1}" : "0.0%"; // 총평가액이 0일 때도 유효한 비율 표기
    }
}
