using System.Collections.Generic; // 선택한 종목과 배분 비중 목록
using System.Globalization; // 원화 및 비중의 정수 입력
using UnityEngine; // 등급 기능 창과 차트 범례 배치
using UnityEngine.EventSystems; // 대화창 입력의 포커스 이동
using UnityEngine.UI; // 매수 금액·비중과 상관행렬 표시

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // C·B등급의 투자 도구
    {
        private RectTransform rankToolsPanel; // 등급 도구의 공통 화면 차단 영역
        private RectTransform diversifiedPanel; // 비중별 주문 구성 영역
        private RectTransform correlationPanel; // 당일 산업 상관계수 행렬 영역
        private Button diversifiedToggle; // C등급 분산 매수 열기
        private Button correlationToggle; // B등급 산업 상관 보기
        private Button rankToolsClose; // 등급 도구를 닫고 투자 화면 복귀
        private Button diversifiedSubmit; // 미리 본 비중별 주문 확정
        private InputField diversifiedBudget; // 분산 매수의 전체 예산
        private InputField[] diversifiedWeights; // 종목별 원화 배분 비중의 입력란
        private Text[] diversifiedLegs; // 예상 주문 수량과 수수료 포함 대금
        private Text diversifiedSummary; // 총비용·가용 잔액 및 입력 문제
        private Text[,] correlationValues; // 같은 틱 수익률의 계산 결과
        private Text extendedAverageLegend; // B등급의 이동평균선 색 설명
        private bool rankToolsOpen; // 열린 대화창 뒤의 단축키 차단

        private void BuildRankTools(RectTransform frame) // 투자 헤더의 C·B 진입점과 공통 대화창 생성
        {
            diversifiedToggle = OrderButton(frame, "Open diversified purchase", "분산 매수", 474, 112, 110, 25, ActiveRow, () => OpenRankTools(analytics: false)); // C등급의 비중별 시장가 매수 열기
            correlationToggle = OrderButton(frame, "Open industry correlation", "산업 상관", 590, 112, 110, 25, ActiveRow, () => OpenRankTools(analytics: true)); // B등급의 산업별 수익률 비교 열기
            extendedAverageLegend = Label(stockChartPanel, "Extended moving average", "20봉 이동평균", 177, 522, 145, 25, 15, new Color32(104, 168, 255, 255)); // 장비 차트와 리포트를 가리지 않는 범례
            var shield = Block(frame, "Rank tools shield", 0, 0, frame.sizeDelta.x, frame.sizeDelta.y, new Color32(4, 9, 17, 182)); // 등급 기능 뒤의 거래 패널 차단
            shield.raycastTarget = true; // 뒤의 종목과 주문 클릭을 막는 배경
            rankToolsPanel = shield.rectTransform; // 화면 전체에 겹치는 대화창 저장
            rankToolsPanel.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true; // 등급 기능의 입력만 별도로 허용
            var panel = Block(rankToolsPanel, "Rank tools panel", 314, 155, 812, 500, Panel).rectTransform; // 두 도구의 공통 창 사각형
            diversifiedPanel = Block(panel, "Diversified purchase", 0, 0, 812, 500, Panel).rectTransform; // C등급의 비중·체결 목록
            correlationPanel = Block(panel, "Industry return correlations", 0, 0, 812, 500, Panel).rectTransform; // B등급의 비교 행렬
            BuildDiversifiedEntry(); // 비중과 수량의 입력 및 계산 영역
            BuildCorrelationView(); // 현재 사례에 맞는 표시 셀 생성
            rankToolsClose = OrderButton(panel, "Close rank tools", "닫기", 682, 20, 106, 37, Row, CloseRankTools); // 어느 도구에서도 같은 위치로 복귀
            rankToolsPanel.gameObject.SetActive(false); // 일반 투자 화면에서 대화창 숨김
        }

        private void BuildDiversifiedEntry() // 전체 매수 비용과 종목별 비중 입력 구성
        {
            var panel = diversifiedPanel; // 분산 매수에 전용으로 보일 화면
            Label(panel, "Diversified purchase title", "분산 매수", 24, 13, 470, 51, 29, Foreground, bold: true); // 묶음 매수 제목
            Label(panel, "Diversified purchase explanation", "두 종목 이상을 선택해 비중 합계를 100%로 맞추세요.", 24, 61, 751, 31, 17, Muted); // 유효한 비중 입력 안내
            Label(panel, "Diversified budget caption", "총 예산 (원)", 24, 103, 130, 34, 17, Foreground); // 입력한 매수 한도의 단위와 역할 표시
            diversifiedBudget = RankToolInput(panel, "Diversified budget", 153, 102, 258, 34, 19); // 보유 현금 범위의 원 단위 예산
            Label(panel, "Allocation columns", "비중 (%)       예상 수량 · 수수료 포함 금액", 266, 142, 492, 26, 15, Muted); // 비중과 미리보기의 표 머리글
            var count = engine.Quotes.Count; // 동일한 고정 시세 순서의 종목 수
            diversifiedWeights = new InputField[count]; // 종목 하나마다 비중 입력 제공
            diversifiedLegs = new Text[count]; // 해당 종목에서 살 수 있는 수량 계산 표시
            for (var index = 0; index < count; index++) // 해금 여부를 확인할 전체 종목 순회
            {
                var y = 174 + index * 34; // 종목별 일정한 입력 줄 간격
                Label(panel, $"Allocation asset {index}", $"{engine.Quotes[index].Name} · {engine.Quotes[index].Ticker}", 28, y, 232, 29, 16, Foreground); // 배분 대상의 이름과 티커
                diversifiedWeights[index] = RankToolInput(panel, $"Allocation weight {index}", 273, y, 78, 29, 3); // 정수 퍼센트 비중
                diversifiedLegs[index] = Label(panel, $"Allocation preview {index}", "", 376, y, 399, 29, 16, Muted); // 수량과 비용 또는 거래 잠김 표시
            }
            diversifiedSummary = Label(panel, "Diversified purchase estimate", "", 28, 391, 756, 36, 17, Accent); // 전체 매수 비용과 남는 가용 현금
            diversifiedSubmit = OrderButton(panel, "Confirm diversified purchase", "이대로 매수", 504, 444, 280, 36, BuyButton, ConfirmDiversifiedBuy); // 유효한 전체 묶음을 승인
        }

        private InputField RankToolInput(RectTransform panel, string name, float x, float y, float width, float height, int digits) // 정수 원화와 비중에 쓸 단일 입력 행
        {
            var box = Block(panel, name, x, y, width, height, Background); // 입력과 선택 상태를 그릴 배경
            box.raycastTarget = true; // 클릭 시 해당 필드 선택
            var field = box.gameObject.AddComponent<InputField>(); // 키보드 원화 입력 연결
            field.targetGraphic = box; // 선택했을 때 배경 강조
            field.textComponent = Label(box.rectTransform, name + " text", "", 7, 0, width - 14f, height, 16, Foreground); // 입력할 숫자의 글자 영역
            field.contentType = InputField.ContentType.IntegerNumber; // 주식·원화에 정수만 사용
            field.characterLimit = digits; // 항목마다 허용하는 최대 입력 자리수
            field.onValueChanged.AddListener(_ => RefreshDiversifiedPreview()); // 입력 변경 직후 실제 시장가 주문 미리보기 갱신
            return field; // 입력란 상태 제어에 사용
        }

        private void BuildCorrelationView() // 현재 해금된 산업을 비교할 수익률 행렬 배치
        {
            var panel = correlationPanel; // B등급의 독립된 분석 영역
            Label(panel, "Industry correlation title", "산업 간 수익률 상관", 24, 13, 590, 51, 29, Foreground, bold: true); // 상관계수 조회 제목
            Label(panel, "Industry correlation explanation", "산업 대표 종목의 당일 10분봉 수익률 · — 표본 부족 또는 변동 없음", 24, 67, 755, 31, 16, Muted); // 계산 기간과 빈값의 뜻
            var count = engine.Quotes.Count; // 현재 시장의 산업 대표 종목 수
            correlationValues = new Text[count, count]; // 행과 열에 모두 실제 시장 종목 번호 사용
            for (var row = 0; row < count; row++) // 각 행의 산업명 및 수익률 만들기
            {
                Label(panel, $"Correlation row {row}", StockCatalog.All[row].Industry, 24, 151 + row * 47, 145, 42, 16, Foreground); // 행에서 보여 줄 산업 이름
                Label(panel, $"Correlation column {row}", engine.Quotes[row].Ticker, 171 + row * 101, 111, 98, 32, 15, Accent, TextAnchor.MiddleCenter, true); // 열을 식별할 산업 대표 티커
                for (var column = 0; column < count; column++) // 같은 행의 산업 쌍별 결과 슬롯 생성
                {
                    var cell = Block(panel, $"Industry cell {row} {column}", 171 + column * 101, 151 + row * 47, 98, 42, Row).rectTransform; // 상관계수 하나의 격자 배경
                    correlationValues[row, column] = Label(cell, "Coefficient", "—", 0, 0, 98, 42, 17, Foreground, TextAnchor.MiddleCenter, true); // 세 자리 계수와 방향 색 표시
                }
            }
        }

        private void OpenRankTools(bool analytics) // 실제 해금된 해당 도구에만 접근 허용
        {
            if (analytics ? !account.CanUseAdvancedChart : !account.CanUseDiversifiedBuy || !engine.IsOpen) // 등급과 시장의 최신 상태 검사
            {
                return; // 잠금 또는 폐장 상태에서 열기 차단
            }
            rankToolsOpen = true; // 기존 투자 화면 키보드 입력 일시 중단
            diversifiedPanel.gameObject.SetActive(!analytics); // 매수 도구를 골랐을 때 입력란 표시
            correlationPanel.gameObject.SetActive(analytics); // 산업 분석을 골랐을 때 계수 표 표시
            if (!analytics) // 처음 매수 편집을 시작한 경우 확인
            {
                diversifiedBudget.SetTextWithoutNotify(account.Cash.ToString(CultureInfo.InvariantCulture)); // 가용 현금 범위의 기본 예산
                foreach (var field in diversifiedWeights) // 이전에 확정한 주문의 비중 초기화
                {
                    field.SetTextWithoutNotify(""); // 거래 의도에 맞게 새 비중 입력
                }
            }
            orderBackgroundInput.interactable = false; // 도구 뒤의 시장가와 종목 조작 차단
            rankToolsPanel.SetAsLastSibling(); // 다른 투자 패널 위에 내역 배치
            rankToolsPanel.gameObject.SetActive(true); // 활성화한 도구만 현재 화면에 표시
            RefreshRankTools(); // 열리는 시점의 잔고와 통계를 반영
            EventSystem.current?.SetSelectedGameObject((analytics ? rankToolsClose.gameObject : diversifiedBudget.gameObject)); // 읽기 또는 금액 입력에 맞춘 키보드 포커스
        }

        private void CloseRankTools() // 등급 기능을 닫고 원래 투자 화면으로 돌아가기
        {
            rankToolsOpen = false; // 등급 도구에서 사용하던 키보드 상태 해제
            rankToolsPanel.gameObject.SetActive(false); // 입력과 분석 표를 화면에서 숨기기
            orderBackgroundInput.interactable = true; // 시장과 계좌 화면의 조작 복원
            EventSystem.current?.SetSelectedGameObject(null); // 숨겨진 입력란의 포커스 제거
        }

        private void RefreshRankTools() // 등급과 장중 상태를 현재 도구에 반영
        {
            diversifiedToggle.gameObject.SetActive(account.CanUseDiversifiedBuy && engine.IsOpen); // C등급 장중에만 분산 매수 버튼 표시
            correlationToggle.gameObject.SetActive(account.CanUseAdvancedChart); // B등급에 도달하면 실제 상관 조회 표시
            if (!rankToolsOpen) // 도구가 닫혀 있으면 계속 배경 상태 표시
            {
                return; // 숨긴 계수와 주문의 반복 계산 생략
            }
            if (diversifiedPanel.gameObject.activeSelf) // 비중별 최신 거래 계획 표시 여부
            {
                RefreshDiversifiedPreview(); // 새 가격 또는 계좌 가용 현금으로 갱신
                return; // 상관 화면의 표시를 건너뜀
            }
            for (var row = 0; row < correlationValues.GetLength(0); row++) // 산업 쌍의 모든 현재 계수 계산
            {
                for (var column = 0; column < correlationValues.GetLength(1); column++) // 선택 산업과 다른 산업의 관측값 비교
                {
                    var correlation = account.GetIndustryCorrelation(row, column); // 해금된 산업 사이의 관측 수익률 계산
                    var label = correlationValues[row, column]; // 계산한 계수를 넣을 표 셀 조회
                    label.text = correlation.HasValue ? correlation.Value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "—"; // 양수와 음수 및 표본 부족 표시
                    label.color = correlation > 0.05d ? CandlestickGraphic.Rising : correlation < -0.05d ? CandlestickGraphic.Falling : Muted; // 방향을 색과 수치로 함께 표현
                }
            }
        }

        private void RefreshDiversifiedPreview() // 현재 시세에 맞춘 비중별 체결 수량 갱신
        {
            var targets = ReadDiversifiedTargets(out var budget); // 현재 입력란에서 정상적인 배분 구성 수집
            var preview = account.PreviewDiversifiedBuy(budget, targets); // 실제 계좌의 예산과 수수료 검증
            var valid = preview.Error == MarketOrderError.None; // 전체 거래가 모두 가능한지 확인
            for (var index = 0; index < diversifiedLegs.Length; index++) // 각 종목 상태를 현재 목록 순서로 갱신
            {
                var unlocked = account.IsStockUnlocked(index); // 기존 종목 거래 해금 적용
                diversifiedWeights[index].interactable = unlocked; // 잠긴 종목의 비중 입력 차단
                diversifiedLegs[index].text = unlocked ? "—" : "잠김"; // 새 결과가 없는 종목의 상태
            }
            foreach (var leg in preview.Legs) // 예산으로 매수할 수 있는 종목별 조회
            {
                diversifiedLegs[leg.StockIndex].text = $"{leg.Shares:N0}주 · {Won(leg.Cost)}"; // 실제 예상 수량과 차감 금액
            }
            diversifiedSubmit.interactable = valid; // 모든 비율과 잔고가 유효할 때만 매수 승인
            diversifiedSummary.text = valid ? $"전체 결제 {Won(preview.TotalCost)}   매수 후 현금 {Won(account.Cash - preview.TotalCost)}" : OrderFeedbackText(preview.Error); // 예상 비용과 실행 가능한 입력 안내
        }

        private List<DiversifiedBuyTarget> ReadDiversifiedTargets(out long budget) // 순서가 고정된 입력을 유효성 판단에 전달
        {
            long.TryParse(diversifiedBudget.text, NumberStyles.None, CultureInfo.InvariantCulture, out budget); // 공란과 범위 초과는 계좌가 거절하도록 처리
            var targets = new List<DiversifiedBuyTarget>(); // 주문자가 입력한 배분 대상
            for (var index = 0; index < diversifiedWeights.Length; index++) // 종목마다 입력한 비중을 한 번 확인
            {
                var input = diversifiedWeights[index].text; // 종목의 현재 값
                if (input.Length > 0 && input != "0") // 미선택 종목과 잘못된 값을 구분
                {
                    int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out var weight); // 잘못된 입력은 0 비중 검증 대상으로 기록
                    targets.Add(new DiversifiedBuyTarget(index, weight)); // 특정 종목의 실제 시세에 배분 연결
                }
            }
            return targets; // 시장가 미리보기와 확인에 같은 입력 전달
        }

        private void ConfirmDiversifiedBuy() // 검증된 비중별 주문을 한 번에 실행
        {
            var targets = ReadDiversifiedTargets(out var budget); // 확인 클릭 시점의 정수 입력 재검사
            var result = account.ExecuteDiversifiedBuy(budget, targets, confirmed: true); // 실제 계좌의 모든 묶음 주문을 체결
            if (result.Error != MarketOrderError.None) // 배분 또는 장중 상태가 바뀌었는지 검사
            {
                RefreshDiversifiedPreview(); // 자산 변경 없이 유효한 최신 조건 표시
                return; // 비중 입력 화면 유지
            }
            CloseRankTools(); // 묶음 주문 직후 확인 화면 복귀
            lastFill = $"분산 매수 {result.Legs.Count}종 · {Won(result.TotalCost)}"; // 실제 체결 종목 수와 전체 비용 표시
            Refresh(); // 계좌 잔고와 거래 원장 및 다음 거래를 갱신
        }
    }
}
