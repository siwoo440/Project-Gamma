using System; // 강제 매도 단가와 수량 상한 계산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketAccount // 부족한 이자 납부를 위한 강제 매도
    {
        internal void RaiseCashByLiquidation(long requiredCash, TradeTimestamp timestamp) // 목표 현금까지 평가액이 큰 종목부터 매도
        {
            if (Cash >= requiredCash) // 이미 충당할 현금이 있는지 확인
            {
                return; // 주문과 보유량 유지
            }
            while (Cash < requiredCash) // 이자에 충분한 현금이 마련될 때까지 진행
            {
                var stockIndex = FindLargestLiquidPosition(); // 다음으로 처분할 보유 종목 선택
                if (stockIndex < 0) // 새로 매도할 수 있는 보유 주식 확인
                {
                    return; // 가용 주식 전부 매도 후 남은 현금 전달
                }
                var price = Math.Max(1, (int)RoundWon(engine.Quotes[stockIndex].Price * 0.97m)); // 현재가 대비 3% 불리한 체결 단가
                var maximum = (int)Math.Min(GetAvailableShares(stockIndex), int.MaxValue); // 계좌가 가진 가용 주식과 체결 수량 상한
                var quantity = MinimumLiquidationQuantity(stockIndex, price, maximum, requiredCash); // 수수료와 세금을 내고 필요한 최소 주식 수
                var order = CalculateSale(stockIndex, quantity, price); // 동일한 비용 처리로 강제 매도 확정
                ApplyExecution(OrderSide.Sell, stockIndex, quantity, order, MarketTradeKind.ForcedSale, timestamp); // 잔고와 강제 매도 내역 반영
            }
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
