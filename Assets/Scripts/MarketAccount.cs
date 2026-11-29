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
        ConfirmationRequired, // 주문 확정 필요
        ReservationLocked, // C등급 이전의 예약 제한
        ReservationMarketOpen, // 장중에는 예약 접수 불가
        ReservationFinalDay, // 다음 거래일이 없는 최종 정산
        LimitLocked, // D등급 이전의 지정가 제한
        InvalidLimitPrice, // 지정가 입력값 오류
        DiversifiedBuyLocked, // C등급 이전의 분산 매수 제한
        InvalidAllocation // 종목 수 또는 목표 비중 오류
    }

    public readonly struct MarketOrderPreview // 현재 틱의 주문 요약과 처리 상태
    {
        public MarketOrderError Error { get; } // 주문 거절 사유
        public int UnitPrice { get; } // 한 주의 현재 틱 가격
        public long Amount { get; } // 거래 수량과 현재가의 곱
        public long Fee { get; } // 예상 또는 실제 매매 수수료
        public long Tax { get; } // 매도 이익에 대한 양도소득세
        public long RealizedProfit { get; } // 매도 원가와 비용을 뺀 실현 손익
        internal long CostBasis { get; } // 신규 매입 원가 또는 배분한 매도 원가
        public long CashAfter { get; } // 체결 후 사용 가능 현금
        public bool RequiresConfirmation { get; } // 체결 전 확인 여부

        internal MarketOrderPreview(MarketOrderError error, int unitPrice = 0, long amount = 0, long cashAfter = 0, bool requiresConfirmation = false, long fee = 0, long tax = 0, long realizedProfit = 0, long costBasis = 0) // 주문 결과 생성
        {
            Error = error; // 주문 처리 상태 저장
            UnitPrice = unitPrice; // 주당 체결가 저장
            Amount = amount; // 총 체결액 저장
            Fee = fee; // 매매 수수료 저장
            Tax = tax; // 양도소득세 저장
            RealizedProfit = realizedProfit; // 비용을 차감한 실현 손익 저장
            CostBasis = costBasis; // 잔여 보유 원가를 갱신할 금액 저장
            CashAfter = cashAfter; // 예상 현금 잔고 저장
            RequiresConfirmation = requiresConfirmation; // 확인 조건 저장
        }
    }

    public sealed partial class MarketAccount // 모의 주문과 계좌 잔고
    {
        private readonly MarketEngine engine; // 현재 종목 시세와 장 상태
        private readonly long[] holdings; // 종목별 보유 주식 수
        private readonly long[] positionCost; // 종목별 남은 매입 원가
        private long filledOrderCount; // 이미 체결된 거래 수

        public long Cash { get; private set; } // 캠페인에서 사용할 수 있는 현재 현금
        public long RealizedProfit { get; private set; } // 확정 매도로 누적된 실현 손익
        public StockUnlockRank Rank { get; private set; } // 캠페인에서 달성한 최고 종목 해금 등급
        public bool CanSeeNewsReliability => Rank >= StockUnlockRank.C; // 출처별 수치가 표시되는 C등급 조건
        public bool CanPlaceLimitOrders => Rank >= StockUnlockRank.D; // 지정가 주문을 허용하는 D등급 조건
        public bool CanReceiveEarlyNews => Rank >= StockUnlockRank.A; // 한 틱 선행 알림을 여는 A등급 조건
        public string RankTitle => Rank == StockUnlockRank.S ? "최상위 투자자" : string.Empty; // S등급에 부여하는 캠페인 칭호

        public MarketAccount(MarketEngine engine) : this(engine, 5000000L) // 보통 난이도 시장의 시작 계좌 생성
        {
        }

        internal MarketAccount(MarketEngine engine, long startingCash, StockUnlockRank startingRank = StockUnlockRank.E) // 캠페인의 초기 현금과 등급으로 계좌 생성
        {
            this.engine = engine ?? throw new ArgumentNullException(nameof(engine)); // 유효한 시장 엔진 저장
            Cash = startingCash >= 0L ? startingCash : throw new ArgumentOutOfRangeException(nameof(startingCash)); // 캠페인 조건의 가용 현금
            Rank = Enum.IsDefined(typeof(StockUnlockRank), startingRank) ? startingRank : throw new ArgumentOutOfRangeException(nameof(startingRank)); // 게임에서 지원하는 시작 등급 검증
            holdings = new long[engine.Quotes.Count]; // 잠긴 종목을 포함한 초기 보유량
            positionCost = new long[holdings.Length]; // 종목별 원가 계산 영역
            firstPurchases = new TradeTimestamp[holdings.Length]; // 종목별 최초 매수 시각 저장 영역
            TradeHistory = trades.AsReadOnly(); // 소유 계좌만 변경할 수 있는 체결 원장
            reservedShares = new long[holdings.Length]; // 예약 매도로 묶일 수량의 영역
            ReservedOrders = pendingReservations.AsReadOnly(); // 읽기 전용 대기 주문 목록
            LimitOrders = pendingLimitOrders.AsReadOnly(); // 읽기 전용 장중 지정가 목록
            OpeningFills = openingFills.AsReadOnly(); // 읽기 전용 최근 개장 결과
        }

        public long GetShares(int stockIndex) => holdings[stockIndex]; // 시세 목록 순서에 따른 보유 주식 수 조회
        public decimal GetAverageCost(int stockIndex) => holdings[stockIndex] == 0 ? 0m : positionCost[stockIndex] / (decimal)holdings[stockIndex]; // 수수료가 포함된 가중평균 매입 단가
        public decimal FeeRate => Rank switch // 실제 시장가·지정가·예약·강제 매도의 공통 수수료
        {
            >= StockUnlockRank.A => 0.0005m, // A와 S등급 수수료 0.05%
            StockUnlockRank.B => 0.0008m, // B등급 수수료 0.08%
            _ => 0.001m // E부터 C등급의 기본 수수료 0.10%
        };

        public bool IsStockUnlocked(int stockIndex) => stockIndex >= 0 && stockIndex < holdings.Length && StockCatalog.All[stockIndex].UnlockRank <= Rank; // 종목별 해금 등급 판정

        public MarketOrderPreview PreviewMarketOrder(OrderSide side, int stockIndex, int quantity) // 주문의 유효성 및 예상 체결 조회
        {
            if (!engine.IsOpen) // 현재 시장 운영 여부 확인
            {
                return new MarketOrderPreview(MarketOrderError.MarketClosed); // 마감 상태 주문 거절
            }
            return PreviewOrder(side, stockIndex, quantity, reserving: false); // 현재 틱 시세 기준 주문 검사
        }

        private MarketOrderPreview PreviewOrder(OrderSide side, int stockIndex, int quantity, bool reserving, int? limitPrice = null) // 시장가·지정가·예약 주문의 공통 검사
        {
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
            var price = limitPrice ?? (reserving && buying ? engine.MaximumOpeningPrice(stockIndex) : engine.Quotes[stockIndex].Price); // 지정가 또는 예약 상한 및 현재가 적용
            var amount = (long)price * quantity; // 원 단위 주문 금액
            var fee = RoundWon(amount * FeeRate); // 거래에 적용할 원 단위 수수료
            if (buying && amount + fee > Cash) // 원금과 수수료를 모두 낼 수 있는지 확인
            {
                return new MarketOrderPreview(MarketOrderError.InsufficientCash, price, amount, fee: fee); // 수수료를 포함한 현금 부족 표시
            }
            if (!buying && quantity > GetAvailableShares(stockIndex)) // 예약에 묶이지 않은 매도 가능 주식 확인
            {
                return new MarketOrderPreview(MarketOrderError.InsufficientShares, price, amount, fee: fee); // 보유 수량 초과 거절
            }

            var needsConfirmation = reserving || filledOrderCount < 10 || (buying && Cash - amount - fee < price + RoundWon(price * FeeRate)) || amount > GetAccountValue() * 0.30m; // 한 주 추가 매수와 주문 규모를 포함한 확인 조건
            return buying ? new MarketOrderPreview(MarketOrderError.None, price, amount, Cash - amount - fee, needsConfirmation, fee, costBasis: amount + fee) : CalculateSale(stockIndex, quantity, price, needsConfirmation, reserving); // 매수 또는 매도에 해당하는 체결 비용 계산
        }

        private MarketOrderPreview CalculateSale(int stockIndex, int quantity, int price, bool confirmation = false, bool reserving = false) // 일반 주문과 강제 매도의 공통 매도 계산
        {
            var amount = (long)price * quantity; // 매도 주식과 체결가의 총 대금
            var cost = RoundWon((decimal)positionCost[stockIndex] * quantity / holdings[stockIndex]); // 매도한 수량에 해당하는 보유 원가
            var gain = amount - cost; // 수수료를 제외할 때의 매도 이익
            var fee = RoundWon(amount * FeeRate); // 체결가를 기준으로 매도 수수료 계산
            var tax = RoundWon(Math.Max(0L, gain) * 0.22m); // 이익에만 적용하는 양도소득세
            var cashAfter = reserving ? Cash : Cash + amount - fee - tax; // 실제 체결의 수령액을 더한 잔고
            return new MarketOrderPreview(MarketOrderError.None, price, amount, cashAfter, confirmation, fee, tax, gain - fee - tax, cost); // 최종 잔고와 실현 손익 전달
        }

        public MarketOrderPreview ExecuteMarketOrder(OrderSide side, int stockIndex, int quantity, bool confirmed = false) => ExecuteOrder(side, stockIndex, quantity, confirmed, MarketTradeKind.Market); // 현재가로 장중 시장가 체결

        private MarketOrderPreview ExecuteOrder(OrderSide side, int stockIndex, int quantity, bool confirmed, MarketTradeKind kind) // 장중 주문과 개장 예약의 공통 체결 경로
        {
            var order = PreviewMarketOrder(side, stockIndex, quantity); // 최신 시세와 한도 재검사
            if (order.Error != MarketOrderError.None) // 체결할 수 있는 주문인지 확인
            {
                return order; // 계좌 변경 없이 거절 반환
            }
            if (order.RequiresConfirmation && !confirmed) // 확정이 필요한 주문 검증
            {
                return new MarketOrderPreview(MarketOrderError.ConfirmationRequired, order.UnitPrice, order.Amount, order.CashAfter, true, order.Fee, order.Tax, order.RealizedProfit, order.CostBasis); // 계산한 비용을 유지하면서 확인 요청
            }

            ApplyExecution(side, stockIndex, quantity, order, kind); // 성공한 주문의 계좌와 원장을 함께 갱신
            return order; // 실제 체결 가격과 잔고 반환
        }

        private void ApplyExecution(OrderSide side, int stockIndex, int quantity, MarketOrderPreview order, MarketTradeKind kind, TradeTimestamp? executedAt = null) // 체결 후 보유량과 잔고 및 원장 반영
        {
            var timestamp = executedAt ?? new TradeTimestamp(engine.TradingDay, engine.TradingMinute); // 장중 또는 생활 중의 실제 체결 시점
            var holdingMinutes = 0; // 매수 기록에는 보유 기간 미적용
            if (side == OrderSide.Buy) // 매입 원가와 수량 추가
            {
                if (holdings[stockIndex] == 0) // 기존 수량이 없는 최초 진입 확인
                {
                    firstPurchases[stockIndex] = timestamp; // 현재 포지션의 최초 매수 기록
                }
                positionCost[stockIndex] += order.CostBasis; // 체결액과 매수 수수료를 원가에 누적
                holdings[stockIndex] += quantity; // 체결한 주식의 수량 추가
            }
            else // 매도 원가와 실현 손익 확정
            {
                positionCost[stockIndex] -= order.CostBasis; // 체결한 매도 수량의 매입 원가 제거
                holdings[stockIndex] -= quantity; // 매도 수량만큼 보유량 감소
                holdingMinutes = timestamp.MinutesAfter(firstPurchases[stockIndex]); // 최초 매수부터 매도까지 보유 시간 계산
                if (holdings[stockIndex] == 0) // 전량 매도로 보유가 끝난 경우 확인
                {
                    firstPurchases[stockIndex] = default; // 다음 재매수 시 새 보유 기간 시작
                }
                RealizedProfit += order.RealizedProfit; // 비용까지 포함한 실현 손익 누적
                var earned = StockCatalog.EarnedRank(RealizedProfit); // 실현 손익으로 달성한 해금 등급
                Rank = earned > Rank ? earned : Rank; // 해금된 종목을 캠페인 동안 유지
            }
            Cash = order.CashAfter; // 매수 또는 매도 후 현금 저장
            filledOrderCount++; // 체결 수 누적
            trades.Add(new MarketTrade(timestamp, kind, side, stockIndex, quantity, order, holdingMinutes)); // 실제 체결만 영구 거래 순서에 추가
        }

        private static long RoundWon(decimal amount) => (long)Math.Round(amount, MidpointRounding.AwayFromZero); // 원 단위 반올림 공통 처리

        internal bool TryDebit(long amount) // 보유 현금 범위의 고정비 지출
        {
            if (amount <= 0 || Cash < amount) // 유효한 금액과 현금 한도 확인
            {
                return false; // 계좌 변경 없이 차감 거절
            }
            Cash -= amount; // 생활비 또는 이자 차감
            return true; // 현금 차감 성공
        }

        internal void RefundLivingCost(long amount) // 당일 생활비의 식사 할인 차액 반환
        {
            Cash += amount; // 정산에서 이미 차감된 현금 일부 회복
        }

        internal long GetAccountValue() // 주문과 정산에 사용하는 총평가액 계산
        {
            var value = Cash + ReservedCash; // 가용 현금과 예약 준비금의 합계
            for (var index = 0; index < holdings.Length; index++) // 보유 종목별 평가액 합산
            {
                value += holdings[index] * engine.Quotes[index].Price; // 보유 주식의 현재 가치 반영
            }
            return value; // 전체 현금과 보유 주식의 합계
        }
    }
}
