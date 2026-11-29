using System.Collections.Generic; // 접수 순서를 유지할 장중 주문 목록

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketAccount // 지정가 접수·체결과 대기 자산
    {
        private readonly List<ReservedOrder> pendingLimitOrders = new List<ReservedOrder>(); // 접수 순서의 장중 지정가 주문
        public IReadOnlyList<ReservedOrder> LimitOrders { get; } // 취소할 수 있는 장중 지정가 목록

        public MarketOrderPreview PreviewLimitOrder(OrderSide side, int stockIndex, int quantity, int price) // 지정가와 준비금의 접수 조건 확인
        {
            if (!CanPlaceLimitOrders) // D등급의 지정가 해금 조건 확인
            {
                return new MarketOrderPreview(MarketOrderError.LimitLocked); // 등급 미달로 주문 접수 차단
            }
            if (!engine.IsOpen) // 일반 장중 입력 시점인지 확인
            {
                return new MarketOrderPreview(MarketOrderError.MarketClosed); // 장 마감 뒤 지정가 접수 차단
            }
            if (price <= 0) // 지정가가 유효한 원화 가격인지 확인
            {
                return new MarketOrderPreview(MarketOrderError.InvalidLimitPrice); // 잘못된 지정 가격 안내
            }
            return PreviewOrder(side, stockIndex, quantity, reserving: true, limitPrice: price); // 기존 종목·잔고·수수료의 공통 검증
        }

        internal MarketOrderPreview PlaceLimitOrder(OrderSide side, int stockIndex, int quantity, int price, out long id) // 지정가의 즉시 체결 또는 장중 대기 접수
        {
            id = 0; // 주문을 받지 못했을 때의 취소 번호
            if (engine.IsUpdating) // 시세와 주문을 적용하는 틱 중 외부 접수 확인
            {
                return new MarketOrderPreview(MarketOrderError.MarketClosed); // 체결 목록이 갱신되는 동안 재진입 차단
            }
            var preview = PreviewLimitOrder(side, stockIndex, quantity, price); // 접수 시점의 가격·잔고·해금 재검증
            if (preview.Error != MarketOrderError.None) // 유효하지 않은 주문 확인
            {
                return preview; // 자산을 움직이지 않고 거절 사유 전달
            }
            var order = ReserveOrder(side, stockIndex, quantity, preview, price); // 지정 가격과 수수료로 주문 자산 확보
            id = order.Id; // 모든 대기 주문에서 사용하는 접수 번호
            if (IsLimitReached(order)) // 더 좋은 현재가로 즉시 거래할 수 있는지 확인
            {
                return FillLimitOrder(order); // 접수와 동시에 시장가로 체결하고 차액을 반환
            }
            pendingLimitOrders.Add(order); // 현재가가 조건에 닿을 때까지 대기
            return preview; // 확보한 현금과 지정가 반환
        }

        internal void FillLimitOrders() // 각 틱과 종가 확정 직후 조건에 닿은 주문 실행
        {
            for (var index = 0; index < pendingLimitOrders.Count;) // 앞선 주문부터 같은 가격에 접수 순서 유지
            {
                var order = pendingLimitOrders[index]; // 현재 적용할 대기 주문
                if (IsLimitReached(order)) // 실제 다음 틱 가격이 체결 가능한지 검사
                {
                    pendingLimitOrders.RemoveAt(index); // 해당 주문의 중복 체결 차단
                    FillLimitOrder(order); // 확정 틱의 거래 가격으로 전량 주문
                }
                else // 지정가에 닿지 않은 경우 확인
                {
                    index++; // 대기 순서를 보존하고 다음 주문으로 이동
                }
            }
        }

        internal void ReleaseAllLimitOrders() // 폐장 또는 캠페인 종료 시 미체결 주문의 자산 반환
        {
            foreach (var order in pendingLimitOrders) // 장중에 끝내 체결되지 않은 주문 순회
            {
                ReleaseReservation(order); // 묶어 둔 현금이나 주식 수량 반환
            }
            pendingLimitOrders.Clear(); // 다음 거래일로 넘어가는 지정가 방지
        }

        private bool IsLimitReached(ReservedOrder order) // 매수 상한과 매도 하한의 방향을 적용
        {
            var price = engine.Quotes[order.StockIndex].Price; // 이번 틱의 실제 현재가
            return order.Side == OrderSide.Buy ? price <= order.LimitPrice : price >= order.LimitPrice; // 동가 또는 유리한 가격에서 체결
        }

        private MarketOrderPreview FillLimitOrder(ReservedOrder order) // 실제 틱 가격과 기존 체결 원장 공유
        {
            ReleaseReservation(order); // 현재 주문의 자산만 풀고 남은 주문의 준비금 보존
            var result = PreviewOrder(order.Side, order.StockIndex, order.Quantity, reserving: false); // 마감 틱도 허용하는 내부 실제 체결 검증
            if (result.Error == MarketOrderError.None) // 다른 대기 주문에 영향을 주지 않는지 확인
            {
                ApplyExecution(order.Side, order.StockIndex, order.Quantity, result, MarketTradeKind.Limit); // 같은 가격과 비용을 계좌 및 원장에 반영
            }
            return result; // 즉시 체결 시 실제 체결가와 비용 응답
        }
    }
}
