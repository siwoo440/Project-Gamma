using UnityEngine; // 외출 화면 위치와 색상
using UnityEngine.EventSystems; // 외출 화면의 선택과 키보드 포커스
using UnityEngine.InputSystem; // 장소 목록 취소 단축키
using UnityEngine.UI; // 장소 카드와 상호작용 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 방에서 이어지는 외출 화면
    {
        private RectTransform outingsOverlay; // 방 배경의 입력을 가리는 외출 화면
        private GameObject outingList; // 출발 전 목적지 목록
        private GameObject outingVisit; // 장소에 도착한 뒤의 화면
        private Button outingClose; // 시간 소모 없이 목록을 닫는 버튼
        private Button outingReturn; // 체류를 마치고 귀가하는 버튼
        private Button outingBanking; // 은행에 도착한 방문자의 금융 업무 진입 버튼
        private CanvasGroup outingControlsInput; // 금융 업무가 열리는 동안 차단할 외출 조작
        private Button outingSource; // 목록 진입 전에 선택한 방 오브젝트
        private Button[] outingButtons; // 네 장소의 출발 버튼
        private Text[] outingPreviews; // 장소마다 달라지는 예상 귀가와 장중 영향
        private Text outingPlaceName; // 현재 방문 장소 이름
        private Text outingPlaceStatus; // 현재 방문 장소와 예상 귀가 안내

        private void BuildOutings() // 방문을 고르고 돌아올 수 있는 방 위 외출 화면 구성
        {
            var blocker = Block(roomFrame, "Outings overlay", 0, 78, 1440, 674, new Color32(6, 11, 19, 220)); // 상하단 상태바를 살린 방 입력 차단막
            blocker.raycastTarget = true; // 뒤쪽 방 오브젝트 클릭 차단
            outingsOverlay = blocker.rectTransform; // 외출 목록과 방문 화면의 공통 영역
            outingControlsInput = blocker.gameObject.AddComponent<CanvasGroup>(); // 외출 화면 키보드와 포인터 범위
            outingList = BuildOutingList().gameObject; // 방문 전 목록 구성
            outingVisit = BuildOutingVisit().gameObject; // 도착 후 귀가 화면 구성
            outingVisit.SetActive(false); // 최초에는 도착 후 화면 숨김
            outingsOverlay.gameObject.SetActive(false); // 방에서 문을 열기 전까지 목록 숨김
        }

        private RectTransform BuildOutingList() // 네 장소의 운영 시간과 방문 예정 시각 구성
        {
            var panel = Block(outingsOverlay, "Outing places", 253, 68, 934, 538, Panel).rectTransform; // 장소 정보를 펼친 중앙 패널
            Label(panel, "Outings title", "외출", 28, 17, 600, 48, 31, Foreground, bold: true); // 방문할 장소 목록 제목
            outingClose = OrderButton(panel, "Close outings", "방으로", 775, 21, 130, 40, Row, () => SetOutingsVisible(false)); // 출발 전 시간 소모 없는 방 복귀
            Label(panel, "Outing duration headers", "장소 · 영업시간 · 왕복 및 체류", 43, 72, 532, 28, 15, Muted); // 장소별 고정 정보 제목
            Label(panel, "Outing estimate header", "지금 출발할 때", 565, 72, 320, 28, 15, Muted); // 실시간 일정 정보 제목
            var places = OutingCatalog.Places; // 기획서 기준 장소와 영업시간
            outingButtons = new Button[places.Count]; // 장소 순서에 맞춘 출발 버튼 저장소
            outingPreviews = new Text[places.Count]; // 시각 변경 때 갱신할 예정 안내 저장소
            for (var index = 0; index < places.Count; index++) // 방문 장소의 고정 정보 구성
            {
                var place = places[index]; // 현재 줄에 표시할 방문 장소
                var row = Block(panel, place.Name + " outing row", 28, 104 + index * 96, 877, 86, Row).rectTransform; // 장소 정보와 선택 버튼 영역
                Label(row, "Outing place name", place.Name, 16, 9, 142, 32, 23, Foreground, bold: true); // 행 왼쪽의 장소 이름
                var schedule = place.IsOpenAllDay ? "24시간 영업" : $"{OutingClockText(place.OpeningMinute)}~{OutingClockText(place.ClosingMinute)}"; // 장소마다 정해진 영업시간
                var scheduleLabel = Label(row, "Outing schedule", $"{schedule}  ·  총 {place.PlannedMinutes}분", 16, 44, 342, 30, 18, Muted); // 오전과 오후에 필요한 영업시간과 왕복 합계
                if (place.IsOpenAllDay) // 숫자 시간과 달리 별도 영업 표현이 필요한 장소
                {
                    BindLocaleKey(scheduleLabel, "ui.outing.total_minutes_open_all_day", ("minutes", place.PlannedMinutes)); // 24시간 영업과 이동 시간의 한영 문구
                }
                else // 개점과 폐점 시간을 숫자로 표시하는 장소
                {
                    BindLocaleKey(scheduleLabel, "ui.outing.total_minutes", ("hours", schedule), ("minutes", place.PlannedMinutes)); // 실제 숫자 시각의 원문과 영문 서식 연결
                }
                outingPreviews[index] = Label(row, "Outing estimate", "", 304, 9, 427, 68, 18, Foreground); // 예상 귀가와 거래 영향 또는 출발 제한 이유
                outingButtons[index] = OrderButton(row, "Depart for " + place.Id, "출발", 752, 21, 106, 44, ActiveRow, () => DepartForOuting(place.Id)); // 같은 장소 기준으로 출발 요청
            }
            return panel; // 장소 목록 화면 참조
        }

        private RectTransform BuildOutingVisit() // 현재 장소와 귀가 조작 구성
        {
            var panel = Block(outingsOverlay, "Outing visit", 386, 178, 668, 318, Panel).rectTransform; // 외출 중 화면의 중앙 영역
            outingPlaceName = Label(panel, "Current outing place", "", 30, 22, 608, 61, 34, Foreground, bold: true); // 도착한 장소 이름
            outingPlaceStatus = Label(panel, "Current outing schedule", "", 30, 89, 608, 137, 22, Muted); // 체류와 귀가 시간 안내
            outingBanking = OrderButton(panel, "Bank counter", "금융 업무", 240, 240, 188, 48, Row, () => OpenBanking(BankingChannel.Bank, outingBanking)); // 영업 중 실제 은행 창구로 이동
            BuildOutingShop(panel); // 장소별 상점과 설치형 스마트폰의 진입 조작
            outingReturn = OrderButton(panel, "Return to room", "귀가", 450, 240, 188, 48, ActiveRow, () => marketSession.RunRoomAction(campaign.TryReturnFromOuting)); // 남은 체류와 돌아가는 이동 진행
            return panel; // 방문 화면 참조
        }

        private void OpenOutingList(Button source) // 방의 문에서 목적지 목록 열기
        {
            if (!showingRoom || campaign.IsComplete || campaign.IsAwayFromRoom) // 방에 있고 새 외출이 가능한지 확인
            {
                return; // 현재 화면과 게임 시각 유지
            }
            outingSource = source; // 목록을 닫을 때 돌아갈 방문 버튼 저장
            roomHoveredObject = null; // 목록 뒤의 방 소품 포인터 상태 초기화
            SetOutingsVisible(true); // 방 입력을 가리고 목록 활성화
            RefreshOutings(); // 최신 영업시간과 장중 겹침 표시
            EventSystem.current?.SetSelectedGameObject(outingClose.gameObject); // 시간 소모 없는 선택에 첫 키보드 포커스 배치
        }

        private void DepartForOuting(OutingPlace place) // 선택한 장소에 실제로 출발
        {
            marketSession.RunRoomAction(() => campaign.TryStartOuting(place)); // 영업시간을 재검사하고 이동 뒤 프레임 기준 갱신
            RefreshOutings(); // 목적지 도착 또는 출발 제한 사유 표시
            FocusOutings(); // 장소 화면의 귀가 버튼으로 키보드 포커스 이동
        }

        private void SetOutingsVisible(bool visible) // 목록 및 방문 화면과 방 조작 전환
        {
            outingsOverlay.gameObject.SetActive(visible); // 외출 화면의 표시 상태 반영
            var roomAvailable = showingRoom && !visible && !roomPanel.gameObject.activeSelf && !showingDebtRepayment; // 다른 화면이 방을 가리는지 확인
            roomControlsInput.interactable = roomAvailable; // 방 오브젝트의 키보드 입력 전환
            roomControlsInput.blocksRaycasts = roomAvailable; // 뒤쪽 방 버튼의 포인터 입력 전환
            EventSystem.current?.SetSelectedGameObject(visible ? null : (outingSource ?? roomDoor)?.gameObject); // 외출 포커스 초기화와 방 버튼 복원
            if (!visible) // 방으로 돌아가는 전환 확인
            {
                outingVisit.SetActive(false); // 다음에 열릴 목적지 목록의 초기 표시 상태
                outingSource = null; // 다음 외출 전의 호출자 정보 초기화
            }
        }

        private bool TryHandleOutingInput() // 방에서 열려 있는 외출 화면의 키보드 입력 처리
        {
            if (outingsOverlay == null || !outingsOverlay.gameObject.activeSelf) // 외출 화면 표시 여부 확인
            {
                return false; // 방과 다른 화면의 입력 사용
            }
            var keyboard = Keyboard.current; // 현재 연결된 키보드
            if (!campaign.IsAwayFromRoom && keyboard?.escapeKey.wasPressedThisFrame == true) // 출발 전 목록 취소 단축키 확인
            {
                SetOutingsVisible(false); // 방 입력 복원과 목록 닫기
            }
            else // 목록 탐색 또는 장소 도착 상태 확인
            {
                FocusOutings(); // 가려진 방 버튼으로 이동한 포커스 회수
                if (!campaign.IsAwayFromRoom && keyboard?.tabKey.wasPressedThisFrame == true) // 출발 전에 탭으로 장소 이동 가능 여부 확인
                {
                    MoveOutingFocus(keyboard.shiftKey.isPressed ? -1 : 1); // 쉬프트 입력에 따른 탐색 방향
                }
            }
            return true; // 외출 화면 뒤쪽의 방 입력 차단
        }

        private void FocusOutings() // 열려 있는 외출 화면의 조작 위치 유지
        {
            var input = EventSystem.current; // 현재 UI 선택 관리자
            if (input == null || !outingsOverlay.gameObject.activeInHierarchy) // 선택을 지정할 수 있는 상태 확인
            {
                return; // 닫힌 화면 또는 비활성 입력 유지
            }
            var selected = input.currentSelectedGameObject?.GetComponent<Selectable>(); // 방이나 외출 화면에서 선택한 대상
            if (selected != null && selected.gameObject.activeInHierarchy && selected.IsInteractable() && selected.transform.IsChildOf(outingsOverlay)) // 유효한 외출 선택 대상인지 확인
            {
                return; // 사용자가 선택한 위치 유지
            }
            if (outingVisit.activeSelf) // 장소에 도착해 방문 화면을 보는지 확인
            {
                input.SetSelectedGameObject(outingReturn.gameObject); // 귀가 버튼에 키보드 선택 연결
                return; // 장소 목록에서 새 선택 생략
            }
            foreach (var button in outingButtons) // 아직 출발할 수 있는 첫 장소 찾기
            {
                if (button.interactable) // 출발 가능한 장소 확인
                {
                    input.SetSelectedGameObject(button.gameObject); // 실제로 선택할 수 있는 장소에 포커스 배치
                    return; // 첫 장소 선택 완료
                }
            }
            input.SetSelectedGameObject(outingClose.gameObject); // 갈 수 있는 장소가 없을 때 방 복귀로 이동
        }

        private void MoveOutingFocus(int direction) // 장소와 방 복귀 사이의 키보드 탭 이동
        {
            var input = EventSystem.current; // 외출 화면의 현재 키보드 선택 관리자
            if (input == null) // 사용 가능한 입력 관리자 검사
            {
                return; // 포커스 변경 생략
            }
            var selected = input.currentSelectedGameObject; // 현재 선택한 버튼 오브젝트
            var index = System.Array.FindIndex(outingButtons, button => button.gameObject == selected) + 1; // 방 복귀 버튼을 포함한 현재 선택 번호
            var count = outingButtons.Length + 1; // 장소와 방 복귀를 합친 버튼 개수
            for (var visited = 0; visited < count; visited++) // 최대 한 바퀴의 버튼 순회
            {
                index = (index + direction + count) % count; // 시작점과 끝점을 잇는 다음 번호
                var button = index == 0 ? outingClose : outingButtons[index - 1]; // 번호에 해당하는 조작 버튼
                if (button.interactable) // 방문 가능한 장소 또는 방 복귀 선택 확인
                {
                    input.SetSelectedGameObject(button.gameObject); // 키보드 포커스 이동
                    return; // 한 번의 탭 이동 완료
                }
            }
        }

        private void RefreshOutings() // 시계와 현재 위치에 맞춰 외출 화면 갱신
        {
            if (outingsOverlay == null || !showingRoom) // 방 화면과 외출 UI 구성 확인
            {
                return; // 방 밖의 화면이나 도중 생성 상태 유지
            }
            if (campaign.CurrentOuting is OutingPlan visit) // 장소에 도착한 상태 확인
            {
                if (!outingsOverlay.gameObject.activeSelf) // 진행 중인 외출 화면 복원 여부 확인
                {
                    SetOutingsVisible(true); // 방 입력을 제한하고 방문 화면 표시
                }
                outingList.SetActive(false); // 목적지 목록의 출발 조작 숨김
                outingVisit.SetActive(true); // 현재 방문 장소와 귀가 조작 표시
                outingPlaceName.text = visit.Place.Name; // 도착한 장소의 이름 표시
                outingBanking.gameObject.SetActive(visit.Place.Id == OutingPlace.Bank); // 은행의 방문 화면에만 창구 조작 표시
                outingBanking.interactable = campaign.CanUseBanking(BankingChannel.Bank); // 실제 은행의 영업 종료 시 업무 제한
                var currentMinute = (int)campaign.TimeOfDay.TotalMinutes; // 정규화한 현재 게임 시각
                var returnMinute = campaign.OutingReturnMinute.GetValueOrDefault(); // 현재 시각을 반영한 귀가 예정 시각
                var remaining = returnMinute - currentMinute; // 남은 체류와 이동의 합계
                var open = visit.Place.IsOpenAt(currentMinute) ? "영업 중" : "영업 종료"; // 실제 시각과 장소의 현재 영업 상태
                RefreshOutingShop(); // 영업 중인 장소의 판매와 장비 표시
                var market = campaign.Phase == TradingPhase.Trading && !campaign.CanUseMobileQuotes ? "\n" + MarketLocale.Literal("외출 중에는 주문할 수 없습니다.") : ""; // 스마트폰이 없을 때의 장중 주문 제한 안내 번역
                var returnText = OutingReturnText(returnMinute); // 현재 장소에서의 실제 귀가 계산 결과
                outingPlaceStatus.text = MarketLocale.Format("ui.outing.remaining", $"{open}\n{returnText} · {remaining}분 소요{market}", ("status", MarketLocale.Literal(open)), ("return", returnText), ("minutes", remaining), ("restriction", market)); // 같은 체류 시각에 맞춘 한영 장소 상태
                return; // 방문 중에는 외출 목록 갱신 생략
            }
            if (!outingsOverlay.gameObject.activeSelf) // 방이나 다른 패널이 표시 중인지 확인
            {
                return; // 열리지 않은 목록 갱신 생략
            }
            if (campaign.IsComplete || outingVisit.activeSelf && !campaign.IsAwayFromRoom) // 캠페인 종료 또는 방 귀가 확인
            {
                SetOutingsVisible(false); // 외출 화면을 닫고 방 조작 복원
                return; // 마감된 방문 일정 숨김
            }
            if (outingVisit.activeSelf) // 귀가 중 날짜 변경 알림인지 확인
            {
                return; // 이동 완료까지 방문 화면 유지
            }
            outingList.SetActive(true); // 출발 가능한 장소 목록 표시
            for (var index = 0; index < OutingCatalog.Places.Count; index++) // 게임 시각에 맞춘 전체 장소 검사
            {
                var plan = campaign.PreviewOuting(OutingCatalog.Places[index].Id); // 출발하는 경우의 방문 일정 조회
                outingButtons[index].interactable = plan.CanStart && !campaign.IsAwayFromRoom; // 영업시간과 외출 상태로 버튼 활성 결정
                outingPreviews[index].text = OutingPreviewText(plan); // 방을 비우는 장중 시간과 방문 제한 이유 표기
            }
        }

        private static string OutingPreviewText(OutingPlan plan) // 장소별 귀가와 장중 경과 요약
        {
            if (!plan.CanStart) // 출발 제한이 있는 장소인지 확인
            {
                return plan.Error switch // 영업시간이나 자정 경계의 제한 이유
                {
                    OutingError.ClosedAtArrival => MarketLocale.Format("ui.outing.closed_on_arrival", $"{OutingClockText(plan.ArrivalMinute)} 도착 시 영업시간 외", ("time", OutingClockText(plan.ArrivalMinute))), // 실제 도착 시간은 보존한 장소 제한 번역
                    OutingError.NotEnoughOpeningTime => "폐점 전 용무를 마칠 수 없음", // 남은 영업시간 부족 안내
                    OutingError.ArrivalAfterMidnight => "자정 전에 도착할 수 없음", // 자동 취침 전 도착 불가능 안내
                    _ => "출발할 수 없음" // 장소나 시각이 잘못된 경우의 기본 안내
                };
            }
            var market = plan.IncludesMarketClose ? MarketLocale.Format("ui.outing.trading_close", $"장중 {plan.TradingMinutesAway}분 · 장 마감 포함", ("minutes", plan.TradingMinutesAway)) : MarketLocale.Format("ui.outing.trading_time_cost", $"장중 {plan.TradingMinutesAway}분", ("minutes", plan.TradingMinutesAway)); // 동일한 장중 외출 시간이 포함된 한영 예상 정보
            return $"{OutingReturnText(plan.ReturnMinute)}\n{market}"; // 시작 전에 보이는 일정과 시장 영향
        }

        private static string OutingReturnText(int minute) => minute >= OutingCatalog.EndOfDayMinute ? MarketLocale.Text("ui.outing.midnight_sleep", "자정 자동 취침 · 다음 날 10:00 기상") : MarketLocale.Format("ui.outing.expected_return", $"예상 귀가 {OutingClockText(minute)}", ("time", OutingClockText(minute))); // 같은 귀가 시각과 늦잠 조건의 영어 표시

        private static string OutingClockText(int minute) => $"{minute / 60:D2}:{minute % 60:D2}"; // 24:00을 포함한 시각 표기
    }
}
