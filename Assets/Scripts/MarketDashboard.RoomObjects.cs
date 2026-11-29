using System; // 방 패널의 표시와 행동 함수
using System.Collections.Generic; // 방 오브젝트 순서와 안내 목록
using UnityEngine; // 방 소품과 클릭 강조 배치
using UnityEngine.EventSystems; // 포인터와 키보드 선택 응답
using UnityEngine.InputSystem; // 방의 닫기 및 탭 이동 조작
using UnityEngine.UI; // 방 소품 버튼과 패널 구성

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 방 오브젝트와 공통 행동 패널
    {
        private static readonly Color32 RoomPanelColor = new Color32(46, 37, 31, 255); // 방 패널의 따뜻한 바탕
        private readonly List<Button> roomFocusOrder = new List<Button>(); // 탭으로 이동하는 방 조작 순서
        private readonly Dictionary<GameObject, Func<string>> roomObjectHints = new Dictionary<GameObject, Func<string>>(); // 소품별 현재 안내 문구
        private GameObject roomHoveredObject; // 포인터가 가리키는 방 오브젝트
        private Button roomDoor; // 외출 화면을 여는 방문
        private RectTransform roomPanel; // 오브젝트의 공통 행동 화면
        private Text roomPanelTitle; // 현재 열린 행동 화면 제목
        private Text roomPanelBody; // 진행 상태와 결과 문구
        private Text roomPanelActionLabel; // 행동 확인 버튼의 문구
        private Button roomPanelAction; // 현재 행동의 확인 버튼
        private Button roomPanelClose; // 방 패널을 닫는 버튼
        private Button roomPanelSource; // 닫은 뒤 돌아갈 원래 소품
        private Func<string> roomPanelText; // 공통 시계에 맞춘 행동 설명
        private Action roomPanelConfirm; // 현재 선택한 확인 동작
        private Func<bool> roomPanelCanConfirm; // 현재 시각과 소지품을 기준으로 확인할 실행 조건
        private Text roomObjectHint; // 포인터 또는 키보드의 소품 이름과 시간

        private void BuildRoomObjects(RectTransform artwork) // 원본 스프라이트에 방 행동 연결
        {
            BuildRoomCueLayer(); // 원본 소품 위의 안내와 조작 윤곽 준비
            roomMonitor = BindRoomObject(artwork, "Workstation/desk-monitor", () => "모니터 · 투자 화면 · 0분", source => ShowRoom(false, source)); // 모니터에서 투자 화면 진입
            BindRoomObject(artwork, "Bed/bed-bed-frame", () => "침대 · 취침 · 15:30 이후", OpenRoomBed); // 침대에서 취침 안내
            roomDoor = BindRoomObject(artwork, "Entry/entry-door", () => "방문 · 외출 · 왕복 60분 + 장소별 시간", OpenRoomDoor); // 현관에서 외출 정보 표시
            BindRoomObject(artwork, "Entry/entry-mailbox", () => "우편함 · " + RoomActionTiming(TradingCampaign.MailReadMinutes), OpenRoomMailbox); // 현관 우편함 클릭 연결
            BindRoomObject(artwork, "Workstation/desk-newspaper", () => "신문 · " + RoomActionTiming(TradingCampaign.NewspaperMinutes), OpenRoomNewspaper); // 책상 위 신문 클릭 연결
            BindRoomObject(artwork, "Entry/entry-fridge", () => "냉장고 · " + RoomActionTiming(TradingCampaign.MealMinutes), OpenRoomFridge); // 냉장고의 식사 안내 연결
            BindRoomObject(artwork, "Bed/details-phone", () => "휴대폰 · " + RoomActionTiming(TradingCampaign.PhoneMinutes), OpenRoomPhone); // 휴대폰의 주요 알림 연결
            BindRoomObject(artwork, "Workstation/desk-desk", () => "책상 · 거래 일지와 통계 · 0분", OpenRoomDesk); // 책상에서 거래 기록 조회
            BindRoomObject(artwork, "Wall/bed-window", () => "창문 · 현재 시각 · 0분", OpenRoomWindow); // 창문에서 현재 시각 확인
            BindRoomObject(artwork, "Wall/wall-calendar", () => "달력 · 일정 확인 · 0분", OpenRoomCalendar); // 달력에서 거래 일정 확인
            roomFocusOrder.Add(roomWait); // 키보드로 대기 버튼 이동
            roomFocusOrder.Add(roomRoutine); // 키보드로 저녁의 취침 버튼 이동
            roomObjectHint = Label(roomContent, "Room object hint", "", 230, 695, 980, 46, 20, RoomAmber, TextAnchor.MiddleCenter, true); // 양쪽 화면 메뉴와 겹치지 않는 소품 안내
            roomObjectHint.gameObject.AddComponent<Outline>().effectColor = new Color32(30, 20, 15, 255); // 배경 위 글자의 대비 윤곽선
            BuildRoomPanel(); // 세부 행동의 공통 대화창 배치
        }

        private Button BindRoomObject(RectTransform artwork, string path, Func<string> hint, Action<Button> click) // 기존 소품의 클릭 및 초점 연결
        {
            var image = artwork.Find(path)?.GetComponent<Image>(); // 방 프리팹의 소품 이미지 탐색
            if (image == null) // 소품의 배치 여부 검사
            {
                Debug.LogWarning($"방 소품을 찾을 수 없습니다. {path}", this); // 빠진 소품 경로 표시
                return null; // 해당 소품만 연결 생략
            }
            image.raycastTarget = true; // 표시된 소품 위치의 포인터 입력 허용
            var button = image.gameObject.AddComponent<Button>(); // 원본 소품에 클릭 조작 추가
            button.targetGraphic = image; // 선택 효과를 원본 스프라이트에 적용
            var colors = button.colors; // 클릭과 키보드 이동의 기본 색상
            colors.highlightedColor = Color.white; // 마우스 윤곽 안에 원본 소품 색 유지
            colors.selectedColor = Color.white; // 키보드 테두리 안에 원본 소품 색 유지
            colors.pressedColor = new Color32(255, 236, 185, 255); // 누르는 순간의 원본 소품 강조
            colors.disabledColor = Color.white; // 잠긴 화면에서도 원본 색 유지
            button.colors = colors; // 소품 버튼의 상태별 색 설정
            button.onClick.AddListener(() => click(button)); // 해당 소품의 행동 열기
            roomFocusOrder.Add(button); // 탭 이동 순서에 소품 등록
            roomObjectHints.Add(button.gameObject, hint); // 현재 방 행동에 맞는 안내 등록
            AddRoomInteractionCue(button); // 실제로 눌러 조작하는 소품의 표시 등록
            var events = image.gameObject.AddComponent<EventTrigger>(); // 소품의 포인터 안내 이벤트
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter }; // 포인터가 소품에 들어오는 사건
            enter.callback.AddListener(_ => roomHoveredObject = button.gameObject); // 포인터가 가리키는 소품 저장
            events.triggers.Add(enter); // 소품의 진입 이벤트 연결
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit }; // 포인터가 소품에서 나가는 사건
            exit.callback.AddListener(_ => ClearRoomHover(button.gameObject)); // 가리키던 소품 상태 정리
            events.triggers.Add(exit); // 소품의 이탈 이벤트 연결
            return button; // 다른 화면에서 돌아갈 클릭 위치
        }

        private void ClearRoomHover(GameObject source) // 뒤늦은 이탈로 다른 소품 안내가 사라지는 문제 방지
        {
            if (roomHoveredObject == source) // 이탈한 소품과 현재 소품 비교
            {
                roomHoveredObject = null; // 포인터의 소품 안내 해제
            }
        }

        private void BuildRoomPanel() // 방의 공통 대화창과 입력 차단막 구성
        {
            var shade = Block(roomFrame, "Room action overlay", 0, 0, 1440, 810, new Color32(14, 10, 9, 168)); // 방 패널을 읽기 쉬운 차단막
            shade.raycastTarget = true; // 뒤에 있는 방 오브젝트의 포인터 입력 차단
            roomPanel = shade.rectTransform; // 표시 상태를 바꾸는 대화창 전체 영역
            var card = Block(roomPanel, "Room action card", 390, 201, 660, 408, RoomPanelColor).rectTransform; // 방 소품의 공통 설명 카드
            roomPanelTitle = Label(card, "Room action title", "", 30, 24, 600, 52, 30, RoomAmber, bold: true); // 선택한 소품의 행동 제목
            roomPanelBody = Label(card, "Room action details", "", 30, 90, 600, 222, 21, Foreground, TextAnchor.UpperLeft); // 현재 거래 시각과 행동 안내
            roomPanelClose = OrderButton(card, "Close room action", "닫기", 30, 337, 150, 45, Row, CloseRoomPanel); // 이전 방 위치에 돌아가는 버튼
            roomPanelAction = OrderButton(card, "Confirm room action", "", 362, 337, 268, 45, ActiveRow, () => roomPanelConfirm?.Invoke()); // 소품에 연결한 행동 실행
            roomPanelActionLabel = roomPanelAction.GetComponentInChildren<Text>(); // 행동에 맞춰 바뀌는 확인 문구
            BuildRoomMailPaging(card); // 이전과 다음 문서 버튼 배치
            BuildRoomItemPhoneEntry(card); // 휴대폰의 정보 확인권 구입 버튼
            BuildRoomPhoneBanking(card); // 휴대폰의 인터넷뱅킹 진입 버튼 배치
            roomPanel.gameObject.SetActive(false); // 오브젝트가 선택되기 전 대화창 숨김
        }

        private void OpenRoomPanel(Button source, string title, Func<string> body, string actionLabel = null, Action action = null, Func<bool> canConfirm = null) // 클릭한 위치와 함께 방 행동 패널 열기
        {
            roomPanelSource = source; // 닫을 때 되돌릴 방 소품 저장
            roomPanelText = body; // 패널 본문의 실시간 계산 함수 저장
            roomPanelConfirm = action; // 확인 버튼의 현재 행동 연결
            roomPanelCanConfirm = canConfirm; // 게임 진행과 함께 갱신할 실행 조건
            roomMailPanelOpen = false; // 새 패널은 우편 탐색 조작 초기화
            phoneBankingSource = null; // 새 패널의 휴대폰 전용 조작 초기화
            roomPanelTitle.text = title; // 선택한 방 행동 제목 적용
            roomPanelActionLabel.text = actionLabel ?? string.Empty; // 행동 버튼의 표시 문구 적용
            roomPanelAction.gameObject.SetActive(action != null); // 정보만 제공하는 패널의 확인 버튼 숨김
            roomHoveredObject = null; // 덮인 방 소품의 포인터 상태 제거
            roomControlsInput.interactable = false; // 배경 소품의 키보드 조작 제한
            roomControlsInput.blocksRaycasts = false; // 패널 아래 방 입력 잠금
            roomPanel.gameObject.SetActive(true); // 설명과 닫기 버튼 표시
            RefreshRoomPanel(); // 열리는 시점의 실제 행동 상태 표시
            EventSystem.current?.SetSelectedGameObject(roomPanelClose.gameObject); // 시간 소모 행동의 안전한 시작 위치
        }

        private void CloseRoomPanel() // 방 행동을 닫고 기존 소품에 키보드 포커스 복귀
        {
            roomPanel.gameObject.SetActive(false); // 대화창과 클릭 차단막 숨김
            roomControlsInput.interactable = showingRoom; // 방에 돌아왔을 때만 배경 조작 허용
            roomControlsInput.blocksRaycasts = showingRoom; // 활성 방의 마우스 입력 복구
            EventSystem.current?.SetSelectedGameObject(roomPanelSource != null && roomPanelSource.isActiveAndEnabled ? roomPanelSource.gameObject : roomMonitor.gameObject); // 이전 소품 또는 기본 모니터 선택
            roomPanelSource = null; // 닫힌 패널의 원래 선택 해제
            roomPanelText = null; // 닫힌 패널의 본문 계산 정지
            roomPanelConfirm = null; // 숨겨진 패널의 행동 연결 정리
            roomPanelCanConfirm = null; // 종료된 방 행동의 검증 조건 제거
            roomMailPanelOpen = false; // 우편 이전과 다음 버튼의 표시 상태 해제
            phoneBankingSource = null; // 닫은 패널의 휴대폰 전용 조작 해제
        }

        private void RefreshRoomPanel() // 화면의 행동 안내와 현재 조건 갱신
        {
            if (roomPanelText == null) // 열려 있는 방 패널이 없는 상태 확인
            {
                return; // 대화창이 닫힌 동안 갱신 생략
            }
            roomPanelBody.text = roomPanelText(); // 최신 거래 시각과 현재 상태로 행동 안내 갱신
            roomPanelAction.interactable = roomPanelCanConfirm?.Invoke() ?? true; // 지금 할 수 있는 행동에만 확인 입력 허용
            var input = EventSystem.current; // 행동 결과 화면의 현재 선택 위치
            if (!roomPanelAction.IsInteractable() && input?.currentSelectedGameObject == roomPanelAction.gameObject) // 행동이 끝나 비활성화된 선택 버튼 확인
            {
                input.SetSelectedGameObject(roomPanelClose.gameObject); // 다시 조작할 수 있는 닫기 버튼 선택
            }
            RefreshRoomMailPaging(); // 현재 열린 화면에 맞는 우편 탐색 조작 갱신
            RefreshPhoneBanking(); // 휴대폰의 인터넷뱅킹 해금 여부 갱신
        }

        private void HandleRoomInput() // 방 조작과 모달 닫기의 공통 키 입력
        {
            if (TryHandleItemInput() || TryHandleBankingInput() || TryHandleOutingInput()) // 금융 창과 외출 화면의 키 입력 우선 확인
            {
                return; // 외출 화면 뒤의 방 단축키 차단
            }
            FocusRoomEntry(); // 선택이 비어 있을 때 현재 화면의 시작 버튼 적용
            var keyboard = Keyboard.current; // 연결된 현재 키보드
            if (roomPanel.gameObject.activeSelf) // 방 행동 창 표시 여부 확인
            {
                if (keyboard?.escapeKey.wasPressedThisFrame == true) // 뒤로 이동 키 입력 검사
                {
                    CloseRoomPanel(); // 클릭한 오브젝트로 복귀
                }
                return; // 모달 뒤 소품 탐색 제한
            }
            if (keyboard?.tabKey.wasPressedThisFrame == true && roomControlsInput.interactable) // 탭으로 방 오브젝트를 순서대로 이동
            {
                MoveRoomFocus(keyboard.shiftKey.isPressed ? -1 : 1); // 쉬프트 입력에 따른 이동 방향
            }
            RefreshRoomObjectHint(); // 마우스 또는 키보드가 가리키는 오브젝트 안내
        }

        private void MoveRoomFocus(int offset) // 탭 이동에서 보이고 사용 가능한 소품만 선택
        {
            var input = EventSystem.current; // 현재 키보드 선택 관리자
            if (input == null) // 유효한 이벤트 관리자 확인
            {
                return; // 선택할 수 없는 프레임 건너뛰기
            }
            var index = roomFocusOrder.FindIndex(button => button.gameObject == input.currentSelectedGameObject); // 현재 선택된 방 조작의 순번
            for (var visited = 0; visited < roomFocusOrder.Count; visited++) // 최대 한 번의 전체 순환
            {
                index = (index + offset + roomFocusOrder.Count) % roomFocusOrder.Count; // 앞뒤 끝에서 계속되는 이동
                var next = roomFocusOrder[index]; // 해당 순번의 버튼
                if (next.isActiveAndEnabled && next.IsInteractable()) // 숨겨지거나 잠긴 조작 제외
                {
                    input.SetSelectedGameObject(next.gameObject); // 다음 소품의 키보드 포커스
                    return; // 한 번의 탭에 한 소품 이동
                }
            }
        }

        private void RefreshRoomObjectHint() // 포인터나 키보드의 방 행동 도움말
        {
            var selected = RoomInteractionTarget(roomHoveredObject) ?? RoomInteractionTarget(EventSystem.current?.currentSelectedGameObject); // 마우스 안내 우선 및 사용 가능한 키보드 초점
            roomObjectHint.text = selected != null ? roomObjectHints[selected.gameObject]() : "소품을 가리키거나 Tab으로 선택"; // 소품 이름과 소요 시간 또는 기본 조작 안내
        }

        private void OpenRoomDoor(Button source) => OpenOutingList(source); // 방의 문으로 방문할 장소 목록 열기

        private void OpenRoomDesk(Button source) // 방 책상에서 통계와 거래 일지 열기
        {
            OpenRoomPanel(source, "책상", () => $"체결 거래 {account.TradeHistory.Count:N0}건\n누적 실현 손익 {SignedWon(account.RealizedProfit)}", "거래 일지", () => OpenRoomTradeHistory(source)); // 실제 계좌의 체결과 손익 표시
        }

        private void OpenRoomTradeHistory(Button source) // 책상에서 투자 창의 기존 체결 내역 재사용
        {
            CloseRoomPanel(); // 방의 대화창 닫기
            ShowRoom(false, source); // 이전 책상 위치를 보존하면서 투자 창 열기
            ShowAccountView(true); // 거래 일지를 현재 메뉴로 선택
        }

        private void OpenRoomWindow(Button source) => OpenRoomPanel(source, "창문", () => $"{campaign.TradingDay}거래일 · {TimeText(campaign.TimeOfDay)} · {PhaseText(campaign.Phase)}"); // 현재 날짜와 시간대 표시

    }
}
