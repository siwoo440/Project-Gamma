using System.Globalization; // 원 단위 정수 가격의 파싱
using UnityEngine; // 지정가 입력과 조작 배치
using UnityEngine.UI; // 가격 입력과 지정가 주문 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 기존 주문 화면의 지정가 진입점
    {
        private InputField limitPrice; // 원 단위 지정 가격 입력
        private Button limitOrderSubmit; // 지정가 주문 확인 버튼

        private void BuildLimitOrderEntry(RectTransform panel) // 시장가와 같은 수량을 쓰는 지정가 입력 배치
        {
            var priceBox = Block(panel, "Limit price field", 116, 231, 95, 28, Background); // 수량 라벨 옆의 정수 가격 입력 영역
            priceBox.raycastTarget = true; // 입력란에 마우스로 포커스 허용
            limitPrice = priceBox.gameObject.AddComponent<InputField>(); // 원화 입력 분리
            limitPrice.targetGraphic = priceBox; // 입력창 배경의 선택 상태 연결
            limitPrice.textComponent = Label(priceBox.rectTransform, "Limit price text", "", 6, 0, 83, 28, 14, Foreground); // 지정가 숫자 입력 표시
            limitPrice.placeholder = Label(priceBox.rectTransform, "Limit price placeholder", "지정가(원)", 6, 0, 83, 28, 13, Muted); // 입력 단위 표시
            limitPrice.contentType = InputField.ContentType.IntegerNumber; // 정수 원화만 입력
            limitPrice.characterLimit = 10; // 정수 가격의 최대 자리수
            limitPrice.onValueChanged.AddListener(OnOrderQuantityChanged); // 가격이 바뀌면 수량과 같은 미리보기 갱신
            limitPrice.onEndEdit.AddListener(_ => quantityEndFrame = Time.frameCount); // 입력을 마친 프레임의 종목 단축키 차단
            limitOrderSubmit = OrderButton(panel, "Submit limit order", "지정가", 219, 231, 77, 28, ActiveRow, () => ShowOrderConfirmation(limited: true)); // 기존 확인창에서 가격·수량 검토
            limitOrderSubmit.GetComponentInChildren<Text>().fontSize = 14; // 오른쪽 주문 영역의 간결한 버튼 글자
        }

        private void RefreshLimitOrderEntry(int quantity) // 실제 해금과 장중 거래에 따른 지정가 조작 상태
        {
            var visible = account.CanPlaceLimitOrders && engine.IsOpen; // D등급 장중에만 입력 영역 사용
            limitPrice.gameObject.SetActive(visible); // 등급과 장 상태로 지정가 입력 제어
            limitOrderSubmit.gameObject.SetActive(visible); // 장중 주문 버튼의 표시 여부
            limitOrderSubmit.interactable = visible && account.PreviewLimitOrder(orderSide, selectedIndex, quantity, SelectedLimitPrice()).Error == MarketOrderError.None; // 유효한 가격·수량과 자산 확인
        }

        private int SelectedLimitPrice() => int.TryParse(limitPrice.text, NumberStyles.None, CultureInfo.InvariantCulture, out var price) ? price : 0; // 비어 있거나 범위를 벗어난 가격 검증용 값
    }
}
