using System; // 거래 시각 단위
using System.Globalization; // 원화 표기의 숫자 형식
using UnityEngine; // 씬 컴포넌트와 UI 좌표
using UnityEngine.EventSystems; // 종목 버튼 입력 처리
using UnityEngine.InputSystem; // 종목 전환 키 입력
using UnityEngine.InputSystem.UI; // Unity UI의 입력 장치 연결
using UnityEngine.SceneManagement; // 화면 캔버스의 씬 소속 지정
using UnityEngine.UI; // 캔버스와 메뉴 위젯

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    [RequireComponent(typeof(MarketSession))] // 같은 오브젝트의 시장 세션 연결
    public sealed partial class MarketDashboard : MonoBehaviour // 시세와 종목 선택 화면
    {
        private const float PlotLeft = 28f; // 차트 왼쪽 여백
        private const float PlotTop = 212f; // 차트 위쪽 여백
        private const float PlotWidth = 572f; // 주문 패널을 제외한 캔들 너비
        private const float PlotHeight = 266f; // 캔들 표시 높이
        private static readonly Color32 Background = new Color32(12, 20, 31, 255); // 화면 배경색
        private static readonly Color32 Panel = new Color32(17, 29, 44, 255); // 카드 배경색
        private static readonly Color32 Row = new Color32(22, 37, 54, 255); // 일반 종목 버튼색
        private static readonly Color32 ActiveRow = new Color32(29, 54, 74, 255); // 선택 종목 버튼색
        private static readonly Color32 Border = new Color32(42, 61, 83, 255); // 구분선 색상
        private static readonly Color32 Accent = new Color32(99, 203, 242, 255); // 선택 항목 강조색
        private static readonly Color32 Foreground = new Color32(239, 246, 255, 255); // 기본 글자색
        private static readonly Color32 Muted = new Color32(158, 180, 205, 255); // 보조 글자색
        private static readonly Key[] StockKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 }; // 여섯 종목의 직접 선택 키

        private MarketSession marketSession; // 시장 엔진과 뉴스 표시 조건을 가진 씬 세션
        private TradingCampaign campaign; // 거래일과 정산 정보를 가진 캠페인
        private MarketEngine engine; // 씬에서 실행되는 가격 엔진
        private Canvas canvas; // 대시보드의 화면 캔버스
        private Font font; // 한글과 숫자 공통 글꼴
        private Button[] stockRows; // 등급에 따라 입력이 열리는 종목 버튼
        private Image[] stockMarkers; // 선택 종목의 색상 막대
        private Text[] stockPrices; // 목록의 종목별 현재가
        private Text stockRank; // 현재 해금 등급과 종목 수
        private Text realizedProfit; // 종목 해금의 기준이 되는 실현 손익
        private readonly Text[] axisLabels = new Text[CandlestickGraphic.GridIntervals + 1]; // 캔들 가격축 표시
        private readonly Text[] candleValues = new Text[4]; // 시가·고가·저가·종가 표시
        private Text marketClock; // 게임 내 현재 시각과 개장 상태
        private Text selectedName; // 선택 종목명
        private Text selectedTicker; // 선택 종목 코드
        private Text selectedIndustry; // 선택 종목의 산업군
        private Text selectedPrice; // 선택 종목의 현재가
        private RectTransform stockChartPanel; // 정산 화면과 전환할 차트 영역
        private Text emptyChart; // 첫 봉을 기다리는 안내
        private CandlestickGraphic chart; // 선택 종목의 차트
        private int selectedIndex; // 현재 선택한 목록 번호

        private void BuildDashboard() // 시장 연결과 화면 구성
        {
            MarketLocale.Initialize(); // 게임 화면을 만들기 전 배포 번역표와 저장 언어 확인
            ReadDisplaySettings(); // 초기 화면에 저장된 팔레트와 배율 적용
            marketSession = GetComponent<MarketSession>(); // 현재 씬의 시장 세션
            campaign = marketSession.Campaign; // 다음 거래일에도 유지되는 캠페인 상태
            engine = marketSession.Engine; // 현재 씬의 가격 엔진 사용
            account = marketSession.Account; // 현재 씬의 주문 계좌 사용
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 20); // 운영체제 한글 글꼴과 대체 글꼴
            var gameCanvas = new GameObject("Market Dashboard", typeof(RectTransform)); // 대시보드 화면 루트
            SceneManager.MoveGameObjectToScene(gameCanvas, gameObject.scene); // 오버레이를 시장 씬의 최상위에 배치
            gameCanvas.SetActive(false); // 화면 완성 후 활성화
            canvas = gameCanvas.AddComponent<Canvas>(); // 화면용 캔버스 추가
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 시장 장면 위에 UI 표시
            var scaler = gameCanvas.AddComponent<CanvasScaler>(); // 화면 크기에 맞춘 배율 처리
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; // 해상도에 따른 일관된 배율
            scaler.referenceResolution = new Vector2(MarketPresentation.DesignWidth, MarketPresentation.DesignHeight); // 헤드리스 검사와 공통인 기준 해상도
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // 다른 화면 비율에서도 화면 전체 유지
            gameCanvas.AddComponent<GraphicRaycaster>(); // 화면 클릭을 종목 버튼에 전달

            var full = (RectTransform)canvas.transform; // 화면 전체 좌표 영역
            var backdrop = full.gameObject.AddComponent<Image>(); // 여백을 포함한 화면 배경
            backdrop.color = Background; // 딥 네이비 배경 적용
            backdrop.raycastTarget = false; // 배경 클릭 검사 제외
            var frame = new GameObject("Dashboard Layout", typeof(RectTransform)).GetComponent<RectTransform>(); // 고정 비율의 내용 영역
            frame.SetParent(full, false); // 화면 캔버스 아래 배치
            frame.sizeDelta = scaler.referenceResolution; // 기준 해상도 크기 유지

            if (EventSystem.current == null) // 씬의 입력 관리자 존재 확인
            {
                var input = new GameObject("Market Input"); // 화면 입력 관리자 오브젝트
                input.transform.SetParent(full, false); // 대시보드와 같은 활성 범위에 배치
                input.AddComponent<EventSystem>(); // 종목 버튼의 이벤트 처리
                input.AddComponent<InputSystemUIInputModule>(); // 마우스와 키보드 입력 연결
            }

            Label(frame, "Project Gamma", "PROJECT GAMMA", 42, 33, 500, 48, 36, Foreground, bold: true); // 프로젝트 로고 텍스트
            Label(frame, "Market subtitle", "모의 주식 시장", 44, 84, 500, 33, 20, Muted); // 화면의 역할 표시
            BuildCampaignHeader(frame); // 거래일·채무·순자산 상태 표시
            marketClock = Label(frame, "Market clock", "", 1170, 47, 228, 57, 26, Accent, TextAnchor.MiddleRight, true); // 거래 시각과 장 상태 배치
            Block(frame, "Header divider", 42, 139, 1356, 1, Border); // 헤더 구분선
            BuildStockList(frame); // 왼쪽 종목 목록 생성
            BuildStockChart(frame); // 선택 종목의 가운데 차트 생성
            BuildOrderPanel(frame); // 현재 종목의 오른쪽 주문 패널 생성
            BuildNewsBar(frame); // 거래 화면 아래의 장중 뉴스 바 생성
            BuildSettlementPanel(frame); // 마감 후 중앙에 표시할 정산 화면 생성
            BuildAccountViews(frame); // 포트폴리오와 체결 내역 조회 화면 생성
            BuildDebtRepayment(frame); // 원금 상환 입구와 입력 화면 생성
            BuildRankTools(frame); // C·B등급의 분산 매수와 산업 상관 보기 구성
            BuildNewsDetails(frame); // 기사 목록과 선행·후속 본문 화면 생성
            BuildPlayerRoom(full, frame); // 시작 화면의 방과 투자 화면 이동 연결
            BuildInvestmentWindow(full, frame); // 기존 시장을 브라우저형 투자 창에 배치
            BuildSaveInterface(full); // 방과 투자 화면의 공통 저장 메뉴 구성
            PrepareAudio(); // 현재 화면에 연결된 효과음 재생기와 저장 환경 준비
            PrepareMusic(); // 효과음과 독립된 음악 출력과 설정 준비
            BuildDisplaySettings(full); // 양쪽 화면의 색각과 배율 설정 추가
            BuildEndingOverlay(full); // 최종 정산의 일러스트와 에필로그 카드 구성
            BuildFirstLaunchNotice(full); // 처음 실행하는 사용자의 게임 안내 표시
        }

        private void OnEnable() // 대시보드 표시와 실시간 시세 연결
        {
            if (engine == null) // 첫 활성화 또는 스크립트 재컴파일 확인
            {
                ReleaseDashboard(); // 이전 컴파일에서 남은 화면 정리
                BuildDashboard(); // 현재 시장 상태와 버튼 이벤트 연결
            }
            canvas.gameObject.SetActive(true); // 대시보드와 입력 활성화
            marketSession.CampaignReplaced += OnCampaignReplaced; // 불러온 캠페인에 UI를 다시 연결
            if (!ReferenceEquals(campaign, marketSession.Campaign)) // 화면을 끈 사이 저장을 불러온 경우 확인
            {
                OnCampaignReplaced(marketSession.Campaign); // 최신 타임라인의 엔진과 계좌에 구독 연결
                return; // 교체 직후 갱신한 화면에 중복 구독 방지
            }
            campaign.Changed += Refresh; // 가격 반영과 정산 이후 화면 갱신
            Refresh(); // 최신 스냅숏으로 즉시 표시
        }

        private void OnDisable() // 대시보드 정지와 이벤트 회수
        {
            musicTrack = null; // 화면 복귀 시 현재 장면의 배경음을 다시 준비
            if (campaign != null) // 아직 초기화되지 않았거나 종료된 캠페인의 참조 검사
            {
                campaign.Changed -= Refresh; // 비활성 화면의 캠페인 구독 해제
            }
            if (marketSession != null) // 씬 종료에서 시장 세션의 삭제 순서 확인
            {
                marketSession.CampaignReplaced -= OnCampaignReplaced; // 화면이 꺼진 동안 상태 교체 요청 해제
                HideDisplaySettings(restoreFocus: false); // 비활성 게임에서 설정으로 멈춘 시장 해제
                HideSaveMenu(restoreFocus: false); // 살아 있는 시장에서만 저장 메뉴의 정지 해제
            }
            if (canvas != null) // 씬 정리로 캔버스가 사라진 상태 확인
            {
                canvas.gameObject.SetActive(false); // 화면과 클릭 대상 숨김
            }
        }

        private void OnDestroy() => ReleaseDashboard(); // 화면 컴포넌트 제거 시 소유 객체 정리

        private void ReleaseDashboard() // 대시보드가 만든 객체 정리
        {
            if (canvas != null) // 먼저 해제된 자식 캔버스 확인
            {
                Destroy(canvas.gameObject); // 동적으로 생성한 캔버스 해제
            }
            Destroy(font); // 동적으로 생성한 글꼴 해제
        }

        private void Update() // 방 이동과 종목의 키보드 조작
        {
            if (HandleFirstLaunchInput() || HandleEndingInput() || HandleDisplayInput() || HandleSaveInput()) // 첫 안내·엔딩과 전역 창의 모달 입력 우선 처리
            {
                return; // 숨겨진 방과 투자 화면의 키 입력 중복 방지
            }
            UpdateInvestmentTransition(); // 장중 시계와 독립적인 화면 전환 효과
            if (showingRoom) // 시작 화면과 방 복귀 상태 확인
            {
                HandleRoomInput(); // 방 소품 탐색과 모달 복귀 조작
                return; // 방에서는 종목 단축키를 처리하지 않음
            }
            if (investmentOverlay.rect.size != lastInvestmentBounds) // 투자 창이 열린 동안 화면 크기 변경 확인
            {
                LayoutInvestmentWindow(); // 변경된 게임 화면에 맞춰 창 크기 갱신
            }
            KeepInvestmentFocusVisible(); // 확대 화면에서 입력 대상이 보이도록 스크롤
            var keyboard = Keyboard.current; // 현재 입력 키보드
            if (keyboard == null) // 입력 키보드 장치 확인
            {
                return; // 마우스 기본 선택 유지
            }
            if (rankToolsOpen) // 등급 기능 창이 열린 상태 확인
            {
                if (keyboard.escapeKey.wasPressedThisFrame) // 기본 화면으로 돌아갈 키 입력 확인
                {
                    CloseRankTools(); // 배경 투자 화면으로 복귀
                }
                return; // 분산 입력 중 종목 변경 단축키 방지
            }
            if (showingReservationList) // 예약 내역이 열린 상태 확인
            {
                if (keyboard.escapeKey.wasPressedThisFrame) // 내역의 닫기 단축키
                {
                    CloseReservationList(); // 투자 창을 유지하고 내역만 닫기
                }
                return; // 목록 뒤의 종목 단축키 제한
            }
            if (showingAccount) // 포트폴리오 또는 체결 내역이 열린 상태 확인
            {
                if (keyboard.escapeKey.wasPressedThisFrame) // 조회 화면의 닫기 단축키
                {
                    CloseAccountView(); // 투자 창은 유지하고 조회 화면만 닫기
                }
                return; // 조회 화면 뒤로 종목 키 입력 전달 차단
            }
            if (showingNewsDetail) // 뉴스 상세 또는 이전 기사 목록이 열린 상태 확인
            {
                if (keyboard.escapeKey.wasPressedThisFrame) // 상세 화면을 닫는 키 입력 확인
                {
                    CloseNewsDetail(); // 뉴스 화면만 닫고 기존 투자 화면 유지
                }
                return; // 뉴스 창 아래의 종목 단축키 차단
            }
            if (confirmingOrder) // 주문 확인창이 열린 상태 확인
            {
                if (keyboard.escapeKey.wasPressedThisFrame) // 확인창의 취소 단축키
                {
                    CancelOrderConfirmation(); // 확인창만 닫기
                }
                return; // 확인 중 배경의 종목 단축키 제한
            }
            if (keyboard.escapeKey.wasPressedThisFrame && roomFrame != null && !orderQuantity.isFocused && !limitPrice.isFocused && quantityEndFrame != Time.frameCount) // 주문 편집 종료 프레임을 제외한 뒤로 이동 확인
            {
                ShowRoom(true); // 현재 시장을 유지하며 방으로 돌아가기
                return; // 같은 프레임의 종목 전환 입력 건너뛰기
            }
            if (IsEnteringOrderQuantity) // 수량 입력 선택 상태 확인
            {
                return; // 주문 수량을 종목 단축키로 처리하지 않음
            }
            for (var index = 0; index < Mathf.Min(StockKeys.Length, stockRows.Length); index++) // 현재 종목에 지정된 키 순회
            {
                if (keyboard[StockKeys[index]].wasPressedThisFrame) // 해당 종목의 눌린 키 확인
                {
                    SelectStock(index); // 마우스와 같은 경로로 종목 선택
                }
            }
        }

        private void BuildStockList(RectTransform frame) // 종목 목록과 선택 버튼 구성
        {
            var list = Block(frame, "Stock list", 42, 170, 268, 568, Panel).rectTransform; // 왼쪽 종목 패널
            Label(list, "List heading", "종목 목록", 20, 18, 144, 40, 23, Foreground, bold: true); // 종목 목록 제목
            stockRank = Label(list, "Stock unlock rank", "", 150, 19, 98, 40, 17, Accent, TextAnchor.MiddleRight, true); // 현재 종목 해금 등급
            stockRows = new Button[engine.Quotes.Count]; // 종목 수만큼 버튼 보관
            stockMarkers = new Image[engine.Quotes.Count]; // 종목 수만큼 선택 표시 보관
            stockPrices = new Text[engine.Quotes.Count]; // 종목 수만큼 가격 표시 보관
            for (var index = 0; index < engine.Quotes.Count; index++) // 등록된 시장 종목 순회
            {
                var quote = engine.Quotes[index]; // 첫 화면의 이름과 티커
                var stockIndex = index; // 콜백용 종목 번호 보관
                var button = ActionButton(list, $"Select {quote.Ticker}", 16, 68 + index * 70, 236, 62, Row, () => SelectStock(stockIndex)); // 여섯 종목의 일정한 버튼 크기
                stockRows[index] = button; // 목록의 클릭 가능 상태
                var row = (RectTransform)button.transform; // 종목 정보 배치 기준
                stockMarkers[index] = Block(row, "Selection marker", 0, 0, 3, 62, Accent); // 선택 종목의 왼쪽 강조선
                Label(row, "Ticker", $"{index + 1:D2}   {quote.Ticker}", 14, 5, 208, 22, 13, Muted, bold: true); // 목록 번호와 티커
                Label(row, "Company", quote.Name, 14, 26, 119, 29, 16, Foreground, bold: true); // 종목명
                stockPrices[index] = Label(row, "Quote", "", 132, 26, 90, 29, 16, Foreground, TextAnchor.MiddleRight, true); // 현재가 또는 필요 등급
            }
            Block(list, "Input divider", 20, 494, 228, 1, Border); // 조작 도움말 위 구분선
            realizedProfit = Label(list, "Realized profit", "", 20, 501, 228, 24, 14, Foreground); // 종목 해금 실현 손익
            Label(list, "Stock controls", "클릭 또는 숫자 키 1–6", 20, 531, 228, 22, 14, Muted); // 종목 전환 조작법
        }

        private void BuildStockChart(RectTransform frame) // 현재가와 OHLC 및 캔들 영역 구성
        {
            stockChartPanel = Block(frame, "Stock chart panel", 330, 170, 730, 568, Panel).rectTransform; // 가운데 가격 차트 패널
            var panel = stockChartPanel; // 캔들과 가격 표를 배치할 기준
            selectedName = Label(panel, "Selected company", "", 28, 20, 420, 48, 31, Foreground, bold: true); // 선택 종목명 표시
            selectedTicker = Label(panel, "Selected ticker", "", 28, 70, 80, 30, 18, Muted, bold: true); // 선택 종목 코드 표시
            selectedIndustry = Label(panel, "Selected industry", "", 116, 70, 250, 30, 16, Muted); // 선택 종목의 산업군
            selectedPrice = Label(panel, "Selected quote", "", 462, 20, 240, 48, 32, Foreground, TextAnchor.MiddleRight, true); // 선택 종목 현재가 표시
            Label(panel, "Quote caption", "현재가", 462, 70, 240, 30, 17, Muted, TextAnchor.MiddleRight); // 표시 가격의 의미
            Block(panel, "Quote divider", 28, 115, 674, 1, Border); // 시세와 OHLC 구분선

            var captions = new[] { "시가", "고가", "저가", "종가" }; // 네 개의 봉 가격 이름
            for (var index = 0; index < captions.Length; index++) // 각 가격 항목 배치
            {
                var left = 28 + 132 * index; // 항목별 일정한 가로 위치
                Label(panel, $"{captions[index]} caption", captions[index], left, 130, 110, 25, 15, Muted); // 가격의 역할 표시
                candleValues[index] = Label(panel, captions[index], "", left, 154, 112, 36, 21, Foreground, bold: true); // 가장 최근 봉의 가격 값
            }
            Block(panel, "Interval badge", 610, 145, 92, 36, ActiveRow); // 봉 단위 표시 영역
            Label(panel, "Interval", "10분봉", 610, 145, 92, 36, 16, Accent, TextAnchor.MiddleCenter, true); // 선택 종목의 봉 단위

            chart = Place<CandlestickGraphic>(panel, "Candles", PlotLeft, PlotTop, PlotWidth, PlotHeight); // 종목별 캔들 그래픽 영역
            chart.raycastTarget = false; // 그래프의 클릭 가로채기 방지
            for (var index = 0; index < axisLabels.Length; index++) // 가격축 눈금 표시 준비
            {
                var top = PlotTop + PlotHeight * (1f - index / (float)CandlestickGraphic.GridIntervals) - 13f; // 격자선과 맞춘 가격 라벨 위치
                axisLabels[index] = Label(panel, $"Price axis {index}", "", 614, top, 88, 26, 15, Muted, TextAnchor.MiddleRight); // 오른쪽 가격 눈금
            }
            foreach (var tick in CandlestickGraphic.TimeGridTicks) // 시간축의 선택된 경계 배치
            {
                var x = PlotLeft + PlotWidth * tick / MarketEngine.TicksPerSession; // 표기에 대응하는 가격 차트 위치
                var time = MarketEngine.SessionOpeningTime.Add(TimeSpan.FromMinutes(tick * MarketEngine.MinutesPerTick)); // 눈금의 게임 안 시각
                Label(panel, $"Time axis {tick}", TimeText(time), x - 27f, 486, 54, 26, 15, Muted, TextAnchor.MiddleCenter); // 시각 눈금 표시
            }
            emptyChart = Label(panel, "Empty chart", "첫 10분봉 대기 중 · 시가", PlotLeft, PlotTop, PlotWidth, 58, 18, Foreground, TextAnchor.MiddleCenter); // 기준가 선과 겹치지 않는 첫 봉 안내
            risingLegend = Label(panel, "Rising legend", "▲ 상승", 28, 522, 96, 25, 15, risingTone); // 상승봉 범례
            fallingLegend = Label(panel, "Falling legend", "▼ 하락", 124, 522, 96, 25, 15, fallingTone); // 하락봉 범례
            flatLegend = Label(panel, "Flat legend", "— 보합", 220, 522, 96, 25, 15, flatTone); // 보합봉 범례
            BuildChartItemEffects(panel); // 설치 장비의 차트와 리포트 영역 구성
        }

        private void SelectStock(int index) // 마우스와 키보드 공통 종목 전환
        {
            if (confirmingOrder || showingReservationList || selectedIndex == index || !account.IsStockUnlocked(index)) // 대화창, 중복 선택 또는 잠긴 종목 확인
            {
                return; // 같은 종목의 주문 입력 상태 보존
            }
            selectedIndex = index; // 활성 종목 번호 변경
            ResetOrderIntent(); // 새 종목 선택 전 기존 확정 상태 해제
            Refresh(); // 저장된 해당 종목 캔들과 현재가 즉시 표시
        }

        private void Refresh() // 현재 시장 상태와 선택 종목 화면 갱신
        {
            marketClock.text = $"{TimeText(campaign.TimeOfDay)}    {LocalizedPhase(campaign.Phase)}"; // 방과 같은 시각과 선택 언어의 현재 단계
            var unlockedCount = 0; // 실제로 거래할 수 있는 종목 수
            for (var index = 0; index < stockRows.Length; index++) // 목록의 모든 종목 갱신
            {
                var unlocked = account.IsStockUnlocked(index); // 현재 등급으로 열리는 종목 확인
                unlockedCount += unlocked ? 1 : 0; // 접근 가능한 종목 수 합계
                var selected = index == selectedIndex; // 선택 종목 확인
                stockRows[index].interactable = unlocked; // 잠긴 종목의 마우스와 키보드 입력 차단
                stockRows[index].image.color = selected ? ActiveRow : Row; // 선택된 종목 배경 강조
                stockMarkers[index].enabled = selected; // 선택된 종목의 강조선만 표시
                stockPrices[index].text = unlocked ? Won(engine.Quotes[index].Price) : $"{StockCatalog.All[index].UnlockRank} 해금"; // 현재가 또는 필요 등급
                stockPrices[index].color = unlocked ? Foreground : Muted; // 잠긴 종목의 안내 색상
            }
            var rankProgress = $"{account.Rank} · {unlockedCount}/{stockRows.Length}"; // 현재 등급과 열린 종목 수
            stockRank.fontSize = account.Rank == StockUnlockRank.S ? 14 : 17; // 최상위 칭호가 표시될 두 줄의 글자 크기
            stockRank.text = account.Rank == StockUnlockRank.S ? $"{rankProgress}\n{account.RankTitle}" : rankProgress; // S등급의 로컬 칭호와 기존 진행 표시
            realizedProfit.text = $"실현 손익 {SignedWon(account.RealizedProfit)}"; // 평가액과 구분한 거래 성과

            var quote = engine.Quotes[selectedIndex]; // 선택한 종목의 현재 시세
            var history = engine.GetCandles(selectedIndex); // 다른 종목과 구별되는 10분봉 이력
            selectedName.text = quote.Name; // 선택 종목명 갱신
            selectedTicker.text = quote.Ticker; // 선택 티커 갱신
            selectedIndustry.text = MarketLocale.Text($"content.stock.{quote.Ticker.ToLowerInvariant()}.industry", StockCatalog.All[selectedIndex].Industry); // 고유 종목명과 분리한 산업군 영어 표시
            selectedPrice.text = Won(quote.Price); // 선택 현재가 갱신
            chart.Show(history, quote.Price, campaign.HasEquipment(GameItem.HighSpecPc) ? 5 : 0, account.CanUseAdvancedChart ? 20 : 0); // 장비와 등급의 각 보조지표 전달
            RefreshChartItemEffects(); // 현재 장비 상태와 유효한 종목 리포트 표시
            for (var index = 0; index < axisLabels.Length; index++) // 새 가격축의 모든 라벨 갱신
            {
                axisLabels[index].text = Won(chart.GetGridPrice(index)); // 차트 눈금과 같은 가격 표시
            }

            var hasCandle = history.Count > 0; // 완성된 봉 존재 여부
            var latest = hasCandle ? history[history.Count - 1] : default; // 선택 종목의 최근 봉
            emptyChart.enabled = !hasCandle; // 첫 봉 이전에만 기다림 안내 표시
            candleValues[0].text = hasCandle ? Won(latest.Open) : "—"; // 최근 봉 시작 가격
            candleValues[1].text = hasCandle ? Won(latest.High) : "—"; // 최근 봉 관측 최고가
            candleValues[2].text = hasCandle ? Won(latest.Low) : "—"; // 최근 봉 관측 최저가
            candleValues[3].text = hasCandle ? Won(latest.Close) : "—"; // 최근 봉 종료 가격
            RefreshOrderPanel(); // 선택 종목의 주문 미리보기와 현금 갱신
            RefreshNewsBar(); // 이번 틱까지 공개된 장중 뉴스 표시
            RefreshRankTools(); // 현재 장의 분산 매수와 상관 데이터 갱신
            RefreshNewsDetails(); // 공개된 정정 뉴스와 연속 발표를 상세 화면에 반영
            RefreshSettlement(); // 새로운 거래일과 장 마감 후 정산 반영
            RefreshDebtRepayment(); // 현재 상환 한도와 종료 상태 반영
            RefreshAccountViews(); // 열려 있는 자산 현황과 체결 내역 갱신
            RefreshRoomHud(); // 방에서 공유하는 거래일과 계좌 정보 갱신
            RefreshSaveEntry(); // 현재 화면에서 조작할 저장 진입 버튼 갱신
        }

        private static string TimeText(TimeSpan time) => time.ToString(@"hh\:mm", CultureInfo.InvariantCulture); // 24시간 시각 표기

        private static string PhaseText(TradingPhase phase) => phase switch // 공통 HUD의 현재 단계 이름
        {
            TradingPhase.Trading => "장중", // 주문 가능한 시장 시간
            TradingPhase.Evening => "장 마감", // 폐장 이후 저녁 생활
            _ => "종료" // 마지막 거래일 정산 완료
        };

        private static string Won(long price) => "₩" + price.ToString("N0", CultureInfo.InvariantCulture); // 세 자릿수 천 단위 구분 원화

        private Image Block(RectTransform parent, string name, float x, float y, float width, float height, Color tint) // 단색 배경 또는 구분선 생성
        {
            var image = Place<Image>(parent, name, x, y, width, height); // 배경 사각형 좌표
            image.color = tint; // 단색 배경 적용
            image.raycastTarget = false; // 일반 배경의 클릭 검사 제외
            return image; // 자식 배치 또는 효과 변경용 배경 전달
        }

        private Text Label(RectTransform parent, string name, string value, float x, float y, float width, float height, int size, Color tint, TextAnchor alignment = TextAnchor.MiddleLeft, bool bold = false) // 동일한 글꼴의 화면 텍스트 생성
        {
            var label = Place<LocalizedMarketText>(parent, name, x, y, width, height); // 기존 한글 문구를 보존하고 영어로 다시 표시하는 라벨 배치
            label.font = font; // 공통 화면 글꼴 적용
            label.fontSize = size; // 정보 위계에 맞춘 크기 설정
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal; // 주요 정보의 굵기 강조
            label.text = value; // 표시할 문자열 지정
            label.color = tint; // 화면 텍스트 색상 지정
            label.alignment = alignment; // 지정한 방향으로 정렬
            label.raycastTarget = false; // 버튼 위 텍스트의 클릭 가로채기 방지
            displayLabels.Add((label, size)); // 다른 글자 배율에서 복원할 최초 크기
            ApplyDisplayText(label, size); // 생성 시점에도 기기에서 선택한 글자 크기 적용
            return label; // 이후 값을 갱신할 텍스트 전달
        }

        private static T Place<T>(RectTransform parent, string name, float x, float y, float width, float height) where T : Graphic // 왼쪽 위 기준 사각형 그래픽 배치
        {
            var item = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); // UI 좌표를 갖춘 오브젝트
            item.SetParent(parent, false); // 지정한 UI 패널 아래 배치
            item.anchorMin = new Vector2(0f, 1f); // 부모 왼쪽 위 최소 앵커
            item.anchorMax = item.anchorMin; // 부모 왼쪽 위 최대 앵커
            item.pivot = item.anchorMin; // 왼쪽 위 중심점으로 위치 고정
            item.anchoredPosition = new Vector2(x, -y); // 아래로 증가하는 화면 좌표 적용
            item.sizeDelta = new Vector2(width, height); // 고정 기준 크기 지정
            return item.gameObject.AddComponent<T>(); // 지정한 그래픽 부착과 반환
        }
    }
}
