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
        public long PrincipalPaid { get; } // 해당 거래일에 상환한 채무 원금
        public long ItemPurchases { get; } // 현금으로 결제한 당일 아이템 구입비
        public long RescueGrant { get; } // 쉬움 파산 직전 지급한 구제금
        public long DailyChange => MarketChange - LivingCostPaid - InterestPaid - ForcedSaleLoss - PrincipalPaid - ItemPurchases + RescueGrant; // 지출과 구제금을 포함한 당일 평가액 변동
        public long ClosingValue { get; } // 실제 비용 차감 후 총평가액

        internal DailySettlement(int day, long marketChange, long livingCostPaid, long interestPaid, long closingValue, long forcedSaleLoss = 0, long principalPaid = 0, long itemPurchases = 0, long rescueGrant = 0) // 마감 정산과 입출금 기록 생성
        {
            Day = day; // 해당 거래일 저장
            MarketChange = marketChange; // 비용 차감 전 자산 변화 저장
            LivingCostPaid = livingCostPaid; // 실제 생활비 지출 저장
            InterestPaid = interestPaid; // 실제 이자 지출 저장
            ForcedSaleLoss = forcedSaleLoss; // 강제 매도 과정에서의 평가액 감소 기록
            PrincipalPaid = principalPaid; // 이자와 분리한 채무 원금 상환액 기록
            ItemPurchases = itemPurchases; // 실제 아이템 구입액 분리
            RescueGrant = rescueGrant; // 거래 이익과 구제금 분리
            ClosingValue = closingValue; // 정산 이후 최종 자산 저장
        }
    }

    public enum TradingPhase // 거래일의 생활·시장 상태
    {
        Trading, // 시장 개장과 장중 거래
        Evening, // 폐장 후 정산 및 저녁 생활
        Complete // 마지막 거래일 정산 완료
    }

    public sealed partial class TradingCampaign // 캠페인의 생활 시간과 시장 및 상환 진행
    {
        public const int TradingDayLimit = 252; // 시작 채무 상환까지 허용하는 최대 거래일
        public const int TradingDaysPerMonth = 21; // 이자 회계에 사용하는 한 달의 거래일 수
        internal const int DemoTradingDays = 21; // Windows 데모에서 체험할 거래일 수
        public const int InterestDueDay = 5; // 매월 이자 납부 가능 마지막 거래일
        public const long DailyLivingCost = 30000; // 하루 마감 시 적용할 생활비
        public const long RepaymentUnit = 100000; // 부분 상환에 적용하는 원금 단위
        private const int BankruptcyGraceDays = 21; // 신규 플레이어 파산 유예 거래일
        private const int BankruptcyStreak = 3; // 파산 기준에 도달하는 연속 미납 횟수
        private const long EasyRescueGrant = 1000000L; // 쉬움 난이도의 1회 구제금
        private const int EarlyRepaymentDay = 126; // 조기 청산 엔딩을 받을 마지막 거래일
        private const long NetAssetFloor = -10000000L; // 연속 하회 시 파산 판정에 쓰는 순자산
        private const long TopInvestorNetAssets = 1000000000L; // 최고 투자자 엔딩의 순자산 기준
        private const int LateWakeMinute = 10 * 60; // 자정에 자동 취침한 다음 날의 기상
        private const int MidnightMinute = OutingCatalog.EndOfDayMinute; // 외출 일정과 공통인 강제 취침 경계
        private readonly int tradingDayLimit; // 캠페인에서 허용하는 마지막 거래일
        private readonly bool demoMode; // 현재 실행 파일의 데모 진행 제한
        private int livingMinute = MarketEngine.ClosingMinute; // 장 마감 이후의 게임 시각
        private long previousClosingValue; // 전일 비용 차감 후 총평가액
        private long principalDuringTrading; // 오늘 장중에 갚은 채무 원금 합계
        private int lowNetAssetsStreak; // 순자산이 위험 기준 이하인 연속 마감 횟수
        private bool interestMissed; // 이번 달 연체가 이미 기록된 상태
        private int easyRescueDay; // 구제금 지급 거래일과 재지급 방지 기록

        public CampaignDifficulty Difficulty => Engine.Difficulty; // 저장과 시세가 유지하는 선택 난이도
        public CampaignDifficultySettings DifficultySettings => Engine.DifficultySettings; // 이자와 시작 자산의 공통 설정
        public long BaseLivingCost => DifficultySettings.DailyLivingCost; // 난이도별 식사 할인 전 기본 생활비
        public MarketEngine Engine { get; } // 거래일이 바뀌어도 유지되는 시장 엔진
        public MarketAccount Account { get; } // 현금과 보유 주식을 유지하는 계좌
        public int TradingDay => Engine.TradingDay; // 시세와 체결이 공유하는 현재 거래일
        public TimeSpan TimeOfDay => TimeSpan.FromMinutes(CurrentMinute); // 방과 투자 창의 공통 시각
        public bool LateWake { get; private set; } // 강제 취침 다음 날의 늦은 기상
        public TradingPhase Phase => IsComplete ? TradingPhase.Complete : Engine.IsOpen ? TradingPhase.Trading : TradingPhase.Evening; // 현재 생활 또는 시장 구간
        public long DebtBalance { get; private set; } // 원금 상환액을 뺀 남은 채무
        public int LastTradingDay => tradingDayLimit; // 캠페인 개설 시 확정된 기간
        public CampaignResult Result { get; private set; } // 캠페인 종료 시 고정된 결산 정보
        public int Month => (TradingDay - 1) / TradingDaysPerMonth + 1; // 첫 달부터 현재의 월 번호
        public int DayOfMonth => (TradingDay - 1) % TradingDaysPerMonth + 1; // 월별 이자 납부 기간 계산용 거래일
        public int ConsecutiveOverdue { get; private set; } // 미납한 연속 월수
        public int LivingCostMissedStreak { get; private set; } // 생활비를 차감하지 못한 연속 거래일 수
        public long TotalInterestPaid { get; private set; } // 시작부터 실제로 납부한 이자 합계
        public long MonthlyInterest => CalculateInterest(InterestSurchargeCount) + CarriedDeferredInterest; // 현재 원금 이자와 연체 및 지난달 이월분 합산
        public int InterestSurchargeCount { get; private set; } // 이번 달 이자에 적용하는 이전 연체 월수
        public long NetAssets => Account.GetAccountValue() - DebtBalance; // 현재 총평가액에서 채무 원금을 뺀 값
        public bool InterestPaid { get; private set; } // 이번 달 이자 고지서 완납 상태
        public bool InterestOverdue => interestMissed; // 이번 달 고지서의 연체 처리 여부
        public bool InterestPaymentAvailable => !PlayActionsClosed && !InterestPaid && !InterestOverdue && !InterestDeferredThisMonth && DayOfMonth <= InterestDueDay && MonthlyInterest > 0; // 납부 기간 안의 미납 고지서 확인
        public bool IsComplete => Result.Outcome != CampaignOutcome.InProgress; // 상환·파산·만기 결산 완료
        public bool IsDemoLimitReached => demoMode && !IsComplete && AtDemoClosing; // 결말을 확정하지 않는 데모 마감 상태
        public DailySettlement LastSettlement { get; private set; } // 가장 최근에 마감한 거래일 기록
        public event Action Changed; // 시장 상태와 정산 변경 후의 화면 알림

        private int CurrentMinute => Engine.IsOpen ? Engine.TradingMinute : livingMinute; // 장중에는 시장 시각, 생활 중에는 행동 시각 사용
        private bool AtDemoClosing => TradingDay == DemoTradingDays && LastSettlement.Day == DemoTradingDays && !Engine.IsOpen && CurrentMinute == MarketEngine.ClosingMinute; // 인계에 사용할 21일차 마감 정산 확인
        private bool PlayActionsClosed => IsComplete || IsDemoLimitReached; // 결산과 체험 마감의 행동 제한 공통값

        public TradingCampaign(int seed) : this(seed, CampaignDifficulty.Normal) // 기존 보통 난이도 캠페인 시작
        {
        }

        public TradingCampaign(int seed, CampaignDifficulty difficulty) : this(new MarketEngine(seed, difficulty)) // 경제와 시장에 같은 난이도 적용
        {
        }

        internal TradingCampaign(int seed, CampaignDifficulty difficulty, bool demoMode) : this(new MarketEngine(seed, difficulty), demoMode: demoMode) // 저장 형식을 공유하는 실행 모드 선택
        {
        }

        internal TradingCampaign(MarketEngine engine, int dayLimit = TradingDayLimit, long? startingCash = null, long? startingDebt = null, StockUnlockRank startingRank = StockUnlockRank.E, bool demoMode = false) // 시장 엔진과 기간 및 초기 자산 연결
        {
            Engine = engine ?? throw new ArgumentNullException(nameof(engine)); // 유효한 시장 엔진 사용
            tradingDayLimit = dayLimit > 0 ? dayLimit : throw new ArgumentOutOfRangeException(nameof(dayLimit)); // 양수인 최대 거래일만 사용
            this.demoMode = demoMode; // 파일에 기록하지 않는 현재 실행의 경계 적용
            var debt = startingDebt ?? DifficultySettings.StartingDebt; // 난이도 기준 원금 또는 검증용 초기값
            DebtBalance = debt > 0L ? debt : throw new ArgumentOutOfRangeException(nameof(startingDebt)); // 양수인 시작 채무 원금 설정
            Account = new MarketAccount(Engine, startingCash ?? DifficultySettings.StartingCash, startingRank); // 첫 거래일의 설정 현금과 등급으로 계좌 생성
            previousClosingValue = Account.GetAccountValue(); // 첫 정산의 기준 자산 저장
            InitializeRoomMail(); // 시작 서류와 첫 달 이자 고지서 배달
            TryAutoTransferMonthlyInterest(); // 첫 거래일부터 해금된 자동이체 적용
            Engine.Ticked += OnMarketTick; // 마지막 틱의 정산과 화면 갱신 연결
        }

        private long CalculateInterest(int surchargeCount) => (long)Math.Round(DebtBalance * DifficultySettings.MonthlyInterestRate * (1m + surchargeCount * 0.10m), MidpointRounding.AwayFromZero); // 현재 원금과 선택 난이도의 이자·가산 계산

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
            if (minutes <= 0 || PlayActionsClosed || Engine.IsUpdating) // 유효하지 않은 시간이나 행동 종료 상태 확인
            {
                return false; // 현재 시각과 시장 유지
            }
            var start = CurrentMinute; // 행동 직전 게임 시각
            var target = (int)Math.Min((long)start + minutes, MidnightMinute); // 자정을 넘지 않는 행동 종료 시각
            if (demoMode && TradingDay == DemoTradingDays) // 마지막 체험일의 장중 행동 확인
            {
                target = Math.Min(target, MarketEngine.ClosingMinute); // 긴 행동도 정상 마감 시각까지만 진행
            }
            if (Engine.IsOpen) // 행동 중 거래 시간이 있는 경우 확인
            {
                Engine.AdvanceGameMinutes(Math.Min(target, MarketEngine.ClosingMinute) - start); // 15시 30분까지 필요한 시장 틱 진행
            }
            if (!Engine.IsOpen && !PlayActionsClosed) // 마감 이후에도 계속 가능한 생활 시각 확인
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
            if (Phase != TradingPhase.Evening || IsAwayFromRoom || Engine.IsUpdating || processingBanking) // 방의 저녁 생활과 금융 업무 종료 후 취침 허용
            {
                return false; // 현재 거래일 유지
            }
            return TryBeginNextDay(lateWake: false); // 정상 취침 후 다음 날 09시 개장
        }

        private bool TryBeginNextDay(bool lateWake) // 계좌를 유지한 채 다음 날짜와 개장 상태 설정
        {
            if (IsDemoLimitReached || !Engine.TryOpenNextTradingDay()) // 데모 마감 또는 시세 갱신 중 날짜 변경 방지
            {
                return false; // 기존 거래일 유지
            }
            ClearOuting(); // 새 거래일의 시작 위치를 방으로 초기화
            livingMinute = MarketEngine.ClosingMinute; // 자정 자동 취침 이후에 남은 이전 생활 시각 초기화
            LateWake = false; // 월초 스냅샷의 정상 개장 시각 상태
            if (DayOfMonth == 1) // 새 달 첫 거래일 확인
            {
                RollDeferredInterestForward(); // 월초 고지 전 이전 달 이월분 합산
                InterestSurchargeCount = ConsecutiveOverdue; // 이전 연체 횟수를 이 달 고지서에만 반영
                InterestPaid = false; // 새 달의 별도 고지서 생성
                interestMissed = false; // 새 납부 기간 시작
            }
            else if (DayOfMonth == InterestDueDay + 1 && !InterestPaid && !InterestDeferredThisMonth) // 납부 기한이 끝난 미납 고지서 확인
            {
                RegisterOverdueInterest(); // 같은 달 연체를 한 번 기록
            }
            BeginItemDay(); // 장비 배송과 하루 사용 효과 초기화
            BeginRoomDay(); // 방 행동 초기화와 해당 날짜의 일정 우편 배달
            if (DayOfMonth == 1) // 새 이자 고지서가 생성된 첫 거래일 확인
            {
                TryAutoTransferMonthlyInterest(); // 시장의 첫 틱과 예약 체결 전 자동 수납 시도
            }
            Account.FillOpeningReservations(); // 첫 틱이나 늦잠 시세보다 먼저 시가로 예약 체결
            if (DayOfMonth == 1) // 정식 개장 상태가 준비된 새로운 달 확인
            {
                MonthStarted?.Invoke(); // 늦잠으로 틱이 흐르기 전에 시가와 월초 상태 기록
            }
            LateWake = lateWake; // 개장 스냅샷 이후 오늘의 실제 기상 상태 기록
            if (lateWake) // 자정 강제 취침 이후의 늦잠 확인
            {
                Engine.AdvanceGameMinutes(LateWakeMinute - MarketEngine.OpeningMinute); // 기상 전 60분과 여섯 틱 처리
            }
            Changed?.Invoke(); // 다음 날 개장 또는 늦잠 이후 장중 시각 공개
            return true; // 날짜와 시장 전환 완료
        }

        public MarketOrderPreview PreviewReservedOrder(OrderSide side, int stockIndex, int quantity) => PlayActionsClosed ? new MarketOrderPreview(MarketOrderError.ReservationFinalDay) : Account.PreviewReservedOrder(side, stockIndex, quantity); // 다음 거래일과 계좌 접수 조건 확인

        public MarketNews? GetEarlyNewsAlert() => Account.CanReceiveEarlyNews && Engine.IsOpen ? Engine.GetNextUnpublishedNews(1) : null; // A등급의 다음 한 틱 일반 뉴스 미리 열람

        public MarketOrderPreview PlaceLimitOrder(OrderSide side, int stockIndex, int quantity, int price, out long id) // 지정가 접수 또는 즉시 체결 후 화면 갱신
        {
            var result = Account.PlaceLimitOrder(side, stockIndex, quantity, price, out id); // 현재 시장에서 지원하는 지정가 요청
            if (result.Error == MarketOrderError.None) // 실제 접수 또는 체결된 주문 확인
            {
                Changed?.Invoke(); // 주문 목록과 가용 자산을 한 번에 공개
            }
            return result; // 주문 결과를 화면에 전달
        }

        public MarketOrderPreview PlaceReservedOrder(OrderSide side, int stockIndex, int quantity, out long id) // 다음 거래일 예약 접수와 화면 갱신
        {
            id = 0; // 접수하지 않은 주문의 기본값
            if (PlayActionsClosed) // 행동 마감 이후 예약 접수 차단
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
            if (IsDemoLimitReached || !Account.CancelReservedOrder(id)) // 데모에서 인계할 주문과 대기 상태 확인
            {
                return false; // 자산을 변경하지 않은 취소 실패
            }
            Changed?.Invoke(); // 반환된 준비금과 수량 표시
            return true; // 선택한 예약 한 건만 취소
        }

        internal bool TryPayInterest() => LastSettlement.Day == TradingDay && CollectInterestManually(); // 기존 정산 검증용 월 이자 수납

        private bool CollectInterestManually() // 승인된 수동 경로에서 이번 달 이자 수납
        {
            if (Engine.IsUpdating || !InterestPaymentAvailable) // 가격 반영 중 재진입과 고지서의 중복 결제 확인
            {
                return false; // 아직 가능한 납부가 없는 상태
            }
            var interest = MonthlyInterest; // 이번 고지서의 납부 금액
            var before = Account.TotalValue; // 이자와 강제 매도를 차감하기 전 평가액
            var timestamp = new TradeTimestamp(TradingDay, CurrentMinute); // 은행 업무에 걸린 시각을 포함한 강제 체결 기록
            Account.RaiseCashByLiquidation(interest, timestamp); // 매수 준비금을 먼저 반환하고 필요한 부족액만 강제 매도
            var forcedSaleLoss = before - Account.TotalValue; // 이자 차감 전 강제 매도만의 평가액 감소
            var paid = Account.TryDebit(interest); // 마련한 현금으로 고지서 전액 납부 시도
            if (paid) // 고지서 전액을 납부한 상태 확인
            {
                MarkInterestPaid(interest); // 월 완납 상태와 누적 수납 기록 적용
            }
            else // 강제 매도 후에도 이자 전액 미달
            {
                RegisterOverdueInterest(); // 같은 월의 미수납을 한 번 기록
            }
            RecordInterestCosts(paid ? interest : 0L, forcedSaleLoss); // 실제 지출 및 강제 매도 비용을 따로 정산
            Changed?.Invoke(); // 잔고·고지서·거래 내역 변경을 한 번 알림
            return paid; // 신청 결과가 전액 납부인지 전달
        }

        public bool CanRepayDebt(long amount) => !PlayActionsClosed && amount > 0L && amount <= DebtBalance && amount <= Account.Cash && (amount == DebtBalance || amount % RepaymentUnit == 0L); // 원금 범위·가용 현금·최소 단위 검증

        internal bool TryRepayDebt(long amount) // 검증 또는 승인된 경로에서 원금 일부 또는 전액 상환
        {
            if (Engine.IsUpdating || !CanRepayDebt(amount) || !Account.TryDebit(amount)) // 시세 갱신 중 재진입 차단과 최신 잔고 재검증
            {
                return false; // 어느 자산도 이동하기 전에 유효하지 않은 상환 거절
            }
            DebtBalance -= amount; // 이자 산정에 사용하는 남은 원금 감소
            if (LastSettlement.Day == TradingDay) // 시장 마감 후의 상환인지 확인
            {
                var closing = LastSettlement; // 당일에 이미 발생한 생활비와 이자 기록
                previousClosingValue = Account.TotalValue; // 다음 날 계산의 기준 평가액 조정
                LastSettlement = new DailySettlement(TradingDay, closing.MarketChange, closing.LivingCostPaid, closing.InterestPaid, previousClosingValue, closing.ForcedSaleLoss, closing.PrincipalPaid + amount, closing.ItemPurchases, closing.RescueGrant); // 오늘 상환액과 기존 구제금 보존
            }
            else // 장중에 원금이 줄어든 경우
            {
                principalDuringTrading += amount; // 장 마감 시 시장 손익과 구분할 상환액 저장
            }
            if (DebtBalance == 0L) // 이번 상환으로 원금 전액 청산 확인
            {
                if (LastSettlement.Day != TradingDay) // 장중에 종료된 날짜의 마지막 정산 생성
                {
                    SettleCurrentTradingDay(0L); // 장 종료 전에 지급한 이자와 원금의 마지막 정산
                }
                var outcome = NetAssets >= TopInvestorNetAssets ? CampaignOutcome.TopInvestor : TradingDay <= EarlyRepaymentDay ? CampaignOutcome.RepaidEarly : CampaignOutcome.Repaid; // 순자산과 소요일에 따른 성공 엔딩
                Finish(outcome); // 상환과 같은 순간에 캠페인의 최종 결산 생성
            }
            Changed?.Invoke(); // 채무와 이자 및 결산 표시 갱신
            return true; // 실제 원금 상환에 성공한 상태
        }

        private void RegisterOverdueInterest() // 미납 월에 연체 횟수 한 번 추가
        {
            if (!interestMissed) // 이미 해당 월의 미납을 기록했는지 확인
            {
                interestMissed = true; // 이번 고지서의 연체 처리 표시
                ConsecutiveOverdue++; // 다음 달 이자 가산에 쓸 연속 연체 수
                roomMail.Add(new RoomMail(RoomMailKind.OverdueNotice, TradingDay, InterestDueTradingDay, MonthlyInterest)); // 해당 이자와 기한을 담은 독촉장 배달
            }
        }

        private void OnMarketTick() // 시장 틱 이후 정산과 화면 갱신
        {
            Account.FillLimitOrders(); // 실제 현재가가 확정된 뒤 종가까지 지정가 체결
            if (!Engine.IsOpen) // 거래일의 마지막 15시 30분 틱 확인
            {
                Account.ReleaseAllLimitOrders(); // 체결되지 않은 당일 주문의 자산을 정산 전에 반환
                livingMinute = MarketEngine.ClosingMinute; // 마지막 10분봉에서 저녁 시각으로 연결
                var amountDue = EffectiveLivingCost; // 해당 날짜의 식사 효과를 반영한 생활비
                var livingCost = Account.TryDebit(amountDue) ? amountDue : 0L; // 보유 현금으로 생활비 차감 시도
                LivingCostMissedStreak = livingCost == 0 ? LivingCostMissedStreak + 1 : 0; // 생활비의 연속 미납 여부 갱신
                SettleCurrentTradingDay(livingCost); // 장중 지급과 마감의 생활비를 분리한 당일 정산
                CaptureRoomMarketSummary(); // 다음 신문을 위한 종목별 시가와 종가 집계
                EvaluateClosingOutcome(); // 보호 기간과 실패 상태를 마지막 평가액으로 검사
            }
            Changed?.Invoke(); // 시세와 정산이 반영된 화면 상태 알림
        }

        private void EvaluateClosingOutcome() // 마감 정산 뒤 파산 또는 미상환 만기 검사
        {
            lowNetAssetsStreak = NetAssets <= NetAssetFloor ? lowNetAssetsStreak + 1 : 0; // 기준 이하 순자산의 연속 거래일 계산
            if (TradingDay > BankruptcyGraceDays) // 신규 보호 기간이 끝났는지 확인
            {
                var reason = ConsecutiveOverdue >= BankruptcyStreak ? BankruptcyReason.UnpaidInterest : LivingCostMissedStreak >= BankruptcyStreak ? BankruptcyReason.UnpaidLivingCosts : lowNetAssetsStreak >= BankruptcyStreak ? BankruptcyReason.NegativeNetAssets : BankruptcyReason.None; // 적용할 파산 조건의 원인 분류
                if (reason != BankruptcyReason.None && !TryGrantEasyRescue()) // 파산 조건과 쉬움의 구제금 지급 가능 여부 확인
                {
                    Finish(CampaignOutcome.Bankruptcy, reason); // 원인과 최종 계좌 기록 확정
                    return; // 같은 거래일의 만기 엔딩 중복 적용 방지
                }
            }
            if (TradingDay == tradingDayLimit) // 마지막 거래일에 잔여 원금이 있는 경우 확인
            {
                Finish(CampaignOutcome.Maturity); // 마지막 시장과 거래 내역 확정
            }
        }

        private bool TryGrantEasyRescue() // 쉬움에서 캠페인당 한 번의 파산 직전 구제
        {
            if (Difficulty != CampaignDifficulty.Easy || easyRescueDay != 0 || TradingDay >= tradingDayLimit) // 대상 난이도와 지급 이력 및 만기 확인
            {
                return false; // 구제 없이 기존 파산이나 만기 규칙 적용
            }

            easyRescueDay = TradingDay; // 지급 거래일을 남겨 반복 지급 차단
            Account.CreditCash(EasyRescueGrant); // 현재 계좌에 구제금 입금
            previousClosingValue = Account.TotalValue; // 다음 시장 손익의 기준금액에 신규 입금 반영
            var closing = LastSettlement; // 정산한 시장 손익과 당일 지출 확보
            LastSettlement = new DailySettlement(closing.Day, closing.MarketChange, closing.LivingCostPaid, closing.InterestPaid, previousClosingValue, closing.ForcedSaleLoss, closing.PrincipalPaid, closing.ItemPurchases, EasyRescueGrant); // 거래 손익과 구제금을 구분해 최종 정산 갱신
            if (NetAssets > NetAssetFloor) // 구제금으로 순자산이 위험선을 넘었는지 확인
            {
                lowNetAssetsStreak = 0; // 위험선 위로 회복한 날의 연속 기록 초기화
            }
            return true; // 현재 마감의 파산을 유예한 결과
        }

        private void Finish(CampaignOutcome outcome, BankruptcyReason reason = BankruptcyReason.None) // 마감과 상환에서 공유하는 최종 결산
        {
            livingMinute = CurrentMinute; // 장중 종료도 실제 결산 시각으로 고정
            ClearOuting(); // 캠페인 최종 결산에 진입할 때 외출 일정 종료
            Engine.EndCampaign(); // 종료 뒤 추가 틱과 시장가 주문 차단
            Account.ReleaseAllLimitOrders(); // 장중 종료에서 대기 지정가의 자산 반환
            Account.ReleaseAllReservations(); // 이후 시가에 체결될 수 없는 주문의 자산 반환
            Result = new CampaignResult(outcome, reason, TradingDay, NetAssets, DebtBalance, Account.TradeHistory); // 성공·실패 종류와 자산 및 성과 확정
        }
    }
}
