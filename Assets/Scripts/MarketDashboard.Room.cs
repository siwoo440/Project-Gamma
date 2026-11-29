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
        private RectTransform roomContent; // 방 아트와 일반 버튼의 공통 영역
        private CanvasGroup roomControlsInput; // 방의 포인터와 키보드 조작 범위
        private Button investmentRoomSource; // 투자 창을 열었던 방 소품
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
        private Button roomRoutine; // 폐장 후의 취침 버튼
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
            roomContent = Block(roomFrame, "Room contents", 0, 0, dashboard.sizeDelta.x, dashboard.sizeDelta.y, Color.clear).rectTransform; // 방 아트와 상태바의 좌표 영역
            roomContent.pivot = new Vector2(0.5f, 0.5f); // 원본 아트와 같은 가운데 정렬
            roomContent.anchorMin = new Vector2(0.5f, 0.5f); // 방 가운데 고정 기준
            roomContent.anchorMax = roomContent.anchorMin; // 기준 해상도 유지
            roomContent.anchoredPosition = Vector2.zero; // 방 전체와 같은 위치
            roomControlsInput = roomContent.gameObject.AddComponent<CanvasGroup>(); // 대화창과 투자 화면의 방 입력 잠금
            var artwork = Instantiate(roomArtwork, roomContent, false); // 별도 소품으로 조립한 방 프리팹 표시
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
            BuildRoomHud(); // 방 상태바의 실시간 정보 영역 구성
            BuildRoomObjects(artwork); // 모니터와 기존 방 소품의 클릭 연결
            BuildOutings(); // 방에 연결된 장소 목록과 방문 화면 구성
            BuildItemScreens(); // 외출과 방에서 공유하는 물품 화면 배치
            BuildRoomItemEntry(); // 방에서 보유품과 장비 확인
            BuildRoomBanking(); // 은행과 인터넷의 실제 금융 패널 구성
        }

        private void BuildRoomHud() // 상단 시장 상태와 하단 이자 안내 구성
        {
            Block(roomContent, "Room header", 0, 0, 1440, 78, RoomBar); // 방의 상단 네이비 영역
            Block(roomContent, "Room header line", 0, 76, 1440, 2, Border); // 상태바 아래 경계
            var dayCard = RoomHudCard("Room day card", 14, 150); // 게임 날짜 상자
            roomDay = Label(dayCard, "Room trading day", "", 0, 0, 150, 50, 27, Foreground, TextAnchor.MiddleCenter, true); // 현재 거래일 연결 대상
            var clockCard = RoomHudCard("Room clock card", 177, 150); // 게임 시각 상자
            roomClock = Label(clockCard, "Room clock", "", 0, 0, 150, 50, 27, Foreground, TextAnchor.MiddleCenter, true); // 현재 장중 시각 연결 대상
            roomMarketChip = Block(roomContent, "Room market chip", 340, 14, 133, 50, RoomAmber); // 장중 또는 마감 상태 상자
            roomMarketState = Label(roomMarketChip.rectTransform, "Room market state", "", 0, 0, 133, 50, 25, RoomBar, TextAnchor.MiddleCenter, true); // 장 상태 연결 대상
            Block(roomContent, "Room header divider", 491, 17, 2, 44, Border); // 시장 시각과 재무 정보 구분선
            roomCash = RoomBalance("Room cash", "보유 현금", 512, 440, risingTone); // 최신 보유 현금 표시
            roomDebt = RoomBalance("Room debt", "채무 잔액", 968, 340, fallingTone); // 저장 버튼 왼쪽의 채무 잔액 표시
            Block(roomContent, "Room footer", 0, 752, 1440, 58, RoomBar); // 방의 하단 상태바
            Block(roomContent, "Room footer line", 0, 752, 1440, 2, Border); // 방과 상태바 사이 경계선
            roomInterest = Label(roomContent, "Room interest", "", 24, 758, 565, 42, 19, Foreground); // 실제 월 이자와 납부 상태 표시
            roomSummary = Label(roomContent, "Room day summary", "", 610, 758, 393, 25, 16, Foreground); // 자정까지 남은 시간과 우편 수
            roomWakeNotice = Label(roomContent, "Room wake notice", "", 610, 780, 393, 23, 16, RoomAmber); // 늦게 기상한 날의 시장 경과 안내
            roomWait = OrderButton(roomContent, "Room wait", "30분 대기", 1015, 760, 175, 40, Row, () => marketSession.WaitMinutes(30)); // 방에서 행동 시간 진행
            roomRoutine = OrderButton(roomContent, "Room routine", "취침", 1204, 760, 222, 40, ActiveRow, () => OpenRoomBed(roomRoutine)); // 저녁 취침 후 다음 날 개장
        }

        private RectTransform RoomHudCard(string name, float x, float width) // 시안과 같은 얇은 테두리의 상태 상자
        {
            Block(roomContent, name + " border", x, 14, width, 50, Border); // 카드의 네이비 외곽선
            return Block(roomContent, name, x + 1, 15, width - 2, 48, Row).rectTransform; // 카드 안쪽의 값 배치 기준
        }

        private Text RoomBalance(string name, string title, float x, float width, Color amountColor) // 실시간 계좌 수치 상자
        {
            var card = RoomHudCard(name + " card", x, width); // 재무 정보 배경과 외곽선
            Label(card, name + " caption", title, 15, 0, 154, 48, 22, Foreground, bold: true); // 해당 금액의 의미
            return Label(card, name, "", 159, 0, width - 176, 48, 27, amountColor, TextAnchor.MiddleRight, true); // 실시간 금액 표시
        }

        private void ShowRoom(bool show, Button source = null) // 한 시장 세션 안에서 방과 투자 화면 전환
        {
            if (roomFrame == null || showingRoom == show || !show && (campaign.IsAwayFromRoom || outingsOverlay.gameObject.activeSelf || showingDebtRepayment)) // 방에서만 투자 창으로 전환 가능한 상태 확인
            {
                return; // 현재 화면과 키보드 선택 유지
            }
            if (showingNewsDetail) // 방으로 돌아가기 전에 열린 뉴스 확인
            {
                CloseNewsDetail(); // 다음 투자 창을 열 때 남지 않도록 닫기
            }
            if (showingReservationList) // 방으로 돌아가기 전에 열린 예약 내역 확인
            {
                CloseReservationList(); // 다음 투자 창을 열 때 정상 입력을 복원
            }
            if (showingAccount) // 투자 차단막 위에 남은 자산 조회 확인
            {
                CloseAccountView(); // 다음 모니터 진입 전에 조회 화면 닫기
            }
            if (rankToolsOpen) // 투자에서 사용하던 등급 도구 확인
            {
                CloseRankTools(); // 방으로 이동하면서 입력창과 분석 닫기
            }
            var input = EventSystem.current; // 화면의 현재 선택 관리자
            input?.SetSelectedGameObject(null); // 숨겨질 화면의 조작 대상 초기화
            showingRoom = show; // 전환할 화면 저장
            showingSettlement |= campaign.IsComplete; // 종료 이후 모니터에서 최종 결산 표시
            ResetOrderIntent(); // 화면 이동 전의 주문 확인 상태 해제
            roomHoveredObject = null; // 화면 전환 전의 포인터 안내 제거
            roomControlsInput.interactable = show; // 현재 방의 키보드 조작만 허용
            roomControlsInput.blocksRaycasts = show; // 현재 방의 마우스 조작만 허용
            if (!show) // 소품으로 투자 창을 여는 경우 확인
            {
                investmentRoomSource = source != null ? source : roomMonitor; // 복귀할 방 위치 보관
                LayoutInvestmentWindow(); // 현재 게임 화면에 맞춰 투자 창 배치
            }
            SetInvestmentWindowVisible(!show); // 현재 조작할 투자 창 표시 상태 지정
            Refresh(); // 같은 계좌와 시각의 최신 표시 가져오기
            var focus = show ? investmentRoomSource : stockRows[selectedIndex]; // 방의 원래 위치 또는 선택 종목의 키보드 포커스
            input?.SetSelectedGameObject(focus.gameObject); // 화면 전환 후에도 키보드 탐색 유지
        }

        private void FocusRoomEntry() // 방과 행동 창의 키보드 선택 복구
        {
            var input = EventSystem.current; // 현재 화면 입력 관리자
            if (input != null && (input.currentSelectedGameObject == null || !input.currentSelectedGameObject.activeInHierarchy)) // 조작 위치가 없는 프레임 확인
            {
                var focus = roomPanel.gameObject.activeSelf ? roomPanelClose : roomMonitor; // 현재 표시된 패널의 기본 조작
                input.SetSelectedGameObject(focus.gameObject); // 현재 화면의 기본 키보드 선택
            }
        }

        private void RefreshRoomHud() // 시장 엔진과 동일한 방의 상태 정보 표시
        {
            if (roomFrame == null) // 방 프리팹이 포함되지 않은 씬인지 확인
            {
                return; // 방 상태 텍스트 접근 생략
            }
            roomDay.text = MarketLocale.Format("ui.room.day", $"{campaign.TradingDay}일차", ("day", campaign.TradingDay)); // 상태바에 맞는 짧은 거래일 한영 표시
            roomClock.text = TimeText(campaign.TimeOfDay); // 거래일 전체에서 공통으로 쓰는 시각
            roomMarketState.text = PhaseText(campaign.Phase); // 장중·폐장·종료 표시
            roomMarketChip.color = engine.IsOpen ? RoomAmber : ActiveRow; // 장중과 마감의 시각 구분
            roomMarketState.color = engine.IsOpen ? RoomBar : Foreground; // 상태 배경과 글자 대비 유지
            roomCash.text = Won(account.Cash); // 최신 계좌 현금 표시
            roomDebt.text = Won(campaign.DebtBalance); // 같은 캠페인의 채무 원금 표시
            roomInterest.text = RoomInterestSummary(); // 정산 화면과 일치하는 납부 안내
            roomWakeNotice.text = campaign.LateWake ? "늦잠 · 개장 후 1시간 경과" : ""; // 자정 이후 늦게 기상한 안내
            roomWait.gameObject.SetActive(!campaign.IsComplete); // 마지막 정산 이후 행동 제한
            RefreshRoomSummary(); // 남은 생활 시간과 새 우편 표시
            RefreshRoomPanel(); // 열려 있는 방 행동의 실행 조건과 결과 갱신
            roomRoutine.gameObject.SetActive(campaign.Phase == TradingPhase.Evening); // 폐장 후 저녁에만 취침 표시
            if (roomDoor != null) // 프리팹에 방문이 있는지 확인
            {
                roomDoor.interactable = !campaign.IsComplete; // 캠페인 최종 결산 이후 출발 제한
            }
            RefreshOutings(); // 실제 위치와 시간의 변경 반영
            RefreshItemScreen(); // 실제 시각과 위치로 외출 안내 갱신
        }
    }
}
