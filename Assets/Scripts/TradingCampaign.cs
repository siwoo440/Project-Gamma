using System; // 정산 변경 알림과 정수 원 단위 계산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct DailySettlement // 한 거래일의 자산 변화와 정산 결과
    {
        public int Day { get; } // 정산한 거래일 번호
        public long MarketChange { get; } // 비용 차감 전 총평가액 변화
        public long LivingCostPaid { get; } // 실제 지출한 당일 생활비
        public long InterestPaid { get; } // 실제 지출한 당일 이자
        public long DailyChange => MarketChange - LivingCostPaid - InterestPaid; // 비용을 포함한 당일 순변동
        public long ClosingValue { get; } // 실제 비용 차감 후 총평가액

        internal DailySettlement(int day, long marketChange, long livingCostPaid, long interestPaid, long closingValue) // 마감 정산 기록 생성
        {
            Day = day; // 해당 거래일 저장
            MarketChange = marketChange; // 비용 차감 전 자산 변화 저장
            LivingCostPaid = livingCostPaid; // 실제 생활비 지출 저장
            InterestPaid = interestPaid; // 실제 이자 지출 저장
            ClosingValue = closingValue; // 정산 이후 최종 자산 저장
        }
    }

    public sealed class TradingCampaign // 20거래일 프로토타입과 정산 흐름
    {
        public const int TradingDayLimit = 20; // 프로토타입의 마지막 거래일
        public const int InterestDueDay = 5; // 첫 달 이자 납부 가능 마지막 거래일
        public const long DailyLivingCost = 30000; // 하루 마감 시 적용할 생활비
        private long previousClosingValue; // 전일 비용 차감 후 총평가액

        public MarketEngine Engine { get; } // 거래일이 바뀌어도 유지되는 시장 엔진
        public MarketAccount Account { get; } // 현금과 보유 주식을 유지하는 계좌
        public int TradingDay { get; private set; } = 1; // 현재 거래일 번호
        public long DebtBalance { get; } = 50000000; // 보통 난이도 시작 채무 원금
        public long MonthlyInterest => (long)(DebtBalance * 0.015m); // 첫 달의 이자액
        public long NetAssets => Account.GetAccountValue() - DebtBalance; // 현재 총평가액에서 채무 원금을 뺀 값
        public bool InterestPaid { get; private set; } // 첫 달 이자 고지서 완납 상태
        public bool InterestOverdue => !InterestPaid && TradingDay > InterestDueDay; // 납부 기간이 지난 미납 상태
        public bool InterestPaymentAvailable => !Engine.IsOpen && !InterestPaid && !InterestOverdue; // 정산 화면의 임시 이자 납부 조건
        public bool IsComplete => !Engine.IsOpen && TradingDay == TradingDayLimit; // 마지막 장까지 정산한 상태
        public DailySettlement LastSettlement { get; private set; } // 가장 최근에 마감한 거래일 기록
        public event Action Changed; // 시장 상태와 정산 변경 후의 화면 알림

        public TradingCampaign(int seed) : this(new MarketEngine(seed)) // 실제 씬용 시드 기반 캠페인 생성
        {
        }

        internal TradingCampaign(MarketEngine engine) // 시장 엔진과 거래 계좌 연결
        {
            Engine = engine ?? throw new ArgumentNullException(nameof(engine)); // 유효한 시장 엔진 사용
            Account = new MarketAccount(Engine); // 첫 거래일의 플레이어 계좌 생성
            previousClosingValue = Account.GetAccountValue(); // 첫 정산의 기준 자산 저장
            Engine.Ticked += OnMarketTick; // 마지막 틱의 정산과 화면 갱신 연결
        }

        public bool TryStartNextDay() // 정산 이후 다음 거래일 열기
        {
            if (IsComplete || !Engine.TryOpenNextTradingDay()) // 마지막 거래일이나 개장 중 진행 요청 거절
            {
                return false; // 현재 거래일 유지
            }
            TradingDay++; // 거래일 번호 증가
            Changed?.Invoke(); // 새 날짜와 시가를 화면에 전달
            return true; // 다음 거래일 개장 성공
        }

        public bool TryPayInterest() // 정산 화면에서 첫 달 이자 납부
        {
            var interest = MonthlyInterest; // 이번 고지서의 납부 금액
            if (!InterestPaymentAvailable || !Account.TryDebit(interest)) // 납부 기간과 사용 가능 현금 확인
            {
                return false; // 계좌 또는 고지서 변경 없이 납부 중단
            }
            InterestPaid = true; // 같은 이자 고지서의 반복 차감 방지
            previousClosingValue = Account.GetAccountValue(); // 이자를 반영한 다음 날의 기준 평가액
            LastSettlement = new DailySettlement(TradingDay, LastSettlement.MarketChange, LastSettlement.LivingCostPaid, interest, previousClosingValue); // 실제 이자 지출을 당일 정산에 포함
            Changed?.Invoke(); // 납부 이후 잔고와 정산 화면 갱신
            return true; // 첫 달 이자 납부 완료
        }

        private void OnMarketTick() // 시장 틱 이후 정산과 화면 갱신
        {
            if (!Engine.IsOpen) // 거래일의 마지막 15시 30분 틱 확인
            {
                var marketChange = Account.GetAccountValue() - previousClosingValue; // 전일 정산 대비 비용 전 시장 손익
                var livingCost = Account.TryDebit(DailyLivingCost) ? DailyLivingCost : 0L; // 보유 현금으로 생활비 차감 시도
                previousClosingValue = Account.GetAccountValue(); // 비용 차감 이후 종가 기준 자산 저장
                LastSettlement = new DailySettlement(TradingDay, marketChange, livingCost, 0L, previousClosingValue); // 현재 거래일의 정산 결과 기록
            }
            Changed?.Invoke(); // 시세와 정산이 반영된 화면 상태 알림
        }
    }
}
