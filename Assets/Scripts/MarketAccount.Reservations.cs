using System.Collections.Generic; // 접수 순서를 유지하는 예약 목록

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct ReservedOrder // 다음 거래일 개장에 대기하는 주문
    {
        public long Id { get; } // 중복 취소를 막는 개별 접수 번호
        public OrderSide Side { get; } // 예약 매수 또는 매도
        public int StockIndex { get; } // 종목 목록의 고정 인덱스
        public int Quantity { get; } // 개장에 전량 체결할 수량
        public long ReservedCash { get; } // 매수를 위해 확보한 최대 대금
        public int LimitPrice { get; } // 장중 지정가의 목표 가격 또는 시가 예약의 기본값

        internal ReservedOrder(long id, OrderSide side, int stockIndex, int quantity, long reservedCash, int limitPrice = 0) // 완료되지 않은 예약 또는 지정가 기록
        {
            Id = id; // 새 접수 번호 지정
            Side = side; // 주문 방향 저장
            StockIndex = stockIndex; // 실제 시세에 연결할 종목
            Quantity = quantity; // 확정한 주문 수량
            ReservedCash = reservedCash; // 매수용 준비금
            LimitPrice = limitPrice; // 지정가 체결에 필요한 가격 경계
        }
    }

    public readonly struct OpeningOrderFill // 최근 개장의 예약 처리 결과
    {
        public ReservedOrder Order { get; } // 접수한 예약의 원본
        public MarketOrderPreview Result { get; } // 실제 체결가와 상태

        internal OpeningOrderFill(ReservedOrder order, MarketOrderPreview result) // 시가 처리 결과 연결
        {
            Order = order; // 주문 번호와 수량 보존
            Result = result; // 체결가·대금 또는 실패 사유 보존
        }
    }

    public sealed partial class MarketAccount // 계좌의 예약 준비금과 개장 체결
    {
        private readonly List<ReservedOrder> pendingReservations = new List<ReservedOrder>(); // 접수 순으로 처리하는 대기 주문
        private readonly List<OpeningOrderFill> openingFills = new List<OpeningOrderFill>(); // 마지막 개장 처리 결과
        private readonly long[] reservedShares; // 종목별 예약 매도 수량
        private long nextReservationId; // 현재까지 사용한 마지막 접수 번호

        public long ReservedCash { get; private set; } // 예약 매수에 묶인 현금 합계
        public IReadOnlyList<ReservedOrder> ReservedOrders { get; } // 취소 가능한 대기 주문
        public IReadOnlyList<OpeningOrderFill> OpeningFills { get; } // 가장 최근 개장의 처리 결과

        public long GetAvailableShares(int stockIndex) => holdings[stockIndex] - reservedShares[stockIndex]; // 새 주문에 사용할 수 있는 주식 수

        internal MarketOrderPreview PreviewReservedOrder(OrderSide side, int stockIndex, int quantity) // 마감 후 예약 가능 조건 검증
        {
            if (engine.IsOpen) // 장중 예약 접수 차단
            {
                return new MarketOrderPreview(MarketOrderError.ReservationMarketOpen); // 장 마감 이후 다시 접수 안내
            }
            if (Rank < StockUnlockRank.C) // C등급 해금 조건 확인
            {
                return new MarketOrderPreview(MarketOrderError.ReservationLocked); // 계좌 등급 부족 표시
            }
            return PreviewOrder(side, stockIndex, quantity, reserving: true); // 가용 현금과 매도 가능 수량 확인
        }

        internal MarketOrderPreview PlaceReservedOrder(OrderSide side, int stockIndex, int quantity, out long id) // 예약 접수와 자산 확보
        {
            id = 0; // 접수되지 않은 주문의 식별값
            var preview = PreviewReservedOrder(side, stockIndex, quantity); // 확인 시점의 예약 가능 여부 재검증
            if (preview.Error != MarketOrderError.None) // 자산을 묶기 전에 오류 확인
            {
                return preview; // 계좌 변경 없이 사유 반환
            }
            var order = ReserveOrder(side, stockIndex, quantity, preview); // 예약용 현금과 수량 확보
            id = order.Id; // 정보를 취소 번호로 전달
            pendingReservations.Add(order); // 접수 순서대로 시가 대기열에 저장
            return preview; // 접수 당시 조건 반환
        }

        private ReservedOrder ReserveOrder(OrderSide side, int stockIndex, int quantity, MarketOrderPreview preview, int limitPrice = 0) // 지정가와 시가 예약의 공통 자산 확보
        {
            var cash = side == OrderSide.Buy ? preview.Amount + preview.Fee : 0L; // 최대 가격과 수수료를 포함한 준비금
            if (side == OrderSide.Buy) // 현금 예약 처리
            {
                Cash -= cash; // 가용 현금에서 준비금 분리
                ReservedCash += cash; // 정산 총자산에는 준비금 포함
            }
            else // 예약 매도
            {
                reservedShares[stockIndex] += quantity; // 동일 수량의 중복 매도 차단
            }
            return new ReservedOrder(++nextReservationId, side, stockIndex, quantity, cash, limitPrice); // 공유 취소 번호와 주문 자산 기록
        }

        internal bool CancelReservedOrder(long id) // 대기 주문을 한 건만 취소
        {
            return CancelPendingOrder(pendingReservations, id) || CancelPendingOrder(pendingLimitOrders, id); // 같은 취소 경로를 두 대기 주문에 적용
        }

        private bool CancelPendingOrder(List<ReservedOrder> pending, long id) // 목록에서 접수 번호로 취소
        {
            var index = pending.FindIndex(order => order.Id == id); // 접수 번호에 해당하는 주문 조회
            if (index < 0) // 이미 취소되었거나 시가에 체결된 주문인지 확인
            {
                return false; // 준비금 중복 반환 방지
            }
            var order = pending[index]; // 취소할 주문의 자산
            pending.RemoveAt(index); // 가용 자산을 돌려주기 전에 대기열에서 제거
            ReleaseReservation(order); // 현금 또는 수량 반환
            return true; // 해당 주문 취소 완료
        }

        internal void FillOpeningReservations() // 다음 거래일 시가를 받은 직후 예약 처리
        {
            openingFills.Clear(); // 이번 개장에 해당하는 결과만 보관
            foreach (var order in pendingReservations) // 이전 날의 접수 순서대로 처리
            {
                ReleaseReservation(order); // 현재 주문의 준비금만 체결에 사용
                var result = ExecuteOrder(order.Side, order.StockIndex, order.Quantity, confirmed: true, kind: MarketTradeKind.OpeningReservation); // 시가 체결과 예약 출처 기록
                openingFills.Add(new OpeningOrderFill(order, result)); // 실제 체결 금액 또는 거절 결과 기록
            }
            pendingReservations.Clear(); // 다음 틱과 거래일의 중복 처리 방지
        }

        internal void ReleaseAllReservations() // 강제 정산으로 부족한 준비금을 가용 자산으로 반환
        {
            foreach (var order in pendingReservations) // 남은 모든 예약 주문 순회
            {
                ReleaseReservation(order); // 각 예약의 현금 또는 주식 가용 한도 반환
            }
            pendingReservations.Clear(); // 강제 정산으로 취소한 주문 체결 방지
        }

        private void ReleaseReservation(ReservedOrder order) // 취소와 시가 체결 전 공통 준비금 해제
        {
            if (order.Side == OrderSide.Buy) // 주문의 현금 준비금 확인
            {
                ReservedCash -= order.ReservedCash; // 예약 현금에서 기존 준비금 제거
                Cash += order.ReservedCash; // 가용 현금에 기존 준비금 반환
            }
            else // 예약 매도
            {
                reservedShares[order.StockIndex] -= order.Quantity; // 해당 주문의 수량만 가용
            }
        }
    }
}
