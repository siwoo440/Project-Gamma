using System; // 정산 변경 알림과 정수 원 단위 계산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct DailySettlement // 한 거래일의 자산 변화와 정산 결과
    {
        public int Day { get; } // 정산한 거래일 번호
        public long MarketChange { get; } // 비용 차감 전 총평가액 변화
        public long LivingCostPaid { get; } // 실제 지출한 당일 생활비
        public long InterestPaid { get; } // 실제 지출한 당일 이자
        public long ForcedSaleLoss { get; } // 강제 매도가 낮은 단가와 비용으로 줄인 평가액
        public long DailyChange => MarketChange - LivingCostPaid - InterestPaid - ForcedSaleLoss; // 모든 비용을 포함한 당일 순변동
        public long ClosingValue { get; } // 실제 비용 차감 후 총평가액

        internal DailySettlement(int day, long marketChange, long livingCostPaid, long interestPaid, long closingValue, long forcedSaleLoss = 0) // 마감 정산과 이자 납부 기록 생성
        {
            Day = day; // 해당 거래일 저장
            MarketChange = marketChange; // 비용 차감 전 자산 변화 저장
            LivingCostPaid = livingCostPaid; // 실제 생활비 지출 저장
            InterestPaid = interestPaid; // 실제 이자 지출 저장
            ForcedSaleLoss = forcedSaleLoss; // 강제 매도 과정에서의 평가액 감소 기록
            ClosingValue = closingValue; // 정산 이후 최종 자산 저장
        }
    }

    public enum TradingPhase // 거래일의 생활·시장 상태
    {
        Trading, // 시장 개장과 장중 거래
        Evening, // 폐장 후 정산 및 저녁 생활
        Complete // 마지막 거래일 정산 완료
    }

    public sealed class TradingCampaign // 20거래일의 생활 시간과 시장 진행
    {
        public const int TradingDayLimit = 20; // 프로토타입의 마지막 거래일
        public const int TradingDaysPerMonth = 21; // 이자 회계에 사용하는 한 달의 거래일 수
        public const int InterestDueDay = 5; // 매월 이자 납부 가능 마지막 거래일
        public const long DailyLivingCost = 30000; // 하루 마감 시 적용할 생활비
        private const int LateWakeMinute = 10 * 60; // 자정에 자동 취침한 다음 날의 기상
        private const int MidnightMinute = 24 * 60; // 강제 취침 경계
        private readonly int tradingDayLimit; // 캠페인에서 허용하는 마지막 거래일
        private int livingMinute = MarketEngine.ClosingMinute; // 장 마감 이후의 게임 시각
        private long previousClosingValue; // 전일 비용 차감 후 총평가액
        private bool interestMissed; // 이번 달 연체가 이미 기록된 상태

        public MarketEngine Engine { get; } // 거래일이 바뀌어도 유지되는 시장 엔진
        public MarketAccount Account { get; } // 현금과 보유 주식을 유지하는 계좌
        public int TradingDay => Engine.TradingDay; // 시세와 체결이 공유하는 현재 거래일
        public TimeSpan TimeOfDay => TimeSpan.FromMinutes(CurrentMinute); // 방과 투자 창의 공통 시각
        public bool LateWake { get; private set; } // 강제 취침 다음 날의 늦은 기상
        public TradingPhase Phase => IsComplete ? TradingPhase.Complete : Engine.IsOpen ? TradingPhase.Trading : TradingPhase.Evening; // 현재 생활 또는 시장 구간
        public long DebtBalance { get; } = 50000000; // 보통 난이도 시작 채무 원금
        public int Month => (TradingDay - 1) / TradingDaysPerMonth + 1; // 첫 달부터 현재의 월 번호
        public int DayOfMonth => (TradingDay - 1) % TradingDaysPerMonth + 1; // 월별 이자 납부 기간 계산용 거래일
        public int ConsecutiveOverdue { get; private set; } // 미납한 연속 월수
        public int LivingCostMissedStreak { get; private set; } // 생활비를 차감하지 못한 연속 거래일 수
        public long TotalInterestPaid { get; private set; } // 시작부터 실제로 납부한 이자 합계
        public long MonthlyInterest => (long)Math.Round(DebtBalance * 0.015m * (1m + InterestSurchargeCount * 0.10m), MidpointRounding.AwayFromZero); // 원금의 월 이자와 이전 연체 가산
        public int InterestSurchargeCount { get; private set; } // 이번 달 이자에 적용하는 이전 연체 월수
        public long NetAssets => Account.GetAccountValue() - DebtBalance; // 현재 총평가액에서 채무 원금을 뺀 값
        public bool InterestPaid { get; private set; } // 이번 달 이자 고지서 완납 상태
        public bool InterestOverdue => interestMissed; // 이번 달 고지서의 연체 처리 여부
        public bool InterestPaymentAvailable => LastSettlement.Day == TradingDay && !InterestPaid && !InterestOverdue && DayOfMonth <= InterestDueDay && MonthlyInterest > 0; // 정산 후 납부 기간 안의 미납 고지서 확인
        public bool IsComplete => TradingDay == tradingDayLimit && LastSettlement.Day == TradingDay; // 마지막 장까지 정산한 상태
        public DailySettlement LastSettlement { get; private set; } // 가장 최근에 마감한 거래일 기록
        public event Action Changed; // 시장 상태와 정산 변경 후의 화면 알림

        private int CurrentMinute => Engine.IsOpen ? Engine.TradingMinute : livingMinute; // 장중에는 시장 시각, 생활 중에는 행동 시각 사용

        public TradingCampaign(int seed) : this(new MarketEngine(seed)) // 첫날 09시 개장 상태로 캠페인 시작
        {
        }

        internal TradingCampaign(MarketEngine engine, int dayLimit = TradingDayLimit) // 시장 엔진과 기간을 거래 계좌에 연결
        {
            Engine = engine ?? throw new ArgumentNullException(nameof(engine)); // 유효한 시장 엔진 사용
            tradingDayLimit = dayLimit > 0 ? dayLimit : throw new ArgumentOutOfRangeException(nameof(dayLimit)); // 양수인 최대 거래일만 사용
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
            if (Engine.IsOpen) // 행동 중 거래 시간이 있는 경우 확인
            {
                Engine.AdvanceGameMinutes(Math.Min(target, MarketEngine.ClosingMinute) - start); // 15시 30분까지 필요한 시장 틱 진행
            }
            if (!Engine.IsOpen && !IsComplete) // 마감 이후의 생활 시각 확인
            {
                livingMinute = target; // 생활 시간의 시각 이동
                if (livingMinute == MidnightMinute) // 자정까지 정상 취침하지 않은 경우 확인
                {
                    return TryBeginNextDay(lateWake: true); // 시장이 여섯 틱 진행된 뒤 기상
                }
            }
            Changed?.Invoke(); // 행동 후 최종 시각과 시장 상태 갱신
            return true; // 시간 행동 진행 성공
        }

        public bool TrySleep() // 저녁의 수동 취침으로 다음 거래일 개장
        {
            if (Phase != TradingPhase.Evening || Engine.IsUpdating) // 저녁 생활 시간에만 취침 허용
            {
                return false; // 현재 거래일 유지
            }
            return TryBeginNextDay(lateWake: false); // 정상 취침 후 다음 날 09시 개장
        }

        private bool TryBeginNextDay(bool lateWake) // 계좌를 유지한 채 다음 날짜와 개장 상태 설정
        {
            if (!Engine.TryOpenNextTradingDay()) // 시세 갱신 중 기존 날짜 변경 방지
            {
                return false; // 기존 거래일 유지
            }
            LateWake = lateWake; // 당일 늦은 기상 안내 여부 기록
            if (DayOfMonth == 1) // 새 달 첫 거래일 확인
            {
                InterestSurchargeCount = ConsecutiveOverdue; // 이전 연체 횟수를 이 달 고지서에만 반영
                InterestPaid = false; // 새 달의 별도 고지서 생성
                interestMissed = false; // 새 납부 기간 시작
            }
            else if (DayOfMonth == InterestDueDay + 1 && !InterestPaid) // 납부 기한이 끝난 미납 고지서 확인
            {
                RegisterOverdueInterest(); // 같은 달 연체를 한 번 기록
            }
            Account.FillOpeningReservations(); // 첫 틱이나 늦잠 시세보다 먼저 시가로 예약 체결
            if (lateWake) // 자정 강제 취침 이후의 늦잠 확인
            {
                Engine.AdvanceGameMinutes(LateWakeMinute - MarketEngine.OpeningMinute); // 기상 전 60분과 여섯 틱 처리
            }
            Changed?.Invoke(); // 다음 날 개장 또는 늦잠 이후 장중 시각 공개
            return true; // 날짜와 시장 전환 완료
        }

        public MarketOrderPreview PreviewReservedOrder(OrderSide side, int stockIndex, int quantity) => IsComplete ? new MarketOrderPreview(MarketOrderError.ReservationFinalDay) : Account.PreviewReservedOrder(side, stockIndex, quantity); // 다음 거래일과 계좌 접수 조건 확인

        public MarketOrderPreview PlaceReservedOrder(OrderSide side, int stockIndex, int quantity, out long id) // 다음 거래일 예약 접수와 화면 갱신
        {
            id = 0; // 접수하지 않은 주문의 기본값
            if (IsComplete) // 마지막 거래일 이후 접수 차단
            {
                return new MarketOrderPreview(MarketOrderError.ReservationFinalDay); // 준비금을 묶지 않고 거절
            }
            var result = Account.PlaceReservedOrder(side, stockIndex, quantity, out id); // 준비금과 다음 개장 주문 기록
            if (result.Error == MarketOrderError.None) // 실제 예약된 주문만 알림
            {
                Changed?.Invoke(); // 가용 자산과 대기 목록 갱신
            }
            return result; // 접수 결과와 번호 전달
        }

        public bool CancelReservedOrder(long id) // 개별 예약 취소와 화면 갱신
        {
            if (!Account.CancelReservedOrder(id)) // 남아 있는 대기 주문인지 확인
            {
                return false; // 자산을 변경하지 않은 취소 실패
            }
            Changed?.Invoke(); // 반환된 준비금과 수량 표시
            return true; // 선택한 예약 한 건만 취소
        }

        public bool TryPayInterest() // 정산 화면에서 이번 달 이자 납부
        {
            if (!InterestPaymentAvailable) // 납부 기간과 동일 고지서의 중복 결제 확인
            {
                return false; // 아직 가능한 납부가 없는 상태
            }
            var interest = MonthlyInterest; // 이번 고지서의 납부 금액
            var before = Account.TotalValue; // 이자와 강제 매도를 차감하기 전 평가액
            var timestamp = new TradeTimestamp(TradingDay, CurrentMinute); // 은행 업무에 걸린 시각을 포함한 강제 체결 기록
            Account.RaiseCashByLiquidation(interest, timestamp); // 가용 주식 중 평가액이 큰 종목부터 부족액 충당
            if (Account.Cash < interest && Account.ReservedOrders.Count > 0) // 가용 주식으로도 부족하고 묶인 자산이 있는 경우 확인
            {
                Account.ReleaseAllReservations(); // 더 이상 유지할 수 없는 예약을 취소하고 자산 반환
                Account.RaiseCashByLiquidation(interest, timestamp); // 새로 풀린 주식을 필요한 만큼 강제 매도
            }
            var forcedSaleLoss = before - Account.TotalValue; // 이자 차감 전 강제 매도만의 평가액 감소
            var paid = Account.TryDebit(interest); // 마련한 현금으로 고지서 전액 납부 시도
            if (paid) // 고지서 전액을 납부한 상태 확인
            {
                InterestPaid = true; // 같은 이자 고지서의 반복 결제 방지
                ConsecutiveOverdue = 0; // 납부 성공으로 연속 연체 횟수 초기화
                TotalInterestPaid += interest; // 실제 이자 납부 금액 누적
            }
            else // 강제 매도 후에도 이자 전액 미달
            {
                RegisterOverdueInterest(); // 같은 월의 미수납을 한 번 기록
            }
            previousClosingValue = Account.TotalValue; // 강제 체결과 이자 수납 이후의 실제 자산 저장
            LastSettlement = new DailySettlement(TradingDay, LastSettlement.MarketChange, LastSettlement.LivingCostPaid, paid ? interest : 0L, previousClosingValue, forcedSaleLoss); // 비용을 당일 정산과 총평가액에 함께 반영
            Changed?.Invoke(); // 잔고·고지서·거래 내역 변경을 한 번 알림
            return paid; // 신청 결과가 전액 납부인지 전달
        }

        private void RegisterOverdueInterest() // 미납 월에 연체 횟수 한 번 추가
        {
            if (!interestMissed) // 이미 해당 월의 미납을 기록했는지 확인
            {
                interestMissed = true; // 이번 고지서의 연체 처리 표시
                ConsecutiveOverdue++; // 다음 달 이자 가산에 쓸 연속 연체 수
            }
        }

        private void OnMarketTick() // 시장 틱 이후 정산과 화면 갱신
        {
            if (!Engine.IsOpen) // 거래일의 마지막 15시 30분 틱 확인
            {
                livingMinute = MarketEngine.ClosingMinute; // 마지막 10분봉에서 저녁 시각으로 연결
                var marketChange = Account.GetAccountValue() - previousClosingValue; // 전일 정산 대비 비용 전 시장 손익
                var livingCost = Account.TryDebit(DailyLivingCost) ? DailyLivingCost : 0L; // 보유 현금으로 생활비 차감 시도
                LivingCostMissedStreak = livingCost == 0 ? LivingCostMissedStreak + 1 : 0; // 생활비의 연속 미납 여부 갱신
                previousClosingValue = Account.GetAccountValue(); // 비용 차감 이후 종가 기준 자산 저장
                LastSettlement = new DailySettlement(TradingDay, marketChange, livingCost, 0L, previousClosingValue); // 현재 거래일의 정산 결과 기록
            }
            Changed?.Invoke(); // 시세와 정산이 반영된 화면 상태 알림
        }
    }
}
