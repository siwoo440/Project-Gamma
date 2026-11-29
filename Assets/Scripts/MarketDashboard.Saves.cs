using System.Collections.Generic; // 저장 메뉴 버튼의 키보드 조작 순서
using UnityEngine; // 화면 중앙과 버튼 배치 및 안내 시간
using UnityEngine.EventSystems; // 열기 전후의 조작 초점 복구
using UnityEngine.InputSystem; // 빠른 저장 및 불러오기 단축키
using UnityEngine.UI; // 저장 슬롯 사용 여부와 상태 문구

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 인게임 저장 메뉴와 캠페인 다시 연결
    {
        private readonly List<Button> saveNavigationButtons = new List<Button>(); // 저장창 내부에서만 순환하는 조작 목록
        private readonly List<Button> activeSaveButtons = new List<Button>(); // 현재 사용 가능한 버튼 목록
        private RectTransform saveOverlay; // 게임 화면 위에 표시하는 저장 메뉴
        private RectTransform roomSaveLayer; // 장소의 팝업보다 위에 표시할 방 저장 진입
        private Button saveCloseButton; // 저장 없이 기존 화면으로 복귀하는 조작
        private Button autoLoadButton; // 가장 최근 자동 저장을 읽는 조작
        private Button demoContinueButton; // 본편에서 원본 데모 마감을 읽는 조작
        private Button[] manualLoadButtons; // 세 수동 슬롯의 불러오기 버튼
        private Text[] manualSlotStatuses; // 수동 슬롯마다 저장 파일이 있는지 표시
        private Button[] monthLoadButtons; // 현재 실행의 최대 열두 월초 복원 조작
        private Text saveMenuMessage; // 메뉴에서 보이는 최신 저장/로드 결과
        private Text saveToast; // 단축키 또는 메뉴 실행 뒤 잠시 표시할 결과 안내
        private GameObject saveReturnFocus; // 창을 열기 전 선택했던 조작 대상
        private float saveToastEnds; // 확인 문구를 유지할 실제 시간

        private void BuildSaveInterface(RectTransform full) // 방과 투자 창의 저장 진입 및 공유 메뉴 구성
        {
            if (roomFrame != null) // 방이 구성된 플레이 화면 확인
            {
                roomSaveLayer = Block(full, "Room save entry", 0, 0, roomFrame.sizeDelta.x, roomFrame.sizeDelta.y, Color.clear).rectTransform; // 위치 팝업이 가릴 수 없는 방 상단 조작 영역
                roomSaveLayer.anchorMin = roomFrame.anchorMin; // 플레이어 방과 같은 앵커 좌표
                roomSaveLayer.anchorMax = roomFrame.anchorMax; // 기준 해상도가 바뀌어도 방과 같은 영역 유지
                roomSaveLayer.pivot = roomFrame.pivot; // 방 화면과 같은 정렬 기준
                roomSaveLayer.anchoredPosition = roomFrame.anchoredPosition; // 방과 외출 화면에 공통인 저장 버튼 기준점
                OrderButton(roomSaveLayer, "Open room saves", "저장", 1308, 704, 118, 42, ActiveRow, OpenSaveMenu); // 방의 상태바에서 채무와 생활 조작을 가리지 않는 저장 진입
                RefreshSaveEntry(); // 현재 활성 화면에 맞춘 방 저장 진입 표시
            }
            var investmentSave = OrderButton(investmentWindow, "Open investment saves", "저장", 0, 0, 102, 36, Row, OpenSaveMenu); // 투자 창 제목 줄의 저장 진입
            var investmentSaveRect = (RectTransform)investmentSave.transform; // 창 크기에 맞출 저장 버튼 위치
            investmentSaveRect.anchorMin = Vector2.one; // 투자 창 위쪽 오른쪽 앵커
            investmentSaveRect.anchorMax = Vector2.one; // 창 크기 변경 시 오른쪽 기준 유지
            investmentSaveRect.pivot = Vector2.one; // 저장 버튼의 오른쪽 위를 위치 기준으로 사용
            investmentSaveRect.anchoredPosition = new Vector2(-BrowserButtonWidth * (roomMonitor == null ? 1f : 2f) - 10f, -6f); // 최대화와 닫기 버튼의 왼쪽 여백

            var shield = Block(full, "Save menu overlay", 0, 0, 0, 0, new Color32(5, 10, 18, 226)); // 전체 화면의 저장 메뉴와 클릭 차단 배경
            shield.raycastTarget = true; // 메뉴 뒤의 게임 화면 직접 조작 차단
            saveOverlay = shield.rectTransform; // 공통 저장 화면의 표시 대상
            saveOverlay.anchorMin = Vector2.zero; // 차단 배경의 왼쪽 아래 고정
            saveOverlay.anchorMax = Vector2.one; // 화면 오른쪽 위까지 클릭 보호
            saveOverlay.offsetMin = Vector2.zero; // 하단과 왼쪽 영역의 여백 제거
            saveOverlay.offsetMax = Vector2.zero; // 상단과 오른쪽 영역의 여백 제거
            var panel = Block(saveOverlay, "Save menu panel", 0, 0, 930, 595, Panel).rectTransform; // 화면 중앙에 배치할 저장 슬롯 패널
            panel.anchorMin = new Vector2(0.5f, 0.5f); // 화면 중앙의 최소 앵커
            panel.anchorMax = panel.anchorMin; // 화면 중앙의 최대 앵커
            panel.pivot = panel.anchorMin; // 창 크기가 바뀌어도 가운데 기준 유지
            panel.anchoredPosition = Vector2.zero; // 전체 화면의 가운데 배치
            Label(panel, "Save title", "저장 및 불러오기", 30, 24, 655, 58, 34, Foreground, bold: true); // 현재 게임의 저장 메뉴 제목
            saveCloseButton = SaveMenuButton(panel, "Close saves", "닫기", 786, 30, 112, 44, Row, CloseSaveMenu); // 이전 위치로 돌아가는 메뉴 조작
            BindLocaleKey(Label(panel, "Quicksave shortcut", "F5 빠른 저장  ·  F9 빠른 불러오기  ·  수동 슬롯 1", 30, 85, 850, 36, 18, Muted), "ui.save.quick_keys"); // 같은 슬롯을 쓰는 두 빠른 단축키 설명의 언어 키
            Block(panel, "Save menu divider", 30, 134, 868, 1, Border); // 제목·단축키와 슬롯 조작 구분
            BuildManualSaveSlots(panel); // 세 수동 슬롯과 자동 슬롯 조작 구성
            BuildMonthSaveSlots(panel); // 이 캠페인에서 선택할 월초 진행 구성
            if (!MarketSession.IsDemoBuild) // 본편 저장 메뉴에만 인계 조작 표시
            {
                demoContinueButton = SaveMenuButton(panel, "Continue demo", "데모 이어하기", 480, 457, 408, 46, ActiveRow, ContinueDemo); // 완료한 데모 마감 불러오기
            }
            saveMenuMessage = Label(panel, "Save operation result", "", 30, 517, 868, 48, 20, Foreground); // 파일 처리 성공과 실패 안내
            saveOverlay.gameObject.SetActive(false); // 초기 플레이 화면에서 저장 메뉴 숨김

            var toast = Block(full, "Save action toast", 0, 0, 540, 44, RoomBar).rectTransform; // 단축키 결과를 읽을 작은 알림 배경
            toast.anchorMin = new Vector2(0.5f, 0f); // 화면 아래쪽의 가로 가운데 위치
            toast.anchorMax = toast.anchorMin; // 해상도 변경에도 아래쪽 가운데 유지
            toast.pivot = new Vector2(0.5f, 0f); // 알림의 중앙 아래 지점 기준
            toast.anchoredPosition = new Vector2(0f, 88f); // 아래 상태바 위의 알림 위치
            saveToast = Label(toast, "Save notice", "", 15, 0, 510, 44, 18, Foreground, TextAnchor.MiddleCenter); // 일시 표시할 저장 상태 안내
            toast.gameObject.SetActive(false); // 작업 결과가 있을 때만 알림 확인
            if (MarketSession.IsDemoBuild) // 데모에서만 마감 화면을 생성
            {
                BuildDemoLimit(full); // 체험 마감 안내와 제한된 조작 준비
            }
        }

        private void BuildManualSaveSlots(RectTransform panel) // 수동 세 슬롯과 자동 한 슬롯 구성
        {
            Label(panel, "Manual slot heading", "수동 저장", 30, 150, 406, 43, 24, Foreground, bold: true); // 사용자가 덮어쓸 수 있는 슬롯 제목
            manualLoadButtons = new Button[MarketSession.ManualSaveSlots]; // 저장 여부를 반영할 불러오기 버튼 배열
            manualSlotStatuses = new Text[MarketSession.ManualSaveSlots]; // 각 파일의 존재 여부 표기 배열
            for (var index = 0; index < manualLoadButtons.Length; index++) // 설정된 수동 슬롯 구성
            {
                var slot = CampaignSaveSlot.Manual(index + 1); // 실제 파일을 가리킬 현재 수동 슬롯
                var row = Block(panel, $"Manual save {index + 1}", 30, 202 + index * 68, 420, 59, Row).rectTransform; // 슬롯 이름과 조작의 가로 행
                BindLocaleKey(Label(row, "Manual slot number", $"슬롯 {index + 1}", 13, 0, 72, 59, 18, Foreground, bold: true), "ui.save.slot_name", ("slot", index + 1)); // 실제 슬롯 번호가 포함된 한영 표시
                manualSlotStatuses[index] = Label(row, "Manual slot state", "", 94, 0, 104, 59, 16, Muted); // 현재 세이브 존재 상태
                SaveMenuButton(row, "Write manual", "저장", 202, 10, 80, 39, ActiveRow, () => SaveToSlot(slot)); // 현재 진행을 선택 슬롯에 저장
                manualLoadButtons[index] = SaveMenuButton(row, "Read manual", "불러오기", 295, 10, 112, 39, ActiveRow, () => LoadFromSlot(slot)); // 해당 파일에 보관한 진행 복원
            }
            var automatic = Block(panel, "Automatic save", 30, 428, 420, 59, Row).rectTransform; // 가장 최근의 자동 진행을 가진 슬롯
            Label(automatic, "Automatic title", "자동 저장", 13, 0, 248, 59, 18, Foreground, bold: true); // 마감·취침·종료 때 갱신한 저장 표시
            autoLoadButton = SaveMenuButton(automatic, "Read automatic", "불러오기", 295, 10, 112, 39, ActiveRow, () => LoadFromSlot(CampaignSaveSlot.Automatic)); // 최신 자동 파일 불러오기
        }

        private void BuildMonthSaveSlots(RectTransform panel) // 진행한 캠페인의 월초 전용 파일 목록 구성
        {
            Label(panel, "Month slot heading", "현재 진행의 월초 저장", 480, 150, 417, 43, 24, Foreground, bold: true); // 현재 세션에서 선택할 월초 슬롯 제목
            monthLoadButtons = new Button[MarketSession.MonthSaveSlots]; // 최대 열두 달의 월별 불러오기 버튼
            for (var index = 0; index < monthLoadButtons.Length; index++) // 한 캠페인의 전체 월 번호에 조작 연결
            {
                var month = index + 1; // 개별 버튼에서 불러올 월 번호
                monthLoadButtons[index] = SaveMenuButton(panel, $"Read month {month}", $"{month}개월차", 480 + index % 3 * 140, 206 + index / 3 * 61, 124, 50, Row, () => LoadMonthSlot(month)); // 해당 월 개장 스냅샷으로 되돌리기
                BindLocaleKey(monthLoadButtons[index].GetComponentInChildren<Text>(true), "ui.save.month_name", ("month", month)); // 잠긴 슬롯에도 월 번호의 한영 제목 적용
            }
        }

        private Button SaveMenuButton(RectTransform parent, string name, string caption, float x, float y, float width, float height, Color color, System.Action click) // 슬롯 조작 만들기와 포커스 순서 등록
        {
            var button = OrderButton(parent, name, caption, x, y, width, height, color, click); // 기존 프로젝트와 같은 UI 버튼 생성
            saveNavigationButtons.Add(button); // 비활성 옵션을 건너뛸 키보드 탐색 순서에 등록
            return button; // 슬롯 존재와 상태에 따라 갱신할 버튼 반환
        }

        private void OpenSaveMenu() // 시장을 멈춘 채 수동·자동·월초 슬롯 창 열기
        {
            saveReturnFocus = EventSystem.current?.currentSelectedGameObject; // 메뉴를 닫았을 때 되돌릴 위치 기억
            if (demoLimitOverlay != null) // 데모 마감 화면에서 저장 메뉴를 열 수 있는지 확인
            {
                demoLimitOverlay.gameObject.SetActive(false); // 저장 메뉴 뒤의 마감 화면 입력과 배경 가리기 해제
            }
            saveOverlay.gameObject.SetActive(true); // 장소와 투자 화면 앞의 공통 저장 메뉴 표시
            saveToast.transform.parent.gameObject.SetActive(false); // 메뉴의 상태 표시와 중복되는 알림 숨김
            marketSession.SetSaveMenuPaused(true); // 슬롯을 살필 때 흐르는 시장 시간 정지
            RefreshSaveMenu(); // 파일 상태와 가능한 조작 최신화
            EventSystem.current?.SetSelectedGameObject(saveCloseButton.gameObject); // 처음에는 시간을 바꾸지 않는 닫기 선택
        }

        private void RefreshSaveEntry() // 현재 방 또는 투자의 저장 진입 버튼만 나타냄
        {
            if (roomSaveLayer != null && roomSaveLayer.gameObject.activeSelf != showingRoom) // 현재 방과 저장 버튼의 표시 상태 비교
            {
                roomSaveLayer.gameObject.SetActive(showingRoom); // 화면에 따라 저장 버튼을 하나만 표시
            }
        }

        private void CloseSaveMenu() => HideSaveMenu(restoreFocus: true); // 기존 방이나 투자 화면의 조작으로 복귀

        private void HideSaveMenu(bool restoreFocus) // 저장 메뉴를 닫고 프레임 시간 재개
        {
            if (saveOverlay == null) // 창보다 캔버스가 먼저 정리되는 Unity 종료 순서 확인
            {
                marketSession.SetSaveMenuPaused(false); // 저장 창이 없어도 진행 중인 시장의 정지 해제
                saveReturnFocus = null; // 삭제된 UI의 선택 참조 제거
                return; // 삭제된 캔버스에 접근하지 않고 종료
            }
            if (!saveOverlay.gameObject.activeSelf) // 빠른 조작에서 메뉴가 열려 있지 않은 경우 확인
            {
                return; // 기존 조작 선택과 시장 시간 유지
            }
            saveOverlay.gameObject.SetActive(false); // 위치 복원 이후 기존 게임 화면 표시
            marketSession.SetSaveMenuPaused(false); // 열린 시간 제외 뒤 다음 시장 프레임 재개
            var focus = restoreFocus && saveReturnFocus != null && saveReturnFocus.activeInHierarchy ? saveReturnFocus : null; // 복원이 가능한 경우에만 이전 포커스 사용
            EventSystem.current?.SetSelectedGameObject(focus); // 메뉴가 가로챘던 키보드 포커스 복구
            saveReturnFocus = null; // 이후 다른 메뉴 진입과 겹치지 않도록 정리
        }

        private void RefreshSaveMenu() // 실제 파일 상태에 맞춰 각 불러오기 버튼을 조정
        {
            for (var index = 0; index < manualLoadButtons.Length; index++) // 있는 파일만 불러오기 활성
            {
                var exists = marketSession.HasSave(CampaignSaveSlot.Manual(index + 1)); // 수동 슬롯의 원본 또는 백업 존재 확인
                manualSlotStatuses[index].text = exists ? "저장됨" : "비어 있음"; // 슬롯에 진행이 있는지 표시
                manualLoadButtons[index].interactable = exists; // 비어 있는 슬롯의 불러오기 요청 차단
            }
            autoLoadButton.interactable = marketSession.HasSave(CampaignSaveSlot.Automatic); // 마감 등의 자동 저장이 있는 경우에만 활성
            if (demoContinueButton != null) // 본편 저장 메뉴 여부 확인
            {
                demoContinueButton.gameObject.SetActive(marketSession.HasDemoHandoff); // 실제 데모 저장이 있는 경우에만 이어하기 표시
            }
            for (var index = 0; index < monthLoadButtons.Length; index++) // 현재까지 도달한 월의 스냅샷 확인
            {
                var month = index + 1; // 현재 스냅샷의 월 번호
                var button = monthLoadButtons[index]; // 확인할 월초 조작 참조
                button.gameObject.SetActive(month <= campaign.Month); // 현재 진행에 나오지 않은 미래 월 버튼 숨김
                button.interactable = marketSession.HasMonthSave(month); // 해당 월의 고유 파일을 읽을 수 있는지 확인
            }
            saveMenuMessage.text = marketSession.SaveMessage; // 가장 최근 파일 작업의 결과를 한 자리에서 표시
            RebuildSaveNavigation(); // 화면 밖이나 비활성 슬롯으로 초점이 빠지지 않도록 갱신
        }

        private void RebuildSaveNavigation() // 활성 슬롯과 닫기 버튼만 연결하는 키보드 조작 구성
        {
            activeSaveButtons.Clear(); // 이전 파일 상태의 선택 순서 초기화
            foreach (var button in saveNavigationButtons) // 고정된 메뉴 순서대로 실제로 조작 가능한 버튼 확인
            {
                if (button.gameObject.activeInHierarchy && button.IsInteractable()) // 나타나 있거나 선택할 수 있는 조작 확인
                {
                    activeSaveButtons.Add(button); // 허용된 키보드 선택 대상을 저장
                }
            }
            var count = activeSaveButtons.Count; // 닫기 버튼을 포함하는 조작 수
            for (var index = 0; index < count; index++) // 유효한 항목 사이에만 화살표 이동 연결
            {
                var previous = activeSaveButtons[(index + count - 1) % count]; // 닫기와 슬롯 사이의 이전 항목
                var next = activeSaveButtons[(index + 1) % count]; // 닫기와 슬롯 사이의 다음 항목
                activeSaveButtons[index].navigation = new Navigation // 게임 화면으로 나가지 않는 키보드 경로
                {
                    mode = Navigation.Mode.Explicit, // 활성 슬롯만 명시 선택
                    selectOnUp = previous, // 위로 이동할 조작
                    selectOnLeft = previous, // 왼쪽으로 이동할 조작
                    selectOnDown = next, // 아래로 이동할 조작
                    selectOnRight = next // 오른쪽으로 이동할 조작
                };
            }
        }

        private bool HandleSaveInput() // F5와 F9 및 저장 메뉴 내에서만 적용되는 단축키
        {
            if (saveToast.transform.parent.gameObject.activeSelf && Time.unscaledTime >= saveToastEnds) // 작업 안내의 표시 시간 확인
            {
                saveToast.transform.parent.gameObject.SetActive(false); // 시간이 지난 알림 배경 숨김
            }
            var keyboard = Keyboard.current; // 연결된 키보드의 빠른 저장과 메뉴 입력
            if (keyboard?.f5Key.wasPressedThisFrame == true) // 수동 슬롯 1의 빠른 저장 단축키
            {
                SaveToSlot(CampaignSaveSlot.Manual(1)); // 기존 수동과 동일한 경로로 파일 기록
                return true; // 같은 프레임의 게임 단축키 입력 차단
            }
            if (keyboard?.f9Key.wasPressedThisFrame == true) // 수동 슬롯 1의 빠른 불러오기 단축키
            {
                LoadFromSlot(CampaignSaveSlot.Manual(1)); // 저장 검증 이후에만 파일의 진행 적용
                return true; // 같은 프레임의 게임 단축키 입력 차단
            }
            if (!saveOverlay.gameObject.activeSelf) // 메뉴가 없는 일반 프레임 확인
            {
                return HandleDemoLimit(); // 체험 마감 이후 기존 방과 투자 입력 차단
            }
            if (keyboard?.escapeKey.wasPressedThisFrame == true) // 저장 메뉴를 닫는 이전 화면 입력
            {
                CloseSaveMenu(); // 시장을 재개하고 기존 화면으로 복귀
                return true; // 아래 화면의 닫기 조작 중복 방지
            }
            var input = EventSystem.current; // 저장 메뉴의 선택 대상 관리자
            var selected = input?.currentSelectedGameObject?.GetComponent<Button>(); // 실제 현재 선택한 메뉴 버튼
            var index = activeSaveButtons.IndexOf(selected); // 저장 메뉴 내에서 현재 선택 위치 검사
            if (index < 0) // 활성 메뉴 옵션의 포커스를 잃은 상태 확인
            {
                input?.SetSelectedGameObject(saveCloseButton.gameObject); // 조작 가능한 닫기 버튼으로 초점 다시 연결
            }
            else if (keyboard?.tabKey.wasPressedThisFrame == true) // 활성 슬롯 사이의 탭 이동 확인
            {
                var direction = keyboard.shiftKey.isPressed ? -1 : 1; // 역순과 정순의 키보드 이동 방향
                var count = activeSaveButtons.Count; // 현재 상태에서 이동 가능한 메뉴 옵션 개수
                input.SetSelectedGameObject(activeSaveButtons[(index + direction + count) % count].gameObject); // 활성화된 다음 버튼 선택
            }
            return true; // 메뉴 뒤의 시장·방 단축키 제한
        }

        private void SaveToSlot(CampaignSaveSlot slot) // 빠른 저장과 메뉴의 수동 저장 처리
        {
            PlayEffectIf(marketSession.TrySave(slot), "save_done"); // 수동 저장 파일의 실제 쓰기 완료음
            PresentSaveMessage(); // 화면에서 파일 처리 결과 확인
        }

        private void LoadFromSlot(CampaignSaveSlot slot) // 자동과 수동 저장의 공통 복원
        {
            marketSession.TryLoad(slot); // 유효한 파일만 현재 캠페인 대신 채택
            PresentSaveMessage(); // 복구되었거나 실패한 결과 표시
        }

        private void LoadMonthSlot(int month) // 현재 진행의 월초 전용 슬롯 복원
        {
            marketSession.TryLoadMonth(month); // 현재 실행의 월초 세이브만 불러오기
            PresentSaveMessage(); // 저장 파일의 읽기 결과 표시
        }

        private void ContinueDemo() // 본편에서 데모 마감 원본 읽기
        {
            marketSession.TryContinueDemo(); // 호환 저장 검증 뒤에만 현재 캠페인 교체
            PresentSaveMessage(); // 현재 진행이 바뀌었는지 결과 안내
        }

        private void PresentSaveMessage() // 메뉴 또는 플레이 화면에서 작업 처리 결과 표시
        {
            if (saveOverlay.gameObject.activeSelf) // 저장과 불러오기 메뉴가 유지되는 경우 확인
            {
                RefreshSaveMenu(); // 목록 안의 작업 결과와 슬롯 상태 최신화
                return; // 메뉴 위에 중복 알림 표시 생략
            }
            saveToast.text = marketSession.SaveMessage; // 빠른 조작과 성공한 불러오기에 대한 결과 전달
            saveToast.transform.parent.gameObject.SetActive(true); // 잠시 보이는 상태 알림으로 표시
            saveToastEnds = Time.unscaledTime + 3f; // 메뉴 프레임에서도 남는 알림 만료 시각 지정
        }

        private void OnCampaignReplaced(TradingCampaign replacement) // 게임을 다시 읽은 뒤 모든 화면을 새 상태에 연결
        {
            campaign.Changed -= Refresh; // 이전 진행의 화면 갱신 연결 제거
            HideSaveMenu(restoreFocus: false); // 현재 화면의 모달 우선권과 일시정지 해제
            ClearTransientSaveViews(); // 이전 진행에서 열린 보고서와 상호작용 상태 닫기
            campaign = replacement; // 독립적으로 복원된 새 도메인 적용
            engine = replacement.Engine; // 복원된 시세와 뉴스의 시장 엔진으로 연결
            account = replacement.Account; // 복원된 자산과 주문의 계좌로 연결
            selectedIndex = 0; // 등급이 더 낮은 저장에서도 항상 해금된 종목 선택
            showingSettlement = false; // 복원한 진행의 차트와 정산 표시 상태 초기화
            resultAnnounced = false; // 이미 끝난 세이브에서도 결산 안내가 표시되도록 설정
            orderQuantity.DeactivateInputField(); // 새 진행에서 이전 주문 입력의 키보드 상태 해제
            orderQuantity.SetTextWithoutNotify("1"); // 아직 제출하지 않은 이전 진행의 수량 초기화
            orderSide = OrderSide.Buy; // 새 타임라인에서 기본 주문 방향 선택
            ResetUnlockedOrderDraftForRestore(); // 추가로 해금된 주문 입력의 이전 값 초기화
            ResetOrderIntent(); // 수정 전 캠페인의 주문 입력과 확인 의도 제거
            campaign.Changed += Refresh; // 현재 진행의 실시간 화면 갱신만 구독
            Refresh(); // 복원한 방, 외출 위치, 거래 정보로 기존 UI를 다시 그림
            if (showingRoom && campaign.IsAwayFromRoom) // 불러온 진행의 실제 방문 장소 확인
            {
                FocusOutings(); // 방문 장소의 귀가 버튼에 키보드 선택 연결
            }
            else if (showingRoom) // 방을 표시할 실제 씬 확인
            {
                FocusRoomEntry(); // 방에서 처음 사용할 키보드 위치 복구
            }
            else // 방 프리팹이 없는 투자 전용 씬 확인
            {
                EventSystem.current?.SetSelectedGameObject(stockRows[selectedIndex].gameObject); // 첫 종목으로 키보드 선택 설정
            }
        }

        private void ClearTransientSaveViews() // 이전 캠페인의 열린 화면과 포커스 정리
        {
            CloseItemShopForRestore(); // 생활 아이템이 추가된 씬에서 열린 상점 닫기
            if (showingDebtRepayment) // 은행과 온라인 금융 화면이 열린 상태 확인
            {
                CloseDebtRepayment(); // 이전 계좌의 금융 입력 패널 제거
            }
            if (roomPanel != null && roomPanel.gameObject.activeSelf) // 우편이나 방 행동 세부 화면 확인
            {
                CloseRoomPanel(); // 예전 진행을 참조한 행동 및 도움말 정리
            }
            if (outingsOverlay != null && outingsOverlay.gameObject.activeSelf) // 이전 외출 목록 또는 장소 화면 확인
            {
                SetOutingsVisible(false); // 선택한 저장 파일의 장소를 새로 표시할 준비
            }
            if (roomFrame != null && !showingRoom) // 투자 창을 보고 있는 채로 저장을 읽었는지 확인
            {
                ShowRoom(true); // 복원될 외출과 방 위치의 공통 화면을 먼저 준비
                return; // 투자 창이 닫히며 다른 투자 창 조작도 정리됨
            }
            if (showingReservationList) // 이전 투자 예약 내역 남음 확인
            {
                CloseReservationList(); // 예약 목록의 입력과 일시 차단 제거
            }
            if (showingAccount) // 이전 포트폴리오나 체결 내역 보고서 확인
            {
                CloseAccountView(); // 조회 화면의 포커스와 배경 조작 복구
            }
            if (showingNewsDetail) // 마지막 투자 화면의 뉴스 독립 대화창 확인
            {
                CloseNewsDetail(); // 불러온 뉴스 일정에 맞춰 이전 상세 화면 제거
            }
        }

        partial void CloseItemShopForRestore(); // Day28 상점 화면 연결 시 이전 패널을 닫는 선택적 동작
        partial void ResetUnlockedOrderDraftForRestore(); // Day29 등급별 주문 입력의 선택적 초기화
    }
}
