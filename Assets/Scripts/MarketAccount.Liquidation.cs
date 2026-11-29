using System; // 강제 매도 단가와 수량 상한 계산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketAccount // 부족한 이자 납부를 위한 강제 매도
    {
        internal const decimal ForcedSaleDiscount = 0.03m; // 강제 체결에만 적용하는 가격 페널티

        internal void RaiseCashByLiquidation(long requiredCash, TradeTimestamp timestamp) // 목표 현금까지 평가액이 큰 종목부터 매도
        {
            while (Cash < requiredCash) // 이자에 충분한 현금이 마련될 때까지 진행
            {
                if (ReleaseNewestPendingOrder(OrderSide.Buy)) // 주식을 팔기 전에 가장 늦은 매수 준비금부터 반환
                {
                    continue; // 반환한 현금으로 부족액 다시 확인
                }
                var stockIndex = FindLargestLiquidPosition(); // 다음으로 처분할 보유 종목 선택
                if (stockIndex < 0) // 새로 매도할 수 있는 보유 주식 확인
                {
                    if (ReleaseNewestPendingOrder(OrderSide.Sell)) // 잠긴 주식 중 필요한 대기 주문만 반환 가능 여부 확인
                    {
                        continue; // 방금 풀린 보유 주식으로 다음 강제 체결 재검사
                    }
                    return; // 가용 주문과 주식을 모두 검사한 뒤 남은 현금 전달
                }
                var price = Math.Max(1, (int)RoundWon(engine.Quotes[stockIndex].Price * (1m - ForcedSaleDiscount))); // 같은 강제 매도 페널티를 적용한 실제 단가
                var maximum = (int)Math.Min(GetAvailableShares(stockIndex), int.MaxValue); // 계좌가 가진 가용 주식과 체결 수량 상한
                var quantity = MinimumLiquidationQuantity(stockIndex, price, maximum, requiredCash); // 수수료와 세금을 내고 필요한 최소 주식 수
                var order = CalculateSale(stockIndex, quantity, price); // 동일한 비용 처리로 강제 매도 확정
                ApplyExecution(OrderSide.Sell, stockIndex, quantity, order, MarketTradeKind.ForcedSale, timestamp); // 잔고와 강제 매도 내역 반영
            }
        }

        private bool ReleaseNewestPendingOrder(OrderSide side) // 두 대기열에서 해당 방향의 가장 최근 주문만 취소
        {
            var limit = pendingLimitOrders.FindLastIndex(order => order.Side == side); // 지정가 대기열의 최근 주문 위치
            var reservation = pendingReservations.FindLastIndex(order => order.Side == side); // 시가 예약 대기열의 최근 주문 위치
            var limitId = limit < 0 ? 0L : pendingLimitOrders[limit].Id; // 지정가 접수 번호 또는 해당 주문 없음
            var reservationId = reservation < 0 ? 0L : pendingReservations[reservation].Id; // 시가 예약 번호 또는 해당 주문 없음
            var newest = Math.Max(limitId, reservationId); // 두 대기열의 공통 번호 기준으로 최근 주문 선택
            return newest > 0L && CancelReservedOrder(newest); // 실제 선택한 주문 한 건의 준비금만 반환
        }

        private int FindLargestLiquidPosition() // 가용 주식이 있는 종목 중 평가액 최대 조회
        {
            var best = -1; // 매도 가능한 종목이 없는 상태
            var greatestValue = 0L; // 보유 종목별 평가액 최댓값
            for (var index = 0; index < holdings.Length; index++) // 보유 종목별 평가액 비교
            {
                var value = holdings[index] * engine.Quotes[index].Price; // 예약분을 포함한 현재 종목 평가액
                if (GetAvailableShares(index) > 0 && value > greatestValue) // 가용하고 평가액이 더 큰 종목 확인
                {
                    best = index; // 현재까지의 가장 큰 종목 번호
                    greatestValue = value; // 현재까지의 종목 평가액
                }
            }
            return best; // 같은 평가액일 때 목록에서 먼저 등장한 종목
        }

        private int MinimumLiquidationQuantity(int stockIndex, int price, int maximum, long requiredCash) // 부족액을 채우는 최소 매도 수량 조회
        {
            var lower = 1; // 강제 매도가 필요한 경우 최소 한 주
            var upper = maximum; // 가용한 주식을 모두 매도할 수 있는 상한
            while (lower < upper) // 개별 체결 비용을 반영하며 매도 수량 탐색
            {
                var middle = lower + (upper - lower) / 2; // 현재 검사할 수량
                if (CalculateSale(stockIndex, middle, price).CashAfter >= requiredCash) // 이 주식 수로 이자를 낼 수 있는지 확인
                {
                    upper = middle; // 필요보다 더 많은 주식을 파는 경우 제외
                }
                else // 해당 수량의 실수령액이 부족한 경우
                {
                    lower = middle + 1; // 부족 수량부터 제외하고 다시 계산
                }
            }
            return lower; // 충당 가능한 최소 수량 또는 보유분 전부
        }
    }
}
