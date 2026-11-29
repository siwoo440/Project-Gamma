using System; // 주문 내역의 페이지 수 계산
using UnityEngine; // 예약 창의 배치와 클릭 차단막
using UnityEngine.EventSystems; // 내역 창을 열고 닫을 때 키보드 포커스
using UnityEngine.UI; // 대기 주문과 결과 표시

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자 창의 예약 주문 목록
    {
        private const int ReservationPageSize = 5; // 한 페이지에 보여 줄 주문 수
        private readonly Text[] reservationRows = new Text[ReservationPageSize]; // 주문 번호와 종목 및 수량
        private readonly Text[] reservationDetails = new Text[ReservationPageSize]; // 준비금·체결가의 표시
        private readonly Button[] reservationCancels = new Button[ReservationPageSize]; // 예약 한 건의 취소 버튼
        private readonly long[] reservationIds = new long[ReservationPageSize]; // 현재 페이지에서 취소할 고유 번호
        private Button reservationListButton; // 투자 창에서 예약 내역 열기
        private RectTransform reservationList; // 예약 내역의 차단막과 창 전체
        private Button reservationClose; // 예약 내역 닫기
        private Button previousReservationPage; // 이전 다섯 건 보기
        private Button nextReservationPage; // 다음 다섯 건 보기
        private Text reservationSummary; // 접수된 수와 예약 현금 합계
        private Text reservationEmpty; // 접수 또는 체결 이력이 없는 상태
        private Text reservationPageText; // 현재 페이지와 전체 페이지 수
        private Text reservationNotice; // 최근 선택한 주문 취소 결과
        private bool showingReservationList; // 예약 창이 표시된 상태
        private int reservationPage; // 영부터 시작하는 현재 페이지

        private void BuildReservationList(RectTransform frame) // 기존 투자 창 안에 예약 내역 배치
        {
            var shield = Block(frame, "Reserved orders overlay", 0, 0, frame.sizeDelta.x, frame.sizeDelta.y, new Color32(4, 9, 17, 182)); // 차트와 주문 입력을 가로막는 배경
            shield.raycastTarget = true; // 예약 내역 뒤 클릭 차단
            reservationList = shield.rectTransform; // 대기 목록의 전체 영역
            reservationList.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true; // 목록 창 자체에 버튼 입력 허용
            Block(reservationList, "Reserved orders border", 321, 122, 798, 566, Border); // 예약 창의 얇은 테두리
            var panel = Block(reservationList, "Reserved orders panel", 322, 123, 796, 564, Panel).rectTransform; // 예약 결과 창 본문
            Label(panel, "Reserved orders title", "예약·지정가 주문", 26, 15, 508, 42, 29, Foreground, bold: true); // 두 대기 주문의 공통 내역 제목
            reservationClose = OrderButton(panel, "Close reserved orders", "닫기", 650, 20, 120, 38, Row, CloseReservationList); // 내역에서 원래 주문으로 돌아가기
            reservationSummary = Label(panel, "Reserved orders summary", "", 26, 62, 744, 30, 18, Muted); // 대기, 개장 결과, 예약 현금 요약
            Block(panel, "Reserved orders divider", 26, 100, 744, 1, Border); // 요약과 각 주문 구분선
            reservationEmpty = Label(panel, "Reserved orders empty", "표시할 주문 내역이 없습니다.", 26, 126, 744, 274, 20, Muted, TextAnchor.MiddleCenter); // 해당 거래일의 빈 목록 안내
            for (var index = 0; index < ReservationPageSize; index++) // 목록의 고정 표시 영역 생성
            {
                var slot = index; // 취소 이벤트에 연결할 행 번호
                var row = Block(panel, $"Reservation row {index}", 26, 114 + index * 65, 744, 55, Row).rectTransform; // 대기 또는 시가 처리 결과 한 건
                reservationRows[index] = Label(row, $"Reservation item {index}", "", 15, 0, 350, 55, 17, Foreground, bold: true); // 주문 번호, 티커, 매매 방향과 수량
                reservationDetails[index] = Label(row, $"Reservation detail {index}", "", 365, 0, 254, 55, 16, Muted); // 준비금 또는 단가
                reservationCancels[index] = OrderButton(row, $"Cancel reservation {index}", "취소", 629, 9, 100, 37, Panel, () => CancelReservationAt(slot)); // 현재 행에 표시된 예약만 취소
            }
            reservationNotice = Label(panel, "Reserved orders notice", "", 26, 447, 744, 40, 16, Accent); // 접수 번호를 포함한 취소 알림
            previousReservationPage = OrderButton(panel, "Previous reservations", "이전", 226, 506, 104, 34, Row, () => ChangeReservationPage(-1)); // 이전 페이지로 이동
            nextReservationPage = OrderButton(panel, "Next reservations", "다음", 466, 506, 104, 34, Row, () => ChangeReservationPage(1)); // 다음 페이지로 이동
            reservationPageText = Label(panel, "Reserved orders page", "", 330, 506, 136, 34, 17, Muted, TextAnchor.MiddleCenter); // 페이지 번호와 전체 수
            reservationList.gameObject.SetActive(false); // 기본 투자 상태에서 내역 숨김
        }

        private void OpenReservationList() // 이전 개장 결과 또는 대기 주문 열기
        {
            reservationPage = 0; // 첫 페이지부터 표시
            reservationNotice.text = ""; // 지난 취소 알림 정리
            reservationList.SetAsLastSibling(); // 투자 창의 다른 패널 위에 표시
            SetReservationListVisible(true); // 목록 밖의 주문 입력 차단
            RefreshReservationList(); // 계좌의 최신 주문 목록 반영
            EventSystem.current?.SetSelectedGameObject(reservationClose.gameObject); // 키보드 닫기 버튼 선택
        }

        private void CloseReservationList() // 목록에서 일반 투자 화면으로 복귀
        {
            SetReservationListVisible(false); // 목록 영역과 입력 차단 해제
            EventSystem.current?.SetSelectedGameObject(reservationListButton.gameObject); // 목록 열기 버튼 선택 복구
        }

        private void SetReservationListVisible(bool show) // 예약 내역과 배경 상태 전환
        {
            showingReservationList = show; // 창 상태를 단축키와 계좌 갱신에 공유
            orderBackgroundInput.interactable = !show && !confirmingOrder; // 열린 대화창 아래의 버튼 차단
            reservationList.gameObject.SetActive(show); // 예약 내역의 실제 표시 상태
        }

        private void ChangeReservationPage(int offset) // 페이지 이동 버튼 처리
        {
            reservationPage += offset; // 눌린 방향의 페이지로 변경
            RefreshReservationList(); // 현재 주문 개수에 따라 위치 제한 후 표시
        }

        private void CancelReservationAt(int slot) // 대기 목록의 한 주문 취소
        {
            var id = reservationIds[slot]; // 클릭 당시 화면의 주문 번호
            if (!campaign.CancelReservedOrder(id)) // 아직 대기 주문인지 다시 검사
            {
                RefreshReservationList(); // 이미 체결된 행의 취소 조작 제거
                return; // 중복 반환 없이 결과 유지
            }
            PlayEffect("order_canceled"); // 실제 대기 주문이 성공적으로 취소됐음을 확인
            reservationNotice.text = $"#{id} 취소 · 확보한 자산을 반환했습니다."; // 선택한 대기 주문의 취소 결과
            EventSystem.current?.SetSelectedGameObject(reservationClose.gameObject); // 사라지는 취소 버튼 대신 닫기 선택
        }

        private void RefreshReservationList() // 대기 주문과 최근 개장 결과를 페이지에 맞춰 표시
        {
            var pending = account.ReservedOrders; // 아직 취소할 수 있는 예약
            var limits = account.LimitOrders; // 지금 취소할 수 있는 지정가 주문
            var fills = account.OpeningFills; // 시가에 처리된 최근 결과
            var pendingCount = pending.Count + limits.Count; // 취소 가능한 서로 다른 두 주문의 합계
            var total = pendingCount + fills.Count; // 목록의 전체 주문 수
            var pages = Math.Max(1, (total + ReservationPageSize - 1) / ReservationPageSize); // 빈 목록에도 첫 페이지를 사용
            reservationPage = Mathf.Clamp(reservationPage, 0, pages - 1); // 취소 후 사라진 페이지로부터 복귀
            reservationSummary.text = $"대기 {pendingCount:N0}건    최근 개장 {fills.Count:N0}건    확보 현금 {Won(account.ReservedCash)}"; // 두 주문이 확보한 준비금 표시
            reservationEmpty.enabled = total == 0; // 주문 내역이 없을 때만 안내
            reservationPageText.text = $"{reservationPage + 1} / {pages}"; // 페이지 상태
            previousReservationPage.interactable = reservationPage > 0; // 첫 페이지에서 뒤로 가기 차단
            nextReservationPage.interactable = reservationPage + 1 < pages; // 마지막 페이지에서 앞으로 가기 차단
            for (var slot = 0; slot < ReservationPageSize; slot++) // 현재 페이지의 다섯 표시 영역 순회
            {
                var index = reservationPage * ReservationPageSize + slot; // 대기 주문부터 시작하는 전체 목록 인덱스
                reservationRows[slot].transform.parent.gameObject.SetActive(index < total); // 현재 주문이 없는 행 숨김
                if (index >= total) // 표시할 주문이 없는 경우
                {
                    reservationIds[slot] = 0; // 숨긴 버튼의 이전 식별자 제거
                    continue; // 실제 주문이 있는 다음 슬롯만 갱신
                }
                var waiting = index < pendingCount; // 이미 개장에서 끝난 주문과 취소 가능한 대기 구분
                var order = index < pending.Count ? pending[index] : waiting ? limits[index - pending.Count] : fills[index - pendingCount].Order; // 시가 예약, 장중 지정가 또는 최근 시가 결과
                var side = order.Side == OrderSide.Buy ? "매수" : "매도"; // 주문 방향과 수량 표기
                reservationRows[slot].text = $"#{order.Id}  {engine.Quotes[order.StockIndex].Ticker}   {side} {order.Quantity:N0}주"; // 주문 번호와 대상
                reservationDetails[slot].text = waiting ? PendingReservationText(order) : OpeningResultText(fills[index - pendingCount].Result); // 자산 준비 또는 실제 결과 표시
                reservationIds[slot] = waiting ? order.Id : 0; // 대기 주문만 취소 버튼에 연결
                reservationCancels[slot].gameObject.SetActive(waiting); // 처리 완료 주문의 취소 방지
            }
        }

        private static string PendingReservationText(ReservedOrder order) // 지정가의 체결 조건 또는 예약한 자산 표시
        {
            if (order.LimitPrice > 0) // 장중에 가격 조건을 기다리는 주문 확인
            {
                return $"지정가 · {Won(order.LimitPrice)}"; // 장 종료 시까지 기다릴 가격 표시
            }
            return order.Side == OrderSide.Buy ? $"대기 · {Won(order.ReservedCash)} 확보" : $"대기 · {order.Quantity:N0}주 확보"; // 개장 전까지 확보한 현금 또는 주식
        }

        private static string OpeningResultText(MarketOrderPreview result) => result.Error == MarketOrderError.None ? $"체결 · {Won(result.UnitPrice)}/주" : "미체결 · 예약 반환"; // 개장 후 처리 결과
    }
}
