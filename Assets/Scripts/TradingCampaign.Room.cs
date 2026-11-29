using System; // 방 행동 시간과 입고량 검증
using System.Collections.Generic; // 우편함의 읽기 전용 문서 목록

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum RoomMailKind // 캠페인에서 발송하는 방 우편 종류
    {
        GuaranteeContract, // 캠페인 시작 보증 계약서
        DebtDemand, // 채권자의 첫 상환 독촉장
        InterestNotice, // 매월 첫 거래일의 이자 고지서
        InterestReminder, // 다음 달 납부 기간 이틀 전의 예고
        OverdueNotice, // 연체를 기록한 날짜의 독촉장
        AutoTransferFailed // 자동이체에 필요한 현금이 부족한 월초 안내
    }

    public readonly struct RoomMail // 수신 시점의 금액과 기한을 보존한 우편 문서
    {
        public RoomMailKind Kind { get; } // 문서의 종류
        public int ArrivalDay { get; } // 우편함에 배달된 거래일
        public int DueDay { get; } // 해당 문서에서 안내한 납부 또는 계약 만기
        public long Amount { get; } // 배달 당시의 이자 또는 원금

        internal RoomMail(RoomMailKind kind, int arrivalDay, int dueDay, long amount) // 배달 시점의 문서 값 기록
        {
            Kind = kind; // 분류별 문구를 고르는 종류
            ArrivalDay = arrivalDay; // 우편함 배달 시각의 거래일
            DueDay = dueDay; // 문서가 가리키는 납부 및 상환 거래일
            Amount = amount; // 고지 당시 일관된 금액
        }
    }

    public readonly struct MarketDaySummary // 신문에서 보여 주는 마감 통계
    {
        public int Day { get; } // 통계를 집계한 거래일
        public int AdvancingStocks { get; } // 시가 대비 오른 종목 수
        public int DecliningStocks { get; } // 시가 대비 내린 종목 수
        public decimal AverageReturn { get; } // 해금된 종목의 단순 평균 등락률

        internal MarketDaySummary(int day, int advancingStocks, int decliningStocks, decimal averageReturn) // 당일 시장 통계 저장
        {
            Day = day; // 시장의 기준 날짜
            AdvancingStocks = advancingStocks; // 상승 종목 집계 저장
            DecliningStocks = decliningStocks; // 하락 종목 집계 저장
            AverageReturn = averageReturn; // 시장 등락의 평균 저장
        }
    }

    public sealed partial class TradingCampaign // 거래일에 연결된 방과 생활 행동
    {
        public const int MailReadMinutes = 10; // 새 우편을 읽는 데 드는 시간
        public const int MealMinutes = 20; // 냉장고 식사에 드는 시간
        public const int NewspaperMinutes = 20; // 신문 열람에 드는 시간
        public const int PhoneMinutes = 10; // 휴대폰 알림을 확인하는 데 드는 시간
        public const long MealSavings = 5000L; // 한 거래일의 식사 할인 금액
        private const int Weekdays = 5; // 캠페인의 한 거래 주에 들어 있는 거래일 수
        private readonly List<RoomMail> roomMail = new List<RoomMail>(); // 수신 순서로 보관하는 계약서와 고지서
        private int readMailCount; // 마지막으로 확인한 우편함의 문서 수
        private MarketDaySummary closingMarketSummary; // 마감 후 다음 날 신문으로 넘길 시장 통계

        public IReadOnlyList<RoomMail> RoomMail { get; private set; } // 시간과 상태를 바꾸지 않는 우편함 조회
        public int UnreadMailCount => roomMail.Count - readMailCount; // 마지막 확인 뒤 도착한 문서 수
        public int GroceryDays { get; private set; } // 식사 한 번에 하루분씩 줄어드는 식료품
        public bool MealEaten { get; private set; } // 해당 거래일의 식사 할인 적용 여부
        public bool NewspaperRead { get; private set; } // 해당 거래일의 신문을 읽은 여부
        public MarketNews? NewspaperPreview { get; private set; } // 신문에서 미리 입수한 예정 기사 한 건
        public MarketDaySummary PreviousMarketSummary { get; private set; } // 전 거래일 마감의 기초 시장 통계
        public int TradingWeek => (TradingDay - 1) / Weekdays + 1; // 주말을 건너뛰는 게임 내 거래 주 순번
        public int TradingWeekday => (TradingDay - 1) % Weekdays; // 월요일을 0으로 하는 거래일 순번
        public int InterestDueTradingDay => TradingDay - DayOfMonth + InterestDueDay; // 캠페인 일차로 환산한 현재 월의 이자 기한
        public int MinutesUntilMidnight => MidnightMinute - CurrentMinute; // 다음 거래일까지 남은 생활 시각
        public bool CanReadRoomMail => !IsComplete && !IsAwayFromRoom && UnreadMailCount > 0 && GetRoomActionDuration(MailReadMinutes) <= MinutesUntilMidnight; // 할인된 시간과 새 우편 및 방 상태 확인
        public bool CanEatMeal => !IsComplete && !IsAwayFromRoom && !MealEaten && GroceryDays > 0 && GetRoomActionDuration(MealMinutes) < MinutesUntilMidnight; // 방에서 자정 전까지 끝나는 하루 한 번의 식사
        public bool CanReadNewspaper => !IsComplete && !IsAwayFromRoom && !NewspaperRead && GetRoomActionDuration(NewspaperMinutes) < MinutesUntilMidnight; // 방에서 자정 전에 끝나는 신문 열람
        public long EffectiveLivingCost => MealEaten ? DailyLivingCost - MealSavings : DailyLivingCost; // 식사를 반영한 당일 생활비

        private void InitializeRoomMail() // 게임 시작 시 읽기 전용 우편함과 도입 서류 생성
        {
            RoomMail = roomMail.AsReadOnly(); // 배달 순서를 보존하는 공개 문서 목록
            roomMail.Add(new RoomMail(RoomMailKind.GuaranteeContract, TradingDay, LastTradingDay, DebtBalance)); // 시작 채무의 보증 계약서 배달
            DeliverRoomScheduleMail(); // 처음 거래하는 달의 이자 고지서 배달
            roomMail.Add(new RoomMail(RoomMailKind.DebtDemand, TradingDay, LastTradingDay, DebtBalance)); // 첫 우편 확인에서 먼저 보이는 강민호 명의 독촉장
        }

        private void BeginRoomDay() // 취침 후 새 거래일의 방 행동 열기
        {
            MealEaten = false; // 새 날짜의 식사 가능 상태
            NewspaperRead = false; // 새 날짜의 신문 열람 가능 상태
            NewspaperPreview = null; // 어제 미리 알게 된 기사 제거
            PreviousMarketSummary = closingMarketSummary; // 마감 거래일을 오늘의 신문 통계로 이동
            DeliverRoomScheduleMail(); // 계약 일정에 따른 날짜별 우편 배달
        }

        private void DeliverRoomScheduleMail() // 월 계산과 이자 조건에 따라 문서 배달
        {
            if (DayOfMonth == 1) // 첫 거래일에 정식 이자 고지서 배달
            {
                roomMail.Add(new RoomMail(RoomMailKind.InterestNotice, TradingDay, InterestDueTradingDay, MonthlyInterest)); // 이번 달 적용 금액과 기한 저장
            }
            if (DayOfMonth == TradingDaysPerMonth - 1 && TradingDay + 2 <= LastTradingDay) // 다음 거래월 시작까지 이틀 남은 경우 확인
            {
                var surcharge = 1m + ConsecutiveOverdue * 0.10m; // 현재까지 연체를 반영한 다음 달 예고 가산율
                var estimate = (long)Math.Round(DebtBalance * 0.015m * surcharge, MidpointRounding.AwayFromZero) + deferredInterestNextMonth; // 다음 달 원금 이자와 이월 대상 예상액
                roomMail.Add(new RoomMail(RoomMailKind.InterestReminder, TradingDay, TradingDay + 1 + InterestDueDay, estimate)); // 다음 월의 시작 시점과 납부 마감 예고
            }
        }

        public bool TryReadRoomMail() // 새 문서를 실제로 읽어 시간 진행과 미확인 표시 갱신
        {
            if (!CanReadRoomMail || Engine.IsUpdating) // 기존에 읽은 문서나 처리 중인 시장 제외
            {
                return false; // 현재 시각과 우편함 유지
            }
            readMailCount = roomMail.Count; // 클릭 당시 도착한 문서까지만 확인 처리
            return TryAdvanceRoomAction(MailReadMinutes); // 새 우편 읽기의 생활 및 시장 시간 반영
        }

        public bool AddGroceries(int days) // 구매하고 입고된 하루 단위의 식료품 저장
        {
            if (days <= 0 || days > int.MaxValue - GroceryDays || IsComplete || Engine.IsUpdating) // 재고 범위와 게임 종료 여부 검사
            {
                return false; // 기존 재고를 유지하는 실패 결과
            }
            GroceryDays += days; // 구매한 기간만큼 식사 재료 추가
            Changed?.Invoke(); // 냉장고의 사용 가능 여부 갱신
            return true; // 재고 입고 완료
        }

        public bool TryEatMeal() // 당일 한 번의 식사 처리와 20분 경과
        {
            if (!CanEatMeal || Engine.IsUpdating) // 실행 시점의 재고와 하루 사용 조건 재검사
            {
                return false; // 시간과 식료품을 보존하는 실패 결과
            }
            MealEaten = true; // 진행 중 폐장해도 할인된 금액으로 정산
            GroceryDays--; // 오늘분 식료품 하나 소모
            if (LastSettlement.Day == TradingDay) // 오늘의 폐장 정산이 이미 기록된 상태 확인
            {
                ReconcileEveningMeal(); // 같은 날짜의 현금과 정산에 할인 소급 반영
            }
            return TryAdvanceRoomAction(MealMinutes); // 시장 틱과 저녁 시계를 같은 소요 시간으로 이동
        }

        private void ReconcileEveningMeal() // 폐장 이후 식사의 당일 정산 차액 반영
        {
            var settled = LastSettlement; // 오늘의 이자·원금·시장 손익을 보존할 기준 기록
            if (settled.LivingCostPaid > 0L) // 앞서 정상 금액의 생활비가 차감된 상태 확인
            {
                Account.RefundLivingCost(settled.LivingCostPaid - EffectiveLivingCost); // 기존 생활비와 할인 생활비의 차액 반환
            }
            else if (!Account.TryDebit(EffectiveLivingCost)) // 할인된 비용으로도 미납분을 충당할 수 없는 상태 확인
            {
                return; // 기존 미납 정산과 현금 보존
            }
            LivingCostMissedStreak = 0; // 할인 금액으로 당일 생활비 납부 회복
            previousClosingValue = Account.TotalValue; // 할인 차액을 반영한 다음 거래일 시작 평가액
            LastSettlement = new DailySettlement(TradingDay, settled.MarketChange, EffectiveLivingCost, settled.InterestPaid, previousClosingValue, settled.ForcedSaleLoss, settled.PrincipalPaid, settled.ItemPurchases); // 다른 당일 차감을 보존하면서 생활비 갱신
        }

        public bool TryReadNewspaper() // 전 거래일 시장 요약과 아직 미공개인 당일 기사 읽기
        {
            if (!CanReadNewspaper || Engine.IsUpdating) // 신문이 이미 열렸거나 시간 경계와 겹치는 상태 확인
            {
                return false; // 뉴스·계좌·시각 유지
            }
            NewspaperRead = true; // 같은 날짜의 추가 열람에서 시간 중복 차감 방지
            NewspaperPreview = Engine.GetNextUnpublishedNews(); // 가격이나 시장 발행에는 영향을 주지 않는 기사 미리보기
            return TryAdvanceRoomAction(NewspaperMinutes); // 읽는 동안 장중 틱 또는 저녁 시간 반영
        }

        private void CaptureRoomMarketSummary() // 전 거래일 신문에 표시할 마감 통계 계산
        {
            var advancingStocks = 0; // 시가 대비 상승 종목 집계 초기값
            var decliningStocks = 0; // 시가 대비 하락 종목 집계 초기값
            var samples = 0; // 통계에 포함된 해금 종목의 수
            var totalReturn = 0m; // 평균 등락 계산의 종목별 합계
            for (var index = 0; index < Engine.Quotes.Count; index++) // 당일의 전체 시장 종목 확인
            {
                if (!Account.IsStockUnlocked(index)) // 아직 장부에 보이지 않는 종목 제외
                {
                    continue; // 사용 가능한 종목만 시장 요약에 포함
                }
                var open = Engine.GetCandles(index)[0].Open; // 실제 첫 캔들 시작 가격
                var close = Engine.Quotes[index].Price; // 마지막 틱의 실제 종가
                advancingStocks += close > open ? 1 : 0; // 상승 종목 누적
                decliningStocks += close < open ? 1 : 0; // 하락 종목 누적
                totalReturn += (decimal)(close - open) / open; // 시가 대비 종가 등락률 누적
                samples++; // 포함된 종목 수 갱신
            }
            closingMarketSummary = new MarketDaySummary(TradingDay, advancingStocks, decliningStocks, samples > 0 ? totalReturn / samples : 0m); // 다음 신문이 사용할 실제 마감 통계
        }
    }
}
