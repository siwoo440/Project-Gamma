using System; // 보유 기간의 시간 단위
using System.Collections.Generic; // 변경을 제한한 체결 원장

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum MarketTradeKind // 체결을 발생시킨 경로
    {
        Market, // 장중 시장가 체결
        OpeningReservation, // 예약 주문의 개장 체결
        ForcedSale, // 부족한 납부액 충당을 위한 강제 매도
        Limit // 지정 가격 조건에 맞춘 시장 체결
    }

    public readonly struct TradeTimestamp // 게임 내 체결 거래일과 시각
    {
        public int Day { get; } // 첫날부터의 거래일 번호
        public int Minute { get; } // 자정부터 경과한 분
        public TimeSpan TimeOfDay => TimeSpan.FromMinutes(Minute); // 화면 표기를 위한 시각

        internal TradeTimestamp(int day, int minute) // 거래 시각 기록 생성
        {
            Day = day; // 거래일 번호 보존
            Minute = minute; // 틱 사이를 포함한 당시 시각 보존
        }

        internal int MinutesAfter(TradeTimestamp earlier) => (Day - earlier.Day) * 1440 + Minute - earlier.Minute; // 두 거래일 시각의 차이
    }

    public readonly struct PortfolioPosition // 한 종목의 현재 보유 현황
    {
        public long Quantity { get; } // 예약 매도분을 포함한 실제 주식 수
        public int UnitPrice { get; } // 조회 시점의 현재가
        public long CostBasis { get; } // 남은 수량에 배정된 매입 원가
        public TradeTimestamp FirstBought { get; } // 현재 보유 기간의 첫 매수 시각
        public decimal AverageCost => Quantity == 0 ? 0m : CostBasis / (decimal)Quantity; // 수수료를 포함한 평균단가
        public long Value => Quantity * UnitPrice; // 조회 시점의 주식 평가액
        public long UnrealizedProfit => Value - CostBasis; // 매도 전 평가 손익

        internal PortfolioPosition(long quantity, int unitPrice, long costBasis, TradeTimestamp firstBought) // 계좌와 현재 시세의 보유 정보 결합
        {
            Quantity = quantity; // 보유 주식 수 복사
            UnitPrice = unitPrice; // 현재가 복사
            CostBasis = costBasis; // 남은 원가 복사
            FirstBought = firstBought; // 최초 매수 기록 복사
        }
    }

    public readonly struct MarketTrade // 실제로 자산이 이동한 거래 한 건
    {
        public TradeTimestamp Timestamp { get; } // 주문 접수가 아닌 실제 체결 시각
        public MarketTradeKind Kind { get; } // 장중 또는 개장 체결 구분
        public OrderSide Side { get; } // 매수 또는 매도
        public int StockIndex { get; } // 종목 목록의 고정 번호
        public int Quantity { get; } // 실제 체결 주식 수
        public int UnitPrice { get; } // 실제 주당 체결가
        public long Fee { get; } // 체결 수수료
        public long Tax { get; } // 매도의 양도소득세
        public long RealizedProfit { get; } // 매도의 비용 차감 후 손익
        public int HoldingMinutes { get; } // 매도한 포지션의 최초 매수 이후 경과

        internal MarketTrade(TradeTimestamp timestamp, MarketTradeKind kind, OrderSide side, int stockIndex, int quantity, MarketOrderPreview execution, int holdingMinutes) // 체결 시점의 주문과 비용 보존
        {
            Timestamp = timestamp; // 체결 시각 저장
            Kind = kind; // 체결 경로 저장
            Side = side; // 매매 방향 저장
            StockIndex = stockIndex; // 실제 거래 종목 저장
            Quantity = quantity; // 체결 수량 저장
            UnitPrice = execution.UnitPrice; // 최종 단가 저장
            Fee = execution.Fee; // 최종 수수료 저장
            Tax = execution.Tax; // 최종 세금 저장
            RealizedProfit = execution.RealizedProfit; // 매도 손익 저장
            HoldingMinutes = holdingMinutes; // 매도 보유 기간 저장
        }
    }

    public sealed partial class MarketAccount // 계좌의 보유 현황과 체결 원장
    {
        private readonly TradeTimestamp[] firstPurchases; // 종목별 현재 보유 기간의 시작
        private readonly List<MarketTrade> trades = new List<MarketTrade>(); // 실제 체결 순서의 거래 기록

        public IReadOnlyList<MarketTrade> TradeHistory { get; } // 읽기 전용 전체 거래 내역
        public long TotalValue => GetAccountValue(); // 가용 현금·예약 현금·주식 평가액 합계
        public PortfolioPosition GetPosition(int stockIndex) => new PortfolioPosition(holdings[stockIndex], engine.Quotes[stockIndex].Price, positionCost[stockIndex], firstPurchases[stockIndex]); // 종목별 보유 요약 조회
    }
}
