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

    public enum TradingPhase // 거래일의 생활·시장 상태
    {
        Morning, // 개장 전 아침 생활
        Trading, // 시장 개장과 장중 거래
        Evening, // 폐장 후 정산 및 저녁 생활
        Complete // 마지막 거래일 정산 완료
    }

    public sealed class TradingCampaign // 20거래일의 생활 시간과 시장 진행
    {
        public const int TradingDayLimit = 20; // 프로토타입의 마지막 거래일
        public const int InterestDueDay = 5; // 첫 달 이자 납부 가능 마지막 거래일
        public const long DailyLivingCost = 30000; // 하루 마감 시 적용할 생활비
        private const int MorningWakeMinute = 7 * 60; // 정상 취침 후 07시 기상
        private const int LateWakeMinute = 10 * 60; // 자정에 자동 취침한 다음 날의 기상
        private const int MidnightMinute = 24 * 60; // 강제 취침 경계
        private int livingMinute = MorningWakeMinute; // 장중 외의 게임 시각
        private long previousClosingValue; // 전일 비용 차감 후 총평가액

        public MarketEngine Engine { get; } // 거래일이 바뀌어도 유지되는 시장 엔진
        public MarketAccount Account { get; } // 현금과 보유 주식을 유지하는 계좌
        public int TradingDay { get; private set; } = 1; // 현재 거래일 번호
        public TimeSpan TimeOfDay => TimeSpan.FromMinutes(CurrentMinute); // 방과 투자 창의 공통 시각
        public bool LateWake { get; private set; } // 강제 취침 다음 날의 늦은 기상
        public TradingPhase Phase => IsComplete ? TradingPhase.Complete : Engine.IsOpen ? TradingPhase.Trading : livingMinute < MarketEngine.OpeningMinute ? TradingPhase.Morning : TradingPhase.Evening; // 현재 생활 또는 시장 구간
        public long DebtBalance { get; } = 50000000; // 보통 난이도 시작 채무 원금
        public long MonthlyInterest => (long)(DebtBalance * 0.015m); // 첫 달의 이자액
        public long NetAssets => Account.GetAccountValue() - DebtBalance; // 현재 총평가액에서 채무 원금을 뺀 값
        public bool InterestPaid { get; private set; } // 첫 달 이자 고지서 완납 상태
        public bool InterestOverdue => !InterestPaid && TradingDay > InterestDueDay; // 납부 기간이 지난 미납 상태
        public bool InterestPaymentAvailable => LastSettlement.Day == TradingDay && !InterestPaid && !InterestOverdue; // 당일 정산이 끝난 뒤의 임시 이자 납부 조건
        public bool IsComplete => TradingDay == TradingDayLimit && LastSettlement.Day == TradingDay; // 마지막 장까지 정산한 상태
        public DailySettlement LastSettlement { get; private set; } // 가장 최근에 마감한 거래일 기록
        public event Action Changed; // 시장 상태와 정산 변경 후의 화면 알림

        private int CurrentMinute => Engine.IsOpen ? Engine.TradingMinute : livingMinute; // 장중에는 시장 시각, 생활 중에는 행동 시각 사용

        public TradingCampaign(int seed) : this(new MarketEngine(seed, startOpen: false)) // 실제 씬의 첫 아침 준비
        {
        }

        internal TradingCampaign(MarketEngine engine) // 시장 엔진과 거래 계좌 연결
        {
            Engine = engine ?? throw new ArgumentNullException(nameof(engine)); // 유효한 시장 엔진 사용
            Account = new MarketAccount(Engine); // 첫 거래일의 플레이어 계좌 생성
            previousClosingValue = Account.GetAccountValue(); // 첫 정산의 기준 자산 저장
            Engine.Ticked += OnMarketTick; // 마지막 틱의 정산과 화면 갱신 연결
        }

        public void AdvanceRealTime(double elapsedSeconds) // 장중의 실시간 프레임을 공통 시계에 반영
        {
            var minute = CurrentMinute; // 프레임 진행 전 표시 시각
            var tick = Engine.TickCount; // 틱 알림의 중복 확인용 시작 번호
            Engine.Advance(elapsedSeconds); // 개장 중에만 현재 프레임 시간 누적
            if (Engine.TickCount == tick && CurrentMinute != minute) // 새 봉 없이 시각의 분만 바뀐 경우 확인
            {
                Changed?.Invoke(); // 중간 분의 공통 시각 갱신
            }
        }

        public bool AdvanceMinutes(int minutes) // 방 행동의 소요 시간을 장중과 생활 시간에 적용
        {
            if (minutes <= 0 || IsComplete || Engine.IsUpdating) // 유효하지 않은 시간이나 정산 종료 상태 확인
            {
                return false; // 현재 시각과 시장 유지
            }
            var start = CurrentMinute; // 행동 직전 게임 시각
            var target = (int)Math.Min((long)start + minutes, MidnightMinute); // 자정을 넘지 않는 행동 종료 시각
            if (start < MarketEngine.OpeningMinute && target >= MarketEngine.OpeningMinute) // 아침 행동 중 개장 시각 통과 확인
            {
                Engine.TryOpenTradingDay(); // 첫 시가 또는 전일 종가 기준 갭 공개
                start = MarketEngine.OpeningMinute; // 시장에 반영할 시간의 시작점
            }
            if (Engine.IsOpen) // 행동 중 거래 시간이 있는 경우 확인
            {
                Engine.AdvanceGameMinutes(Math.Min(target, MarketEngine.ClosingMinute) - start); // 15시 30분까지 필요한 시장 틱 진행
            }
            if (!Engine.IsOpen && !IsComplete) // 아침 또는 정산 이후의 생활 시각 확인
            {
                livingMinute = target; // 생활 시간의 시각 이동
                if (livingMinute == MidnightMinute) // 자정까지 정상 취침하지 않은 경우 확인
                {
                    BeginNextDay(lateWake: true); // 시장이 여섯 틱 진행된 뒤 기상
                    return true; // 다음 날 기상으로 행동 종료
                }
            }
            Changed?.Invoke(); // 행동 후 최종 시각과 시장 상태 갱신
            return true; // 시간 행동 진행 성공
        }

        public bool TrySleep() // 저녁의 수동 취침으로 다음 거래일 아침 시작
        {
            if (Phase != TradingPhase.Evening || Engine.IsUpdating) // 저녁 생활 시간에만 취침 허용
            {
                return false; // 현재 거래일 유지
            }
            BeginNextDay(lateWake: false); // 다음 날 07시의 방으로 이동
            return true; // 정상 취침 완료
        }

        private void BeginNextDay(bool lateWake) // 계좌를 유지한 채 다음 날짜와 기상 상태 설정
        {
            TradingDay++; // 다음 거래일 번호 적용
            LateWake = lateWake; // 당일 늦은 기상 안내 여부 기록
            livingMinute = MorningWakeMinute; // 새 날짜의 아침 초기값
            if (lateWake) // 자정 강제 취침 이후의 늦잠 확인
            {
                Engine.TryOpenTradingDay(); // 잠든 동안 09시 시장 개장
                Engine.AdvanceGameMinutes(LateWakeMinute - MarketEngine.OpeningMinute); // 기상 전 60분과 여섯 틱 처리
            }
            Changed?.Invoke(); // 다음 아침 또는 늦잠 이후 장중 시각 공개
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
                livingMinute = MarketEngine.ClosingMinute; // 마지막 10분봉에서 저녁 시각으로 연결
                var marketChange = Account.GetAccountValue() - previousClosingValue; // 전일 정산 대비 비용 전 시장 손익
                var livingCost = Account.TryDebit(DailyLivingCost) ? DailyLivingCost : 0L; // 보유 현금으로 생활비 차감 시도
                previousClosingValue = Account.GetAccountValue(); // 비용 차감 이후 종가 기준 자산 저장
                LastSettlement = new DailySettlement(TradingDay, marketChange, livingCost, 0L, previousClosingValue); // 현재 거래일의 정산 결과 기록
            }
            Changed?.Invoke(); // 시세와 정산이 반영된 화면 상태 알림
        }
    }
}
