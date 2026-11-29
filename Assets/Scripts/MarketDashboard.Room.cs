using UnityEngine; // 플레이어 방 영역과 원본 프리팹 연결
using UnityEngine.EventSystems; // 화면 전환 후 키보드 선택 위치
using UnityEngine.UI; // 게임 상태와 방의 이동 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장과 방이 공유하는 화면 상태
    {
        [SerializeField] private RectTransform roomArtwork; // 드라이브 스프라이트를 배치한 방 프리팹
        private static readonly Color32 RoomBar = new Color32(15, 26, 39, 255); // 방의 상태바 배경
        private static readonly Color32 RoomAmber = new Color32(252, 184, 48, 255); // 장중 상태와 모니터 강조색
        private RectTransform roomFrame; // 플레이어 방 화면 전체 영역
        private bool showingRoom = true; // 방에서 시작하는 화면 상태
        private Text roomDay; // 현재 거래일 표시
        private Text roomClock; // 실제 게임 내 시각 표시
        private Text roomMarketState; // 현재 장 운영 상태
        private Image roomMarketChip; // 장 상태에 따라 바뀌는 배경
        private Text roomCash; // 계좌의 실제 보유 현금
        private Text roomDebt; // 채무 원금
        private Text roomInterest; // 첫 달 이자 납부 안내
        private Button roomMonitor; // 투자 창을 열 수 있는 방 모니터
        private Button roomWait; // 방에서 30분 기다리기
        private Button roomRoutine; // 아침 개장 대기 또는 저녁 취침
        private Text roomRoutineLabel; // 아침과 저녁에 달라지는 행동 이름
        private Text roomWakeNotice; // 자정에 취침한 뒤 늦게 기상한 안내

        private void BuildPlayerRoom(RectTransform full, RectTransform dashboard) // 방 배경과 공유 HUD 구성
        {
            if (roomArtwork == null) // 방 아트 연결이 빠진 씬인지 확인
            {
                showingRoom = false; // 아트가 없는 씬의 기존 투자 화면 유지
                Debug.LogWarning("플레이어 방 프리팹이 연결되지 않았습니다.", this); // 씬 설정 누락 안내
                return; // 이동 버튼과 방 화면 생성 생략
            }

            roomFrame = new GameObject("Player room", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>(); // 16대9 방 영역과 화면 밖 소품 가림
            roomFrame.SetParent(full, false); // 투자 화면과 같은 캔버스 사용
            roomFrame.sizeDelta = dashboard.sizeDelta; // 같은 기준 해상도로 방 배치
            var artwork = Instantiate(roomArtwork, roomFrame, false); // 별도 소품으로 조립한 방 프리팹 표시
            artwork.name = roomArtwork.name; // 실행 중에도 방 프리팹 이름 식별
            var monitor = artwork.Find("Workstation/desk-monitor")?.GetComponent<Image>(); // 방 프리팹 안의 모니터 이미지 탐색
            if (monitor == null) // 화면 진입에 필요한 모니터 유무 확인
            {
                Debug.LogWarning("플레이어 방 모니터가 연결되지 않았습니다.", this); // 씬 구성 누락 안내
                Destroy(roomFrame.gameObject); // 이동할 수 없는 방 제거
                roomFrame = null; // 방이 없는 투자 화면 상태 적용
                showingRoom = false; // 시작 화면으로 투자 창 선택
                return; // HUD와 모니터 입력 생성 생략
            }
            BindRoomMonitor(monitor); // 실제 모니터에 투자 화면 클릭 연결
            BuildRoomHud(); // 방 상태바의 실시간 정보 영역 구성
        }

        private void BindRoomMonitor(Image monitor) // 방 모니터의 포인터와 키보드 조작 연결
        {
            monitor.raycastTarget = true; // 모니터가 그려진 위치의 입력 허용
            roomMonitor = monitor.gameObject.AddComponent<Button>(); // 모니터 스프라이트 위의 클릭 동작
            roomMonitor.targetGraphic = monitor; // 모니터 자체에 선택 효과 적용
            var colors = roomMonitor.colors; // 일반 버튼의 색상 설정 불러오기
            colors.highlightedColor = new Color32(255, 236, 185, 255); // 모니터에 마우스를 올렸을 때 따뜻한 색상
            colors.selectedColor = colors.highlightedColor; // 키보드 선택 시 같은 색상
            colors.disabledColor = Color.white; // 뒤쪽에 보이는 모니터의 원래 색상
            roomMonitor.colors = colors; // 모니터 상태에 따른 색상 연결
            roomMonitor.onClick.AddListener(() => ShowRoom(false)); // 모니터를 누르면 투자 창 열기
            var hint = Label(monitor.rectTransform, "Monitor hint", "모니터 · 투자", 0, -34, monitor.rectTransform.rect.width, 28, 17, RoomAmber, TextAnchor.MiddleCenter, true); // 모니터 위의 짧은 용도 표시
            var outline = hint.gameObject.AddComponent<Outline>(); // 방 벽에서도 읽을 수 있는 글자 외곽선
            outline.effectColor = new Color32(30, 20, 15, 255); // 밝은 글자와 대비되는 윤곽색
        }

        private void BuildRoomHud() // 상단 시장 상태와 하단 이자 안내 구성
        {
            Block(roomFrame, "Room header", 0, 0, 1440, 78, RoomBar); // 방의 상단 네이비 영역
            Block(roomFrame, "Room header line", 0, 76, 1440, 2, Border); // 상태바 아래 경계
            var dayCard = RoomHudCard("Room day card", 14, 150); // 게임 날짜 상자
            roomDay = Label(dayCard, "Room trading day", "", 0, 0, 150, 50, 27, Foreground, TextAnchor.MiddleCenter, true); // 현재 거래일 연결 대상
            var clockCard = RoomHudCard("Room clock card", 177, 150); // 게임 시각 상자
            roomClock = Label(clockCard, "Room clock", "", 0, 0, 150, 50, 27, Foreground, TextAnchor.MiddleCenter, true); // 현재 장중 시각 연결 대상
            roomMarketChip = Block(roomFrame, "Room market chip", 340, 14, 133, 50, RoomAmber); // 장중 또는 마감 상태 상자
            roomMarketState = Label(roomMarketChip.rectTransform, "Room market state", "", 0, 0, 133, 50, 25, RoomBar, TextAnchor.MiddleCenter, true); // 장 상태 연결 대상
            Block(roomFrame, "Room header divider", 491, 17, 2, 44, Border); // 시장 시각과 재무 정보 구분선
            roomCash = RoomBalance("Room cash", "보유 현금", 512, 440, CandlestickGraphic.Rising); // 최신 보유 현금 표시
            roomDebt = RoomBalance("Room debt", "채무 잔액", 968, 458, CandlestickGraphic.Falling); // 채무 잔액 표시
            Block(roomFrame, "Room footer", 0, 752, 1440, 58, RoomBar); // 방의 하단 상태바
            Block(roomFrame, "Room footer line", 0, 752, 1440, 2, Border); // 방과 상태바 사이 경계선
            roomInterest = Label(roomFrame, "Room interest", "", 24, 758, 636, 42, 19, Foreground); // 실제 월 이자와 납부 상태 표시
            roomWakeNotice = Label(roomFrame, "Room wake notice", "", 663, 758, 340, 42, 17, RoomAmber); // 늦게 기상한 날의 시장 경과 안내
            roomWait = OrderButton(roomFrame, "Room wait", "30분 대기", 1015, 760, 175, 40, Row, () => marketSession.WaitMinutes(30)); // 방에서 행동 시간 진행
            roomRoutine = OrderButton(roomFrame, "Room routine", "", 1204, 760, 222, 40, ActiveRow, RepeatRoomRoutine); // 시기에 맞는 주요 행동
            roomRoutineLabel = roomRoutine.GetComponentInChildren<Text>(); // 주요 행동 버튼의 문구
        }

        private RectTransform RoomHudCard(string name, float x, float width) // 시안과 같은 얇은 테두리의 상태 상자
        {
            Block(roomFrame, name + " border", x, 14, width, 50, Border); // 카드의 네이비 외곽선
            return Block(roomFrame, name, x + 1, 15, width - 2, 48, Row).rectTransform; // 카드 안쪽의 값 배치 기준
        }

        private Text RoomBalance(string name, string title, float x, float width, Color amountColor) // 실시간 계좌 수치 상자
        {
            var card = RoomHudCard(name + " card", x, width); // 재무 정보 배경과 외곽선
            Label(card, name + " caption", title, 15, 0, 154, 48, 22, Foreground, bold: true); // 해당 금액의 의미
            return Label(card, name, "", 159, 0, width - 176, 48, 27, amountColor, TextAnchor.MiddleRight, true); // 실시간 금액 표시
        }

        private void ShowRoom(bool show) // 한 시장 세션 안에서 방과 투자 화면 전환
        {
            var input = EventSystem.current; // 화면의 현재 선택 관리자
            input?.SetSelectedGameObject(null); // 숨겨질 화면의 조작 대상 초기화
            showingRoom = show; // 전환할 화면 저장
            showingSettlement = false; // 모니터를 다시 열 때 차트부터 표시
            ResetOrderIntent(); // 화면 이동 전의 주문 확인 상태 해제
            roomMonitor.interactable = show; // 투자 창 뒤에 있는 모니터의 중복 조작 제한
            investmentOverlay.gameObject.SetActive(!show); // 방 위에 투자 창 표시 또는 숨김
            if (!show) // 모니터로 투자 창을 여는 경우 확인
            {
                LayoutInvestmentWindow(); // 현재 게임 화면에 맞춰 투자 창 배치
            }
            Refresh(); // 같은 계좌와 시각의 최신 표시 가져오기
            var focus = show ? roomMonitor.gameObject : stockRows[selectedIndex].gameObject; // 모니터 또는 선택 종목의 키보드 포커스
            input?.SetSelectedGameObject(focus); // 화면 전환 후에도 키보드 탐색 유지
        }

        private void RepeatRoomRoutine() // 현재 생활 시간에 어울리는 행동 실행
        {
            if (campaign.Phase == TradingPhase.Morning) // 아침의 남은 준비 시간 확인
            {
                marketSession.WaitForOpening(); // 방에서 09시 개장까지 진행
            }
            else // 저녁 주요 행동
            {
                campaign.TrySleep(); // 취침하고 다음 거래일 아침으로 이동
            }
            FocusRoomEntry(); // 행동 버튼을 숨긴 뒤 모니터 선택 복원
        }

        private void FocusRoomEntry() // 방에서 키보드로 투자 화면을 선택
        {
            var input = EventSystem.current; // 현재 화면 입력 관리자
            if (input != null && (input.currentSelectedGameObject == null || !input.currentSelectedGameObject.activeInHierarchy)) // 선택이 없거나 버튼이 숨겨진 상태 확인
            {
                input.SetSelectedGameObject(roomMonitor.gameObject); // 모니터에 키보드 선택 연결
            }
        }

        private void RefreshRoomHud() // 시장 엔진과 동일한 방의 상태 정보 표시
        {
            if (roomFrame == null) // 방 프리팹이 포함되지 않은 씬인지 확인
            {
                return; // 방 상태 텍스트 접근 생략
            }
            roomDay.text = $"{campaign.TradingDay}일차"; // 현재 캠페인 거래일 표시
            roomClock.text = TimeText(campaign.TimeOfDay); // 거래일 전체에서 공통으로 쓰는 시각
            roomMarketState.text = PhaseText(campaign.Phase); // 아침·장중·저녁·종료 표시
            roomMarketChip.color = engine.IsOpen ? RoomAmber : ActiveRow; // 장중과 마감의 시각 구분
            roomMarketState.color = engine.IsOpen ? RoomBar : Foreground; // 상태 배경과 글자 대비 유지
            roomCash.text = Won(account.Cash); // 최신 계좌 현금 표시
            roomDebt.text = Won(campaign.DebtBalance); // 같은 캠페인의 채무 원금 표시
            roomInterest.text = SettlementInterestText(); // 정산 화면과 일치하는 납부 안내
            roomWakeNotice.text = campaign.LateWake ? "늦잠 · 개장 후 1시간 경과" : ""; // 자정 이후 늦게 기상한 안내
            roomWait.gameObject.SetActive(!campaign.IsComplete); // 마지막 정산 이후 행동 제한
            var hasRoutine = campaign.Phase == TradingPhase.Morning || campaign.Phase == TradingPhase.Evening; // 생활 시간의 주요 행동 활성화 조건
            roomRoutine.gameObject.SetActive(hasRoutine); // 장중과 캠페인 종료 후 중복 행동 숨김
            roomRoutineLabel.text = campaign.Phase == TradingPhase.Morning ? "개장까지 대기" : "취침"; // 아침과 저녁의 행동 이름
        }
    }
}
