using System; // 정수 수량·원화의 범위 계산
using System.Collections.Generic; // 분산 매수 구성과 미리보기

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct DiversifiedBuyTarget // 한 종목의 분산 매수 비중
    {
        public int StockIndex { get; } // 선택한 종목 번호
        public int Weight { get; } // 전체 예산에 대한 정수 퍼센트

        public DiversifiedBuyTarget(int stockIndex, int weight) // 배분할 종목과 목표 비중
        {
            StockIndex = stockIndex; // 실제 시세 목록의 종목 번호 저장
            Weight = weight; // 입력한 예산 비중 저장
        }
    }

    public readonly struct DiversifiedBuyLeg // 예산에 맞춰 계산한 한 종목의 매수
    {
        public int StockIndex { get; } // 이 주문이 적용되는 종목 번호
        public int Shares { get; } // 가용 예산으로 매입할 정수 수량
        public long Cost { get; } // 수수료를 포함한 예상 차감액

        internal DiversifiedBuyLeg(int stockIndex, int shares, long cost) // 확인창에서 표시할 실제 주문 단위
        {
            StockIndex = stockIndex; // 분산 매수의 체결 대상 저장
            Shares = shares; // 계산된 정수 주식 수 저장
            Cost = cost; // 거래 비용 포함 대금 저장
        }
    }

    public sealed class DiversifiedBuyPreview // 모든 주문의 검증과 예상 비용
    {
        public MarketOrderError Error { get; } // 묶음 전체의 접수 가능 여부
        public IReadOnlyList<DiversifiedBuyLeg> Legs { get; } // 각 종목의 확정된 체결 수량과 비용
        public long TotalCost { get; } // 수수료 포함 전체 예상 지출

        internal DiversifiedBuyPreview(MarketOrderError error, IReadOnlyList<DiversifiedBuyLeg> legs = null, long totalCost = 0) // 실패 또는 정상 계산 결과 생성
        {
            Error = error; // 입력·잔고·해금 검사 결과 저장
            Legs = legs ?? Array.Empty<DiversifiedBuyLeg>(); // 유효한 종목별 계획만 공개
            TotalCost = totalCost; // 총 사용 예산 기록
        }
    }

    public sealed partial class MarketAccount // 등급의 실제 분산 매수와 시장 분석
    {
        public bool CanUseDiversifiedBuy => Rank >= StockUnlockRank.C; // C등급의 분산 매수 기능 열기
        public bool CanUseAdvancedChart => Rank >= StockUnlockRank.B; // B등급의 산업 간 상관·보조지표 접근

        public DiversifiedBuyPreview PreviewDiversifiedBuy(long budget, IReadOnlyList<DiversifiedBuyTarget> targets) // 현재가와 목표 비중에 맞춘 가능 수량 계산
        {
            if (!CanUseDiversifiedBuy || !engine.IsOpen) // 거래할 수 있는 등급과 장중 상태 판단
            {
                return new DiversifiedBuyPreview(CanUseDiversifiedBuy ? MarketOrderError.MarketClosed : MarketOrderError.DiversifiedBuyLocked); // 등급과 시장 조건의 명확한 거절 사유
            }
            if (budget <= 0 || budget > Cash) // 전체 주문에 사용할 가용 현금 확인
            {
                return new DiversifiedBuyPreview(MarketOrderError.InsufficientCash); // 실제 가용 현금을 벗어난 요청 차단
            }
            if (targets == null || targets.Count < 2 || targets.Count > holdings.Length) // 둘 이상의 서로 다른 대상이 있는지 확인
            {
                return new DiversifiedBuyPreview(MarketOrderError.InvalidAllocation); // 분산에 필요한 종목 수 오류
            }

            var chosen = new HashSet<int>(); // 같은 종목이 중복되지 않도록 추적
            var weight = 0; // 목표 비중의 전체 합계
            foreach (var target in targets) // 주문 금액을 계산하기 전에 모든 입력 검증
            {
                if (target.Weight <= 0 || target.Weight > 100 || !chosen.Add(target.StockIndex)) // 잘못된 비중과 종목 중복 확인
                {
                    return new DiversifiedBuyPreview(MarketOrderError.InvalidAllocation); // 중복되거나 범위가 잘못된 비중 차단
                }
                if (!IsStockUnlocked(target.StockIndex)) // 기존 거래 가능 종목 해금과 인덱스 검증
                {
                    return new DiversifiedBuyPreview(MarketOrderError.StockLocked); // 잠긴 종목의 분산 매수 제한
                }
                weight += target.Weight; // 정확히 100%인지 확인할 비중 누적
            }
            if (weight != 100) // 일부 또는 중복된 예산 배분 차단
            {
                return new DiversifiedBuyPreview(MarketOrderError.InvalidAllocation); // 합계가 100%여야 체결 가능
            }

            var legs = new List<DiversifiedBuyLeg>(targets.Count); // 사전 검증한 각 종목의 매수 계획
            var total = 0L; // 전체 거래 후 지출할 실제 금액
            foreach (var target in targets) // 목표 비중별로 가용 예산과 수수료 반영
            {
                var allocation = decimal.Floor(budget * (target.Weight / 100m)); // 요청한 예산에서 해당 종목이 쓸 원 단위 최대값
                var shares = (int)Math.Min(int.MaxValue, decimal.Floor(allocation / (engine.Quotes[target.StockIndex].Price * (1m + FeeRate)))); // 수수료를 포함해 살 수 있는 정수 수량
                if (shares == 0) // 목표 종목을 한 주도 살 수 없는지 확인
                {
                    return new DiversifiedBuyPreview(MarketOrderError.InsufficientCash); // 일부 종목만 자동 매수하지 않고 전체 계획 거절
                }
                var order = PreviewMarketOrder(OrderSide.Buy, target.StockIndex, shares); // 실제 체결 수수료와 종목 조건 재사용
                if (order.Error != MarketOrderError.None) // 현재 시세와 비용 검증 실패 확인
                {
                    return new DiversifiedBuyPreview(order.Error); // 정상 계산한 전체 계획에서만 체결 가능
                }
                var cost = order.Amount + order.Fee; // 현재가와 원 단위 수수료의 합계
                legs.Add(new DiversifiedBuyLeg(target.StockIndex, shares, cost)); // 확정할 종목과 수량 및 지출 기록
                total += cost; // 전량 주문의 결산 예상 금액
            }
            return new DiversifiedBuyPreview(MarketOrderError.None, legs.AsReadOnly(), total); // 변경되지 않는 계획과 주문 가능 결과
        }

        public DiversifiedBuyPreview ExecuteDiversifiedBuy(long budget, IReadOnlyList<DiversifiedBuyTarget> targets, bool confirmed = false) // 확인한 묶음의 모든 주문을 같은 틱에서 실행
        {
            if (engine.IsUpdating) // 가격과 정산을 처리하는 중의 재진입 검사
            {
                return new DiversifiedBuyPreview(MarketOrderError.MarketClosed); // 중간 시세를 기준으로 자산 변경 차단
            }
            var plan = PreviewDiversifiedBuy(budget, targets); // 최신 시세 전체를 공통 계좌 경로로 재검증
            if (plan.Error != MarketOrderError.None) // 하나라도 체결할 수 없는 묶음 확인
            {
                return plan; // 미리보기만 반환하고 일부 체결 차단
            }
            if (!confirmed) // 전체 매수 비용 확인 여부 확인
            {
                return new DiversifiedBuyPreview(MarketOrderError.ConfirmationRequired, plan.Legs, plan.TotalCost); // 모든 종목을 동시에 승인할 수 있는 확인 상태
            }
            foreach (var leg in plan.Legs) // 정해진 가격으로 배분한 주식을 순서대로 매수
            {
                ExecuteMarketOrder(OrderSide.Buy, leg.StockIndex, leg.Shares, confirmed: true); // 실제 시장가 수수료·체결 원장 반영
            }
            return plan; // 같은 틱에서 체결한 종목 계획 제공
        }

        internal double? GetIndustryCorrelation(int firstStock, int secondStock) // B등급의 해금된 산업 간 장중 수익률 상관
        {
            if (!CanUseAdvancedChart || !IsStockUnlocked(firstStock) || !IsStockUnlocked(secondStock)) // 등급·해금 조건을 충족한 종목만 비교
            {
                return null; // 잠긴 정보나 선택되지 않은 종목의 계산 차단
            }
            return MarketChartAnalytics.GetCorrelation(engine.GetCandles(firstStock), engine.GetCandles(secondStock)); // 같은 거래일의 가격 봉을 실제로 비교
        }
    }
}
