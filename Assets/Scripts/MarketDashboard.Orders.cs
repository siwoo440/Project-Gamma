using System; // 버튼 동작 콜백
using System.Globalization; // 정수 수량과 계좌 값의 표기
using UnityEngine; // 주문 영역 좌표와 색상
using UnityEngine.EventSystems; // 현재 수량 입력 선택 상태
using UnityEngine.UI; // 주문 입력창과 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장 화면의 주문 영역
    {
        private static readonly Color32 BuyButton = new Color32(21, 109, 83, 255); // 매수 실행 버튼색
        private static readonly Color32 SellButton = new Color32(155, 60, 73, 255); // 매도 실행 버튼색
        private MarketAccount account; // 플레이어의 현금과 종목별 보유 주식
        private OrderSide orderSide; // 현재 매수·매도 구분
        private bool confirmingOrder; // 현재 주문의 확인 단계
        private bool confirmingReservation; // 확인창을 열 때 확정한 주문 종류
        private bool confirmingLimit; // 확인창을 열 때 확정한 지정가 상태
        private int quantityEndFrame = -1; // 마지막 수량 입력 종료 프레임
        private string lastFill; // 마지막 체결 결과 문구
        private Text orderHeading; // 장 운영에 따른 시장가·예약 제목
        private Text orderTicker; // 주문 대상 종목 코드
        private Text orderCash; // 현재 사용 가능한 현금
        private Text orderShares; // 현재 종목 보유량
        private Text orderAverageCost; // 매수 수수료를 포함한 평균단가
        private Text orderAmount; // 예상 총 체결액
        private Text orderAmountCaption; // 즉시 대금 또는 준비금 표시
        private Text orderCashAfter; // 주문 후 예상 현금
        private Text orderCashAfterCaption; // 현금이 바뀌는 시점 표시
        private Text orderCosts; // 예상 수수료와 세금
        private Text orderFeedback; // 현재 주문의 거절 또는 확인 안내
        private Text orderReceipt; // 직전에 체결된 주문 결과
        private Text submitCaption; // 매수·매도 버튼 문구
        private InputField orderQuantity; // 정수 주문 수량 입력란
        private Button buyTab; // 매수 방향 선택 버튼
        private Button sellTab; // 매도 방향 선택 버튼
        private Button orderSubmit; // 확인창을 여는 주문 버튼
        private CanvasGroup orderBackgroundInput; // 확인창 뒤의 투자 화면 입력 제어
        private RectTransform orderConfirmation; // 확인창과 배경 차단 영역
        private Text confirmationTitle; // 매수 또는 매도 확인 질문
        private Text confirmationDetails; // 종목, 수량, 현재 단가와 금액
        private Text confirmationStatus; // 확인창의 주문 상태
        private Button confirmationCancel; // 입력과 계좌를 유지하는 취소 버튼
        private Button confirmationSubmit; // 확인한 시장가 주문 체결
        private bool IsReservationMode => !engine.IsOpen; // 마감 화면에서 사용하는 예약 주문 양식

        private bool IsEnteringOrderQuantity => orderQuantity.isFocused || limitPrice.isFocused || EventSystem.current?.currentSelectedGameObject == orderQuantity.gameObject || EventSystem.current?.currentSelectedGameObject == limitPrice.gameObject || quantityEndFrame == Time.frameCount; // 수량과 지정가 입력에서 종목 단축키 제외

        private void BuildOrderPanel(RectTransform frame) // 오른쪽 시장가 주문 화면 구성
        {
            var panel = Block(frame, "Market order panel", 1080, 170, 318, 568, Panel).rectTransform; // 시장가 주문 카드 영역
            orderHeading = Label(panel, "Order heading", "", 22, 20, 129, 44, 22, Foreground, bold: true); // 주문 종류 제목
            orderTicker = Label(panel, "Order ticker", "", 150, 20, 51, 44, 15, Accent, TextAnchor.MiddleCenter, true); // 주문 대상 티커
            reservationListButton = OrderButton(panel, "Reserved orders button", "주문 내역", 211, 26, 85, 32, Row, OpenReservationList); // 대기와 체결 주문을 표시
            reservationListButton.GetComponentInChildren<Text>().fontSize = 14; // 오른쪽 주문 내역 제목 크기
            orderCash = OrderValue(panel, "Order cash", "가용 현금", 71); // 예약 준비금을 제외한 현금
            orderShares = OrderValue(panel, "Order shares", "매도 가능", 102); // 예약에 묶이지 않은 수량
            orderAverageCost = OrderValue(panel, "Order average cost", "평균단가", 133); // 매수 수수료를 포함한 원가
            Block(panel, "Order balance divider", 22, 168, 274, 1, Border); // 잔고와 주문 구분선

            buyTab = OrderButton(panel, "Buy side", "매수", 22, 178, 132, 40, Row, () => SetOrderSide(OrderSide.Buy)); // 매수 탭 버튼
            sellTab = OrderButton(panel, "Sell side", "매도", 164, 178, 132, 40, Row, () => SetOrderSide(OrderSide.Sell)); // 매도 탭 버튼
            Label(panel, "Quantity caption", "주문 수량", 22, 233, 152, 24, 15, Muted); // 수량 단위 입력 안내
            var quantityBox = Block(panel, "Order quantity", 22, 265, 274, 46, Background); // 수량 입력 배경
            quantityBox.raycastTarget = true; // 수량 입력 클릭 허용
            var quantityText = Label(quantityBox.rectTransform, "Quantity text", "", 14, 0, 212, 46, 22, Foreground); // 숫자 입력 표시 영역
            orderQuantity = quantityBox.gameObject.AddComponent<InputField>(); // Unity 입력창 연결
            orderQuantity.targetGraphic = quantityBox; // 입력 선택 상태를 그릴 영역
            orderQuantity.textComponent = quantityText; // 입력 중인 수량을 표시할 텍스트
            orderQuantity.contentType = InputField.ContentType.IntegerNumber; // 정수 숫자 입력
            orderQuantity.characterLimit = 10; // 정수 범위 내 길이 제한
            orderQuantity.SetTextWithoutNotify("1"); // 최초 주문 수량 한 주
            Label(quantityBox.rectTransform, "Quantity unit", "주", 229, 0, 31, 46, 17, Muted, TextAnchor.MiddleRight); // 입력값 단위

            OrderButton(panel, "Quantity -10", "−10", 22, 321, 63, 34, Row, () => AdjustOrderQuantity(-10)); // 수량 열 주 감소
            OrderButton(panel, "Quantity -1", "−1", 92, 321, 63, 34, Row, () => AdjustOrderQuantity(-1)); // 수량 한 주 감소
            OrderButton(panel, "Quantity +1", "+1", 163, 321, 63, 34, Row, () => AdjustOrderQuantity(1)); // 수량 한 주 증가
            OrderButton(panel, "Quantity +10", "+10", 233, 321, 63, 34, Row, () => AdjustOrderQuantity(10)); // 수량 열 주 증가
            orderAmount = OrderValue(panel, "Order amount", "예상 체결액", 362); // 현재 시세 기준의 체결 금액
            orderCosts = Label(panel, "Order costs", "", 22, 394, 274, 22, 14, Muted); // 예상 수수료와 세금
            orderCashAfter = OrderValue(panel, "Order estimated cash", "체결 후 현금", 419); // 수수료와 세금을 반영한 예상 현금
            orderAmountCaption = panel.Find("Order amount caption").GetComponent<Text>(); // 예약 시 의미가 달라지는 금액 라벨
            orderCashAfterCaption = panel.Find("Order estimated cash caption").GetComponent<Text>(); // 현금 차감 시점 라벨
            orderFeedback = Label(panel, "Order feedback", "", 22, 450, 274, 25, 15, Muted); // 오류와 거래 상태 영역
            orderReceipt = Label(panel, "Order receipt", "", 22, 478, 274, 26, 14, risingTone); // 체결 결과 영역
            orderSubmit = OrderButton(panel, "Submit order", "", 22, 509, 274, 42, BuyButton, OpenOrderConfirmation); // 매수 또는 매도 확인창 열기
            submitCaption = orderSubmit.GetComponentInChildren<Text>(); // 제출 버튼 문구 갱신 대상
            orderQuantity.onValueChanged.AddListener(OnOrderQuantityChanged); // 수량 수정 후 즉시 주문 미리보기 갱신
            orderQuantity.onEndEdit.AddListener(_ => quantityEndFrame = Time.frameCount); // 입력을 끝낸 프레임의 숫자 단축키 차단
            BuildLimitOrderEntry(panel); // D등급에 보일 가격과 주문 버튼 배치
            BuildOrderConfirmation(frame); // 실제 체결 전 별도 확인창 구성
            BuildReservationList(frame); // 대기 예약과 개장 체결을 보여 주는 내역 창
        }

        private void BuildOrderConfirmation(RectTransform frame) // 클릭을 가로채는 주문 확인창 배치
        {
            orderBackgroundInput = frame.gameObject.AddComponent<CanvasGroup>(); // 확인창 표시 중 배경 버튼 제어
            var shield = Block(frame, "Order confirmation", 0, 0, frame.sizeDelta.x, frame.sizeDelta.y, new Color32(4, 9, 17, 182)); // 시장 창 전체의 어두운 차단 영역
            shield.raycastTarget = true; // 확인창 뒤의 포인터 입력 차단
            orderConfirmation = shield.rectTransform; // 확인창 전체를 제어할 영역
            orderConfirmation.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true; // 확인과 취소 버튼의 독립적인 입력
            Block(orderConfirmation, "Order dialog border", 456, 262, 528, 286, Border); // 중앙 확인창 테두리
            var dialog = Block(orderConfirmation, "Order dialog", 457, 263, 526, 284, Panel).rectTransform; // 주문을 확인할 카드
            confirmationTitle = Label(dialog, "Order confirmation title", "", 30, 22, 466, 46, 27, Foreground, bold: true); // 매수 또는 매도 질문
            confirmationDetails = Label(dialog, "Order confirmation details", "", 30, 79, 466, 84, 19, Foreground); // 수량과 단가 및 주문 총액
            confirmationStatus = Label(dialog, "Order confirmation status", "", 30, 174, 466, 26, 15, Muted); // 최신 가격의 주문 가능 여부
            confirmationCancel = OrderButton(dialog, "Cancel order confirmation", "취소", 30, 221, 222, 42, Row, CancelOrderConfirmation); // 체결 없이 확인창 닫기
            confirmationSubmit = OrderButton(dialog, "Confirm order", "확인", 274, 221, 222, 42, BuyButton, ConfirmMarketOrder); // 확인에 응답한 주문 체결
            orderConfirmation.gameObject.SetActive(false); // 최초에는 일반 투자 화면 표시
        }

        private Text OrderValue(RectTransform panel, string name, string caption, float top) // 주문 카드의 라벨과 값 한 행 생성
        {
            Label(panel, $"{name} caption", caption, 22, top, 107, 30, 15, Muted); // 금액 또는 수량 역할 표시
            return Label(panel, name, "", 129, top, 167, 30, 19, Foreground, TextAnchor.MiddleRight, true); // 갱신할 오른쪽 정렬 값
        }

        private Button OrderButton(RectTransform panel, string name, string caption, float x, float y, float width, float height, Color color, Action click) // 주문용 클릭 버튼 생성
        {
            var button = ActionButton(panel, name, x, y, width, height, color, click); // 배경과 입력 동작을 갖춘 버튼
            var label = Label((RectTransform)button.transform, $"{name} label", caption, 0, 0, width, height, 17, Foreground, TextAnchor.MiddleCenter, true); // 버튼 중앙의 조작 문구
            label.rectTransform.anchorMin = Vector2.zero; // 버튼 왼쪽 아래 모서리에 연결
            label.rectTransform.anchorMax = Vector2.one; // 버튼 오른쪽 위 모서리에 연결
            label.rectTransform.offsetMin = Vector2.zero; // 버튼 왼쪽 아래 여백 제거
            label.rectTransform.offsetMax = Vector2.zero; // 버튼 오른쪽 위 여백 제거
            return button; // 버튼 상태 변경용 참조
        }

        private Button ActionButton(RectTransform panel, string name, float x, float y, float width, float height, Color color, Action click) // 텍스트와 이미지가 공유하는 클릭 버튼 생성
        {
            var image = Block(panel, name, x, y, width, height, color); // 버튼의 사각 배경
            image.raycastTarget = true; // 버튼 클릭 입력 허용
            var button = image.gameObject.AddComponent<Button>(); // Unity 클릭과 포커스 처리
            button.targetGraphic = image; // 배경에 버튼 상태 연결
            button.onClick.AddListener(() => // 실행되는 모든 공통 UI 버튼과 효과음 연결
            {
                PlayEffect("ui_click"); // 실제 누른 버튼의 짧은 확인음
                click(); // 원래 등록한 버튼 동작 수행
            });
            return button; // 버튼 상태 변경용 참조
        }

        private void SetOrderSide(OrderSide side) // 매수·매도 전환 처리
        {
            if (orderSide != side) // 선택한 주문 방향 변경 확인
            {
                orderSide = side; // 주문 방향 갱신
                ResetOrderIntent(); // 이전 방향의 확정 상태 해제
                RefreshOrderPanel(); // 선택한 방향의 금액 표시
            }
        }

        private void OnOrderQuantityChanged(string _) // 주문 수량 수정 처리
        {
            ResetOrderIntent(); // 수정 이전의 확정 상태 해제
            RefreshOrderPanel(); // 수량 변경을 미리보기에 즉시 반영
        }

        private void AdjustOrderQuantity(int change) // 네 개의 수량 버튼으로 빠르게 입력
        {
            var quantity = Math.Min(int.MaxValue, Math.Max(1L, (long)SelectedOrderQuantity() + change)); // 한 주부터 정수 상한까지 수량 제한
            orderQuantity.text = quantity.ToString(CultureInfo.InvariantCulture); // 수량 입력과 미리보기 갱신
        }

        private void CancelOrderConfirmation() // 주문을 체결하지 않고 입력 화면 복귀
        {
            SetOrderConfirmationVisible(false); // 확인창 닫기
            EventSystem.current?.SetSelectedGameObject(orderSubmit.gameObject); // 누르기 전 주문 버튼에 키보드 포커스 복원
        }

        private void SetOrderConfirmationVisible(bool show) // 확인창과 배경 입력 제어
        {
            confirmingOrder = show; // 키보드와 종목 전환의 확인 상태
            orderBackgroundInput.interactable = !show && !showingReservationList; // 확인창과 목록 뒤의 주문 선택 차단
            orderConfirmation.gameObject.SetActive(show); // 확인창 전체 표시 또는 숨김
        }

        private void ResetOrderIntent() // 제출하지 않은 주문 상태와 직전 안내 초기화
        {
            SetOrderConfirmationVisible(false); // 이전 조건으로 열린 확인창 닫기
            SetReservationListVisible(false); // 화면을 이동할 때 예약 내역 닫기
            lastFill = null; // 이전 주문 결과 문구 제거
        }

        private int SelectedOrderQuantity() // 화면에 입력된 주문 수량 조회
        {
            return int.TryParse(orderQuantity.text, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) ? quantity : 0; // 빈칸·범위 초과 입력을 검증할 값으로 변환
        }

        private void OpenOrderConfirmation() => ShowOrderConfirmation(limited: false); // 시장가나 시가 예약의 기존 진입점

        private void ShowOrderConfirmation(bool limited) // 유효한 주문을 확인창에 표시
        {
            confirmingLimit = limited; // 확인 중 장 상태가 바뀌어도 지정가 유지
            confirmingReservation = !limited && IsReservationMode; // 개장과 마감 사이에 주문 종류가 바뀌지 않도록 저장
            var preview = PreviewOrderEntry(confirmingReservation, SelectedOrderQuantity(), confirmingLimit); // 클릭 당시의 최신 주문 조건
            if (preview.Error != MarketOrderError.None) // 즉시 진행 가능한 주문 확인
            {
                RefreshOrderPanel(); // 화면에 현재 거절 사유 표시
                return; // 확인창 없이 기존 화면 유지
            }
            orderConfirmation.SetAsLastSibling(); // 다른 투자 패널보다 위에 확인창 표시
            SetOrderConfirmationVisible(true); // 확인과 취소만 조작할 수 있는 상태
            RefreshOrderPanel(); // 확인창에 실제 종목과 주문 금액 표시
            EventSystem.current?.SetSelectedGameObject(confirmationCancel.gameObject); // 키보드로 즉시 체결하지 않는 최초 선택
        }

        private void ConfirmMarketOrder() // 확인한 즉시 주문 또는 예약 접수
        {
            if (!confirmingOrder) // 닫힌 확인창에서 재호출되는 상황 확인
            {
                return; // 주문 중복 처리 방지
            }
            var quantity = SelectedOrderQuantity(); // 확인 시점의 수량
            var preview = PreviewOrderEntry(confirmingReservation, quantity, confirmingLimit); // 개장 전후 경계까지 포함한 마지막 검사
            if (preview.Error != MarketOrderError.None) // 현재 조건에서 접수할 수 없는 경우
            {
                PlayEffect("order_rejected"); // 확인 시점의 실제 주문 거절 알림
                RefreshOrderPanel(); // 체결 없이 확인창에 실제 제한 표시
                return; // 확인창을 닫거나 다시 확인할 때까지 대기
            }
            SetOrderConfirmationVisible(false); // 자산이 바뀌기 전에 확인창 종료
            if (confirmingLimit) // 지정가 확인에서 선택한 요청 처리
            {
                var before = account.LimitOrders.Count; // 접수 전 대기 지정가 수 확인
                var order = campaign.PlaceLimitOrder(orderSide, selectedIndex, quantity, SelectedLimitPrice(), out var id); // 지정가 접수 또는 즉시 체결
                PlayEffectIf(order.Error != MarketOrderError.None, "order_rejected"); // 지정가가 실제로 거절된 결과
                PlayEffectIf(account.LimitOrders.Count > before, "limit_queued"); // 즉시 체결을 제외한 새 대기 주문 확인음
                lastFill = order.Error == MarketOrderError.None ? $"#{id} 지정가 주문 접수" : OrderFeedbackText(order.Error); // 등록 결과와 식별 번호 표시
            }
            else if (confirmingReservation) // 접수한 주문 종류를 기준으로 처리
            {
                var reservation = campaign.PlaceReservedOrder(orderSide, selectedIndex, quantity, out var id); // 다음 개장 예약과 준비금 확보
                PlayEffect(reservation.Error == MarketOrderError.None ? "reservation_queued" : "order_rejected"); // 실제 예약 접수와 실패의 별도 안내
                lastFill = reservation.Error == MarketOrderError.None ? $"#{id} 예약 접수 · 다음 09:00" : OrderFeedbackText(reservation.Error); // 체결과 구분되는 예약 접수 결과
            }
            else // 시장가 주문
            {
                var result = account.ExecuteMarketOrder(orderSide, selectedIndex, quantity, confirmed: true); // 확인 후 현재 틱 가격으로 전량 체결
                PlayEffectIf(result.Error != MarketOrderError.None, "order_rejected"); // 주문 순간 다시 확인한 오류만 알림
                lastFill = result.Error == MarketOrderError.None ? $"{engine.Quotes[selectedIndex].Ticker} {quantity:N0}주 {OrderSideText()} 체결 · {Won(result.UnitPrice)}/주" : OrderFeedbackText(result.Error); // 체결 종목과 가격 표시
            }
            Refresh(); // 체결 직후 잔고와 종목 해금을 같은 화면에 반영
            EventSystem.current?.SetSelectedGameObject(orderSubmit.gameObject); // 주문 버튼 포커스 복원
        }

        private MarketOrderPreview PreviewOrderEntry(bool reserved, int quantity, bool limited = false) // 주문 종류에 따라 검증할 계좌 방식
        {
            if (limited) // 지정가의 가격 조건과 확보 자산 확인
            {
                return account.PreviewLimitOrder(orderSide, selectedIndex, quantity, SelectedLimitPrice()); // 가격과 등급의 기존 계좌 검증
            }
            return reserved ? campaign.PreviewReservedOrder(orderSide, selectedIndex, quantity) : account.PreviewMarketOrder(orderSide, selectedIndex, quantity); // 시가 예약 또는 시장가 검증
        }

        private void RefreshOrderPanel() // 현재 시세와 주문 가능 상태 갱신
        {
            var reserved = IsReservationMode; // 현재 양식의 시장가 또는 예약 상태
            var buying = orderSide == OrderSide.Buy; // 현재 주문 방향
            orderHeading.text = reserved ? "예약 주문" : "시장가 주문"; // 접수할 주문 종류 표시
            orderTicker.text = engine.Quotes[selectedIndex].Ticker; // 주문이 적용될 종목 코드
            orderCash.text = Won(account.Cash); // 준비금을 제외한 사용 가능 현금
            var available = account.GetAvailableShares(selectedIndex); // 예약에 묶이지 않은 주식
            var owned = account.GetShares(selectedIndex); // 예약 수량을 포함한 실제 보유 주식
            var availableShares = available == owned ? $"{owned:N0}" : $"{available:N0} / {owned:N0}"; // 주식 총량과 현재 매도 가능 수량 조합
            orderShares.text = OrderQuantityText(availableShares); // 입력·보유 수량의 한영 단위 적용
            orderAverageCost.text = $"₩{account.GetAverageCost(selectedIndex):#,0.##}"; // 실제 평균단가의 소수 둘째 자리까지 표시
            var quantity = SelectedOrderQuantity(); // 미리보기용 현재 입력 수량
            var preview = PreviewOrderEntry(reserved, quantity); // 장 상태에 맞는 시장가 미리보기나 예약 준비금
            var valid = preview.Error == MarketOrderError.None; // 입력과 잔고 한도를 통과한 주문
            orderAmountCaption.text = reserved ? (buying ? "확보할 현금" : "종가 기준 금액") : "예상 체결액"; // 시가 준비금과 체결 대금 구분
            orderCashAfterCaption.text = reserved ? "접수 후 현금" : "체결 후 현금"; // 자산 반영 시점 표시
            orderAmount.text = OrderAmountText(preview, reserved && buying); // 즉시 체결 원금 또는 수수료가 포함된 준비금
            orderCosts.text = preview.Amount > 0 ? OrderCostsText(preview) : "수수료 —   세금 —"; // 계좌와 확인창의 예상 비용 표시
            orderCashAfter.text = valid ? Won(preview.CashAfter) : "—"; // 체결 가능한 주문의 예상 잔고
            buyTab.targetGraphic.color = buying ? BuyButton : Row; // 매수 탭 선택 강조
            sellTab.targetGraphic.color = buying ? Row : SellButton; // 매도 탭 선택 강조
            orderSubmit.targetGraphic.color = buying ? BuyButton : SellButton; // 주문 방향에 맞춘 실행 버튼색
            orderSubmit.interactable = valid; // 거래 가능한 주문만 실행 허용
            RefreshLimitOrderEntry(quantity); // D등급 장중 지정가 가격과 접수 가능 여부 표시
            var orderSideKorean = OrderSideText(); // 한국어 기본 주문 방향
            var orderSideLocalized = MarketLocale.Literal(orderSideKorean); // 좁은 버튼에서 구분할 매수 또는 매도 방향
            submitCaption.text = reserved ? MarketLocale.Format("ui.order.submit_opening", $"예약 {orderSideKorean}", ("side", orderSideLocalized)) : orderSideLocalized; // 접수할 실제 주문 유형과 방향의 한영 표기
            orderReceipt.text = lastFill ?? ""; // 이전 체결과 현재 주문 상태 동시 표시
            orderFeedback.color = valid ? Muted : fallingTone; // 유효한 안내와 거절 상태 구분
            orderFeedback.text = valid && reserved ? "다음 거래일 09:00 시가에 체결됩니다." : OrderFeedbackText(preview.Error); // 주문 가능 여부와 시가 안내
            if (confirmingOrder) // 이미 열린 확인창만 갱신
            {
                var confirmation = PreviewOrderEntry(confirmingReservation, quantity, confirmingLimit); // 마감이나 개장 이후에도 원래 주문 종류 검사
                var canConfirm = confirmation.Error == MarketOrderError.None; // 주문 종류가 유효한 조건인지 확인
                var verb = confirmingLimit ? $"지정가 {orderSideKorean}" : confirmingReservation ? $"예약 {orderSideKorean}" : orderSideKorean; // 확인창에서 약속한 한국어 주문 종류와 방향
                var confirmationKey = confirmingLimit ? "ui.order.confirm_limit" : confirmingReservation ? "ui.order.confirm_opening" : buying ? "ui.order.buy_prompt" : "ui.order.sell_prompt"; // 지정가·예약·일반 주문을 구분한 확인 제목 키
                confirmationTitle.text = MarketLocale.Format(confirmationKey, $"{verb}하시겠습니까?", ("side", orderSideLocalized.ToLowerInvariant())); // 선택한 주문 범위와 방향의 한영 확인 질문
                var quote = engine.Quotes[selectedIndex]; // 확인창과 차트가 공유하는 최신 시세
                var amount = OrderAmountText(confirmation, (confirmingReservation || confirmingLimit) && buying); // 유효한 준비금 또는 미리보기 금액
                var detail = OrderConfirmationPrice(quote.Price, amount, buying); // 지정가·예약·즉시 주문의 실제 확인 금액과 표시 언어
                confirmationDetails.text = $"{quote.Name} ({quote.Ticker})   {OrderQuantityText($"{quantity:N0}")}\n{detail}\n{OrderCostsText(confirmation)}"; // 종목·수량·금액·예상 비용의 기존 숫자 보존
                confirmationStatus.text = canConfirm ? (confirmingLimit ? "지정가 조건 충족 시 체결 · 마감까지 유효" : confirmingReservation ? "다음 거래일 09:00 시가에 체결됩니다." : "확인 시 현재 틱의 시세로 체결합니다.") : OrderFeedbackText(confirmation.Error); // 주문 유형별 체결 시각 또는 제한
                confirmationStatus.color = canConfirm ? Muted : fallingTone; // 확인창의 현재 오류 표시
                confirmationSubmit.targetGraphic.color = buying ? BuyButton : SellButton; // 확인 방향의 색상
                confirmationSubmit.interactable = canConfirm; // 조건을 벗어난 주문 확인 차단
            }
            if (showingReservationList) // 예약 내역 표시 여부
            {
                RefreshReservationList(); // 접수, 취소와 다음 개장의 변경 반영
            }
        }

        private static string OrderAmountText(MarketOrderPreview order, bool includeFee) => order.Amount > 0 ? Won(order.Amount + (includeFee ? order.Fee : 0L)) : "—"; // 매수 준비금 또는 거래 원금

        private static string OrderQuantityText(string quantity) => MarketLocale.Format("ui.order.shares_count", $"{quantity}주", ("quantity", quantity)); // 여러 주문 라벨이 공유하는 수량과 표시 언어

        private static string OrderCostsText(MarketOrderPreview order) // 주문 패널과 확인창이 공유하는 비용 표시
        {
            var fee = Won(order.Fee); // 미리보기의 실제 수수료
            var tax = Won(order.Tax); // 미리보기의 실제 세금
            return MarketLocale.Format("ui.order.costs_value", $"수수료 {fee}   세금 {tax}", ("fee", fee), ("tax", tax)); // 비용의 같은 원화 금액과 한영 라벨
        }

        private string OrderConfirmationPrice(long price, string amount, bool buying) // 확인창의 실제 체결 조건과 금액 문구
        {
            if (confirmingLimit) // 직접 지정한 주문의 기준가와 준비금
            {
                var limit = Won(SelectedLimitPrice()); // 지정한 실제 주당 가격
                var basis = buying ? "확보 현금" : "지정가 기준"; // 지정가 매수와 매도의 계산 기준
                return MarketLocale.Format("ui.order.confirm_limit_cost", $"지정가 {limit}/주   {basis} {amount}", ("limit", limit), ("basis", MarketLocale.Literal(basis)), ("amount", amount)); // 지정가와 예상 체결 금액의 한영 표기
            }
            if (confirmingReservation) // 다음 장의 시가 주문과 직전 종가 추정액
            {
                var basis = buying ? "최대 준비금" : "종가 기준 금액"; // 예약 매수와 매도의 계산 기준
                return MarketLocale.Format("ui.order.confirm_opening_cost", $"{basis} {amount}", ("basis", MarketLocale.Literal(basis)), ("amount", amount)); // 예약 방식과 준비 금액의 한영 표기
            }
            var current = Won(price); // 확인할 주당 시장가의 실제 금액
            return MarketLocale.Format("ui.order.confirm_market_cost", $"{current}/주   예상 체결액 {amount}", ("price", current), ("amount", amount)); // 시장가와 예상 체결 금액의 한영 표기
        }

        private static string OrderFeedbackText(MarketOrderError error) => error switch // 시장가 주문 안내와 거절 사유
        {
            MarketOrderError.MarketClosed => "장 마감으로 주문할 수 없습니다.", // 장 마감 안내
            MarketOrderError.ReservationLocked => "장 마감 · 예약은 C등급부터 가능합니다.", // 기본 시장의 해금 조건 안내
            MarketOrderError.ReservationMarketOpen => "예약은 장 마감 후에 접수합니다.", // 개장 이후 예약 접수 제한
            MarketOrderError.ReservationFinalDay => "다음 거래일이 없어 예약할 수 없습니다.", // 최종 정산 상태 안내
            MarketOrderError.StockLocked => "아직 거래가 열리지 않은 종목입니다.", // 해금이 필요한 종목 안내
            MarketOrderError.InsufficientCash => "매수 가능한 현금이 부족합니다.", // 매수금 부족 안내
            MarketOrderError.InsufficientShares => "매도 가능한 보유 수량이 부족합니다.", // 보유량 부족 안내
            MarketOrderError.InvalidQuantity => "1주 이상의 수량을 입력하세요.", // 부적합한 수량 안내
            MarketOrderError.LimitLocked => "지정가 주문은 D등급부터 가능합니다.", // D등급 미달 안내
            MarketOrderError.InvalidLimitPrice => "1원 이상의 지정가를 입력하세요.", // 부적합한 지정가 안내
            MarketOrderError.DiversifiedBuyLocked => "분산 매수는 C등급부터 가능합니다.", // 분산 매수의 등급 조건 안내
            MarketOrderError.InvalidAllocation => "두 종목 이상을 선택하고 비중 합계를 100%로 입력하세요.", // 전체 배분 유효 조건 안내
            MarketOrderError.None => "현재 틱의 시세로 전량 체결됩니다.", // 시장가 주문 방식 안내
            _ => "현재 주문을 처리할 수 없습니다." // 그 밖의 주문 거절 안내
        };

        private string OrderSideText() => orderSide == OrderSide.Buy ? "매수" : "매도"; // 현재 선택한 주문 방향의 한글 이름
    }
}
