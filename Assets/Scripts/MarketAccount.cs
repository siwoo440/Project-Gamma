using System; // 잘못된 계좌 초기화 예외

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum OrderSide // 시장가 주문 방향
    {
        Buy, // 주식 매수
        Sell // 보유 주식 매도
    }

    public enum MarketOrderError // 주문 처리 결과의 거절 사유
    {
        None, // 거절 사유 없음
        UnknownStock, // 목록에 없는 종목
        StockLocked, // 아직 거래가 열리지 않은 종목
        InvalidSide, // 잘못된 매매 구분
        InvalidQuantity, // 잘못된 주문 수량
        MarketClosed, // 장 마감 상태
        InsufficientCash, // 매수 현금 부족
        InsufficientShares, // 매도 보유량 부족
        ConfirmationRequired // 주문 확정 필요
    }

    public readonly struct MarketOrderPreview // 현재 틱의 주문 요약과 처리 상태
    {
        public MarketOrderError Error { get; } // 주문 거절 사유
        public int UnitPrice { get; } // 한 주의 현재 틱 가격
        public long Amount { get; } // 거래 수량과 현재가의 곱
        public long CashAfter { get; } // 체결 후 사용 가능 현금
        public bool RequiresConfirmation { get; } // 체결 전 확인 여부

        internal MarketOrderPreview(MarketOrderError error, int unitPrice = 0, long amount = 0, long cashAfter = 0, bool requiresConfirmation = false) // 주문 결과 생성
        {
            Error = error; // 주문 처리 상태 저장
            UnitPrice = unitPrice; // 주당 체결가 저장
            Amount = amount; // 총 체결액 저장
            CashAfter = cashAfter; // 예상 현금 잔고 저장
            RequiresConfirmation = requiresConfirmation; // 확인 조건 저장
        }
    }

    public sealed class MarketAccount // 모의 주문과 계좌 잔고
    {
        private readonly MarketEngine engine; // 현재 종목 시세와 장 상태
        private readonly long[] holdings; // 종목별 보유 주식 수
        private readonly long[] positionCost; // 종목별 남은 매입 원가
        private long filledOrderCount; // 이미 체결된 거래 수

        public long Cash { get; private set; } = 5000000; // 보통 난이도 시작 현금
        public long RealizedProfit { get; private set; } // 확정 매도로 누적된 실현 손익
        public StockUnlockRank Rank { get; private set; } // 캠페인에서 달성한 최고 종목 해금 등급

        public MarketAccount(MarketEngine engine) // 시장에 연결된 계좌 생성
        {
            this.engine = engine ?? throw new ArgumentNullException(nameof(engine)); // 유효한 시장 엔진 저장
            holdings = new long[engine.Quotes.Count]; // 잠긴 종목을 포함한 초기 보유량
            positionCost = new long[holdings.Length]; // 종목별 원가 계산 영역
        }

        public long GetShares(int stockIndex) => holdings[stockIndex]; // 시세 목록 순서에 따른 보유 주식 수 조회

        public bool IsStockUnlocked(int stockIndex) => stockIndex >= 0 && stockIndex < holdings.Length && StockCatalog.All[stockIndex].UnlockRank <= Rank; // 종목별 해금 등급 판정

        public MarketOrderPreview PreviewMarketOrder(OrderSide side, int stockIndex, int quantity) // 주문의 유효성 및 예상 체결 조회
        {
            if (!engine.IsOpen) // 현재 시장 운영 여부 확인
            {
                return new MarketOrderPreview(MarketOrderError.MarketClosed); // 마감 상태 주문 거절
            }
            if (stockIndex < 0 || stockIndex >= holdings.Length) // 시세 목록에 종목이 있는지 확인
            {
                return new MarketOrderPreview(MarketOrderError.UnknownStock); // 잘못된 종목 거절
            }
            if (!IsStockUnlocked(stockIndex)) // 종목의 거래 해금 조건 확인
            {
                return new MarketOrderPreview(MarketOrderError.StockLocked); // 가격 노출과 체결 없이 주문 거절
            }
            if (side != OrderSide.Buy && side != OrderSide.Sell) // 정의된 매매 구분 확인
            {
                return new MarketOrderPreview(MarketOrderError.InvalidSide); // 잘못된 매매 구분 거절
            }
            if (quantity <= 0) // 최소 한 주의 주문 수량 확인
            {
                return new MarketOrderPreview(MarketOrderError.InvalidQuantity); // 잘못된 주문 수량 거절
            }

            var buying = side == OrderSide.Buy; // 매수 여부에 따른 잔고 방향
            var price = engine.Quotes[stockIndex].Price; // 현재 틱의 주문 종목 가격
            var amount = (long)price * quantity; // 원 단위 주문 금액
            if (buying && amount > Cash) // 매수에 사용할 수 있는 현금 확인
            {
                return new MarketOrderPreview(MarketOrderError.InsufficientCash, price, amount); // 현금 한도 초과 거절
            }
            if (!buying && quantity > holdings[stockIndex]) // 매도에 사용할 수 있는 보유 주식 확인
            {
                return new MarketOrderPreview(MarketOrderError.InsufficientShares, price, amount); // 보유 수량 초과 거절
            }

            var cashAfter = buying ? Cash - amount : Cash + amount; // 매수 차감 또는 매도 대금 반영
            var needsConfirmation = filledOrderCount < 10 || (buying && cashAfter < price) || amount > GetAccountValue() * 0.30m; // 초반·전액·큰 주문의 확인 조건
            return new MarketOrderPreview(MarketOrderError.None, price, amount, cashAfter, needsConfirmation); // 계좌 변경 없는 주문 요약
        }

        public MarketOrderPreview ExecuteMarketOrder(OrderSide side, int stockIndex, int quantity, bool confirmed = false) // 현재 틱 가격으로 주문 즉시 전량 체결
        {
            var order = PreviewMarketOrder(side, stockIndex, quantity); // 최신 시세와 한도 재검사
            if (order.Error != MarketOrderError.None) // 체결할 수 있는 주문인지 확인
            {
                return order; // 계좌 변경 없이 거절 반환
            }
            if (order.RequiresConfirmation && !confirmed) // 확정이 필요한 주문 검증
            {
                return new MarketOrderPreview(MarketOrderError.ConfirmationRequired, order.UnitPrice, order.Amount, order.CashAfter, true); // 계좌 변경 없이 확인 요청
            }

            if (side == OrderSide.Buy) // 매입 원가와 수량 추가
            {
                positionCost[stockIndex] += order.Amount; // 새 매입 대금의 원가 누적
                holdings[stockIndex] += quantity; // 체결한 주식의 수량 추가
            }
            else // 매도 원가와 실현 손익 확정
            {
                var cost = (long)Math.Round((decimal)positionCost[stockIndex] * quantity / holdings[stockIndex], MidpointRounding.AwayFromZero); // 매도 수량의 가중평균 원가
                positionCost[stockIndex] -= cost; // 매도한 주식의 원가 제거
                holdings[stockIndex] -= quantity; // 매도 수량만큼 보유량 감소
                RealizedProfit += order.Amount - cost; // 매도 수익과 손실의 누적
                var earned = StockCatalog.EarnedRank(RealizedProfit); // 실현 손익으로 달성한 해금 등급
                Rank = earned > Rank ? earned : Rank; // 해금된 종목을 캠페인 동안 유지
            }
            Cash = order.CashAfter; // 매수 또는 매도 후 현금 저장
            filledOrderCount++; // 체결 수 누적
            return order; // 실제 체결 가격과 잔고 반환
        }

        internal bool TryDebit(long amount) // 보유 현금 범위의 고정비 지출
        {
            if (amount <= 0 || Cash < amount) // 유효한 금액과 현금 한도 확인
            {
                return false; // 계좌 변경 없이 차감 거절
            }
            Cash -= amount; // 생활비 또는 이자 차감
            return true; // 현금 차감 성공
        }

        internal long GetAccountValue() // 주문과 정산에 사용하는 총평가액 계산
        {
            var value = Cash; // 현금 자산 반영
            for (var index = 0; index < holdings.Length; index++) // 보유 종목별 평가액 합산
            {
                value += holdings[index] * engine.Quotes[index].Price; // 보유 주식의 현재 가치 반영
            }
            return value; // 전체 현금과 보유 주식의 합계
        }
    }
}
