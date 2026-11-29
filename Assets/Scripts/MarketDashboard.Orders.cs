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
        private int quantityEndFrame = -1; // 마지막 수량 입력 종료 프레임
        private string lastFill; // 마지막 체결 결과 문구
        private Text orderTicker; // 주문 대상 종목 코드
        private Text orderCash; // 현재 사용 가능한 현금
        private Text orderShares; // 현재 종목 보유량
        private Text orderAmount; // 예상 총 체결액
        private Text orderCashAfter; // 주문 후 예상 현금
        private Text orderFeedback; // 현재 주문의 거절 또는 확인 안내
        private Text orderReceipt; // 직전에 체결된 주문 결과
        private Text submitCaption; // 제출 단계에 따른 버튼 문구
        private InputField orderQuantity; // 정수 주문 수량 입력란
        private Button buyTab; // 매수 방향 선택 버튼
        private Button sellTab; // 매도 방향 선택 버튼
        private Button orderSubmit; // 검토 또는 확정 버튼
        private Button orderCancel; // 체결 전 주문 확인 취소 버튼

        private bool IsEnteringOrderQuantity => orderQuantity.isFocused || EventSystem.current?.currentSelectedGameObject == orderQuantity.gameObject || quantityEndFrame == Time.frameCount; // 수량 입력과 종료 프레임의 종목 단축키 억제

        private void BuildOrderPanel(RectTransform frame) // 오른쪽 시장가 주문 화면 구성
        {
            var panel = Block(frame, "Market order panel", 1080, 170, 318, 568, Panel).rectTransform; // 시장가 주문 카드 영역
            Label(panel, "Order heading", "시장가 주문", 22, 20, 183, 44, 23, Foreground, bold: true); // 주문 종류 제목
            orderTicker = Label(panel, "Order ticker", "", 214, 20, 82, 44, 16, Accent, TextAnchor.MiddleRight, true); // 주문 대상 티커
            orderCash = OrderValue(panel, "Order cash", "보유 현금", 78); // 현재 현금 행
            orderShares = OrderValue(panel, "Order shares", "보유 수량", 114); // 현재 종목 보유량 행
            Block(panel, "Order balance divider", 22, 158, 274, 1, Border); // 잔고와 주문 구분선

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

            orderAmount = OrderValue(panel, "Order amount", "예상 체결액", 330); // 현재 시세 기준의 체결 금액
            orderCashAfter = OrderValue(panel, "Order estimated cash", "체결 후 현금", 369); // 매매 후 예상 현금
            orderFeedback = Label(panel, "Order feedback", "", 22, 414, 274, 29, 16, Muted); // 오류와 확인 상태 영역
            orderReceipt = Label(panel, "Order receipt", "", 22, 444, 274, 28, 14, CandlestickGraphic.Rising); // 이전 주문의 체결 결과 영역
            orderCancel = OrderButton(panel, "Cancel order review", "취소", 22, 490, 72, 50, Row, CancelOrderReview); // 확정 전 확인 취소
            orderSubmit = OrderButton(panel, "Submit order", "", 22, 490, 274, 50, BuyButton, SubmitMarketOrder); // 현재 주문 검토·확정 실행
            submitCaption = orderSubmit.GetComponentInChildren<Text>(); // 제출 버튼 문구 갱신 대상
            orderQuantity.onValueChanged.AddListener(OnOrderQuantityChanged); // 수량 수정 후 즉시 주문 미리보기 갱신
            orderQuantity.onEndEdit.AddListener(_ => quantityEndFrame = Time.frameCount); // 입력을 끝낸 프레임의 숫자 단축키 차단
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
            button.onClick.AddListener(() => click()); // 버튼의 주문 동작 등록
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

        private void CancelOrderReview() // 진행 중인 주문 검토 취소
        {
            ResetOrderIntent(); // 체결 전 확인 종료
            RefreshOrderPanel(); // 선택 종목과 수량으로 입력 화면 복귀
        }

        private void ResetOrderIntent() // 제출하지 않은 주문 상태와 직전 안내 초기화
        {
            confirmingOrder = false; // 수정한 조건의 새 확인 요구
            lastFill = null; // 이전 주문 결과 문구 제거
        }

        private int SelectedOrderQuantity() // 화면에 입력된 주문 수량 조회
        {
            return int.TryParse(orderQuantity.text, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) ? quantity : 0; // 빈칸·범위 초과 입력을 검증할 값으로 변환
        }

        private void SubmitMarketOrder() // 선택 종목의 시장가 주문 처리
        {
            var quantity = SelectedOrderQuantity(); // 제출 시점의 수량
            var result = account.ExecuteMarketOrder(orderSide, selectedIndex, quantity, confirmingOrder); // 실제 시세와 잔고 기준 주문
            confirmingOrder = result.Error == MarketOrderError.ConfirmationRequired; // 문서 기준의 확인 단계 전환
            lastFill = result.Error == MarketOrderError.None ? $"{engine.Quotes[selectedIndex].Ticker} {quantity:N0}주 {OrderSideText()} 체결 · {Won(result.UnitPrice)}/주" : null; // 실제 체결 종목과 가격 표시
            RefreshOrderPanel(); // 즉시 반영된 현금과 보유량 표시
        }

        private void RefreshOrderPanel() // 현재 시세와 주문 가능 상태 갱신
        {
            orderTicker.text = engine.Quotes[selectedIndex].Ticker; // 주문이 적용될 종목 코드
            orderCash.text = Won(account.Cash); // 체결 후 즉시 반영되는 현재 현금
            orderShares.text = account.GetShares(selectedIndex).ToString("N0", CultureInfo.InvariantCulture) + "주"; // 선택한 종목의 보유 수량
            var quantity = SelectedOrderQuantity(); // 미리보기용 현재 입력 수량
            var preview = account.PreviewMarketOrder(orderSide, selectedIndex, quantity); // 장중 시세 기준 예상 거래 결과
            var valid = preview.Error == MarketOrderError.None; // 입력과 잔고 한도를 통과한 주문
            confirmingOrder &= valid; // 장 마감 또는 부족 상태에서 확정 해제
            orderAmount.text = preview.Amount > 0 ? Won(preview.Amount) : "—"; // 유효한 원화 금액의 미리보기
            orderCashAfter.text = valid ? Won(preview.CashAfter) : "—"; // 체결 가능한 주문의 예상 잔고
            var buying = orderSide == OrderSide.Buy; // 활성 탭의 매매 구분
            buyTab.targetGraphic.color = buying ? BuyButton : Row; // 매수 탭 선택 강조
            sellTab.targetGraphic.color = buying ? Row : SellButton; // 매도 탭 선택 강조
            orderSubmit.targetGraphic.color = buying ? BuyButton : SellButton; // 주문 방향에 맞춘 실행 버튼색
            orderSubmit.interactable = valid; // 거래 가능한 주문만 실행 허용
            orderCancel.gameObject.SetActive(confirmingOrder); // 실제 확인 단계에서만 취소 표시
            var submitRect = (RectTransform)orderSubmit.transform; // 제출 버튼의 현재 위치
            var submitLeft = confirmingOrder ? 104f : 22f; // 확인 취소 버튼 자리 확보
            submitRect.anchoredPosition = new Vector2(submitLeft, -490f); // 단계에 따른 제출 버튼 위치 설정
            submitRect.sizeDelta = new Vector2(296f - submitLeft, 50f); // 주문 패널 오른쪽 여백 유지
            var submitAction = confirmingOrder ? " 확정" : preview.RequiresConfirmation ? " 검토" : ""; // 다음 동작의 버튼 꼬리말
            submitCaption.text = OrderSideText() + submitAction; // 매매 방향과 주문 동작 표시
            orderReceipt.text = lastFill ?? ""; // 이전 체결과 현재 주문 상태 동시 표시
            UpdateOrderFeedback(preview.Error, quantity); // 현재 주문의 안내 또는 거절 사유 표시
        }

        private void UpdateOrderFeedback(MarketOrderError error, int quantity) // 현재 단계의 주문 상태 표시
        {
            orderFeedback.color = error != MarketOrderError.None ? CandlestickGraphic.Falling : confirmingOrder ? Accent : Muted; // 상태에 따른 색상 표시
            orderFeedback.text = error switch // 시장가 주문 실패 사유와 현재 단계 안내
            {
                MarketOrderError.MarketClosed => "장 마감으로 주문할 수 없습니다.", // 장 마감 안내
                MarketOrderError.InsufficientCash => "매수 가능한 현금이 부족합니다.", // 매수금 부족 안내
                MarketOrderError.InsufficientShares => "매도 가능한 보유 수량이 부족합니다.", // 보유량 부족 안내
                MarketOrderError.InvalidQuantity => "1주 이상의 수량을 입력하세요.", // 부적합한 수량 안내
                MarketOrderError.None when confirmingOrder => $"{orderTicker.text} {quantity:N0}주 {OrderSideText()} 확인", // 확정 전 종목과 수량 표시
                MarketOrderError.None => "현재 틱의 시세로 전량 체결됩니다.", // 시장가 주문 방식 안내
                _ => "현재 주문을 처리할 수 없습니다." // 그 밖의 주문 거절 안내
            };
        }

        private string OrderSideText() => orderSide == OrderSide.Buy ? "매수" : "매도"; // 현재 선택한 주문 방향의 한글 이름
    }
}
