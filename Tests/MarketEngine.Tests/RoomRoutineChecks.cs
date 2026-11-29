using System; // 시계와 검증 예외
using System.Linq; // 우편 종류와 시세 결과 확인
using ProjectGamma.Market; // 캠페인 공용 상태 사용

internal static class RoomRoutineChecks // 방 행동의 회귀 검증 진입점
{
    internal static void Run() // 제품의 클릭 경로와 동일한 모델 동작 검증
    {
        MealBeforeClose(); // 장중 식사와 할인 차감
        MealAfterClose(); // 저녁 식사 환불과 다음 정산의 자산 기준
        MealAfterMiss(); // 저녁 식사 후 할인된 미납 생활비 처리
        MidnightBoundary(); // 자정의 식사 재고와 강제 취침 경계
        MailAndSchedule(); // 첫 고지서와 납부 기한, 다음 달 배달
        Newspaper(); // 예정 기사 열람과 시장 공개 시점 분리
        Console.WriteLine("방 생활 검증 6개 통과"); // 검증 결과 출력
    }

    private static TradingCampaign NewCampaign(long cash = 5000000L, MarketNews[] news = null) => new TradingCampaign(new MarketEngine(new Random(7), news), startingCash: cash); // 고정 시드의 시장 시계 준비

    private static void MealBeforeClose() // 15:30에 끝나는 식사 한 번과 할인 검증
    {
        var day = NewCampaign(); // 거래일 기본 상태 준비
        Require(!day.TryEatMeal(), "식재료가 없는 상태의 식사"); // 재고 없는 식사의 거부
        Require(day.AddGroceries(2), "식료품 충전"); // 구매 후 재고 입고 경로
        Require(day.AdvanceMinutes(370) && day.TryEatMeal(), "15:10 식사 진행"); // 폐장 직전 식사 완료
        Require(day.Engine.TickCount == 39 && day.LastSettlement.LivingCostPaid == 25000L && day.Account.Cash == 4975000L, "15:30 할인 생활비 계산"); // 시장·정산·현금의 동일 시점 검증
        Require(!day.TryEatMeal() && day.GroceryDays == 1, "반복 식사로 재고 차감"); // 동일 날짜 재고 보호
    }

    private static void MealAfterClose() // 저녁에 할인 차액 환불 및 가치 기준 보존 검증
    {
        var day = NewCampaign(); // 일반 거래일 생성
        Require(day.AdvanceMinutes(390) && day.LastSettlement.LivingCostPaid == 30000, "기존 15:30 정산"); // 저녁 행동 전 기본 생활비 확정
        Require(day.TryPayInterest() && day.TryRepayDebt(100000L), "할인 전에 같은 날짜의 이자와 원금 상환"); // 저녁 정산 비용 기존 기록
        Require(day.AddGroceries(1) && day.TryEatMeal(), "저녁 식사 진행"); // 폐장 이후 식사 허용
        Require(day.TimeOfDay.TotalMinutes == 950 && day.Account.Cash == 4125000L && day.LastSettlement.LivingCostPaid == 25000L, "저녁 식사 시각과 차액"); // 폐장 후 20분과 현금 환불
        Require(day.LastSettlement.ClosingValue == day.Account.TotalValue && day.LastSettlement.InterestPaid == 750000L && day.LastSettlement.PrincipalPaid == 100000L, "기존 비용을 보존한 정산 재작성"); // 같은 날짜의 다른 비용 보존
        Require(day.TrySleep() && day.AdvanceMinutes(390) && day.LastSettlement.MarketChange == 0, "다음 날의 기초 평가액"); // 환불을 다음 날짜의 시장 손익에서 제외
    }

    private static void MealAfterMiss() // 미납 비용의 할인 후 납부와 재정산 검증
    {
        var canPay = NewCampaign(27000L); // 할인된 비용까지 지급 가능한 현금
        Require(canPay.AddGroceries(1) && canPay.AdvanceMinutes(390) && canPay.LivingCostMissedStreak == 1, "할인 전 생활비 미납"); // 폐장 시 기존 현금 부족
        Require(canPay.TryEatMeal() && canPay.LastSettlement.LivingCostPaid == 25000L && canPay.Account.Cash == 2000L && canPay.LivingCostMissedStreak == 0, "할인 후 미납 정산 회복"); // 실납부 및 미납 연속 상태의 일치
        var cannotPay = NewCampaign(24000L); // 할인 후에도 부족한 현금
        Require(cannotPay.AddGroceries(1) && cannotPay.AdvanceMinutes(390) && cannotPay.TryEatMeal(), "현금 부족 상태의 식사"); // 식사 자체는 보유 물품으로 가능
        Require(cannotPay.LastSettlement.LivingCostPaid == 0L && cannotPay.Account.Cash == 24000L && cannotPay.LivingCostMissedStreak == 1, "완납 불가 상태 보존"); // 생활비나 미납 횟수 이중 차감 방지
    }

    private static void MidnightBoundary() // 자정 강제 취침과 기상 후 재고 보존 검증
    {
        var day = NewCampaign(); // 최초 거래일 시계 생성
        Require(day.AddGroceries(1) && day.AdvanceMinutes(890), "23:50까지 진행"); // 자정까지 남은 10분 확인
        Require(!day.TryEatMeal() && day.GroceryDays == 1 && day.TimeOfDay.TotalMinutes == 1430, "자정을 넘기는 식사 제한"); // 서로 다른 날의 생활비 및 재고 혼동 방지
        Require(day.AdvanceMinutes(10) && day.TradingDay == 2 && day.LateWake && day.Engine.TickCount == 6 && day.TimeOfDay.TotalMinutes == 600, "자정 취침 후 10:00 기상"); // 다음 날 시계와 시장 틱 일치
        Require(day.TryEatMeal() && day.GroceryDays == 0, "새 날짜의 식사 가능 상태"); // 거래일 전환 시 식사 횟수 초기화
        var mailDay = NewCampaign(); // 자정의 우편 시간 검증을 위한 첫 거래일
        Require(mailDay.AdvanceMinutes(895) && !mailDay.TryReadRoomMail() && mailDay.UnreadMailCount == 3, "23:55 우편 열람 제한"); // 10분 미만 남은 상태의 우편과 시간 보존
    }

    private static void MailAndSchedule() // 우편 수신일, 읽은 상태, 이자 일정 검증
    {
        var day = NewCampaign(); // 캠페인의 최초 우편함 생성
        Require(day.UnreadMailCount == 3 && day.RoomMail.Last().Kind == RoomMailKind.DebtDemand, "도입부 문서와 첫 달 고지서"); // 첫 열람에 보이는 강민호 명의 독촉장
        Require(day.TryReadRoomMail() && day.UnreadMailCount == 0 && day.TimeOfDay.TotalMinutes == 550, "우편 확인 10분"); // 우편 열람 후 당일 1틱 진행
        Require(!day.TryReadRoomMail() && day.TimeOfDay.TotalMinutes == 550, "읽은 우편 재열람의 시간 중복"); // 동일 우편 확인 시간의 중복 방지
        Require(day.InterestDueTradingDay == 5 && day.TradingWeek == 1, "첫 거래 주와 납부 마감"); // 캠페인 시작 달력 표시
        while (day.TradingDay < 22) // 이자 연체와 다음 거래월까지 수동 취침 반복
        {
            Require(day.AdvanceMinutes(390) && day.TrySleep(), "통상 거래일 진행"); // 폐장 정산과 다음 날 09:00 이동
        }
        Require(day.TimeOfDay.TotalMinutes == 540 && day.TradingWeek == 5 && day.InterestDueTradingDay == 26, "다음 거래월의 실제 달력"); // 월 초 기상 시점과 새 납부 마감 확인
        Require(day.RoomMail.Any(mail => mail.Kind == RoomMailKind.OverdueNotice && mail.ArrivalDay == 6) && day.RoomMail.Any(mail => mail.Kind == RoomMailKind.InterestReminder && mail.ArrivalDay == 20), "연체 고지서와 이틀 전 경고 배달"); // 문서의 실제 발생 시점 검증
        Require(day.RoomMail.Last().ArrivalDay == 22 && day.UnreadMailCount == 3, "다음 달 별도 고지서 배달"); // 읽기 기록이 남은 상태에서 신규 문서 배달
    }

    private static void Newspaper() // 신문 읽기와 실제 뉴스 발행의 분리 검증
    {
        var article = new MarketNews("DBEN", "예정 기사", MarketNewsSource.Disclosure, 10, 0.1d); // 향후 10틱에 공개될 경제 기사
        var day = NewCampaign(news: new[] { article }); // 지정된 기사만 있는 첫 거래일
        Require(day.TryReadNewspaper() && day.NewspaperPreview?.Headline == article.Headline, "예정 기사 한 건 선공개"); // 신문에서 예정 제목 확보
        Require(day.Engine.PublishedNews.Count == 0 && day.TimeOfDay.TotalMinutes == 560 && !day.TryReadNewspaper(), "신문과 정상 공시 별도 처리"); // 시장 뉴스 시각과 당일 중복 읽기 제한
        Require(day.AdvanceMinutes(80) && day.Engine.PublishedNews.Count == 1, "원래 틱에 시장 뉴스 공개"); // 기존 시장 뉴스와 반영 시간 유지
        Require(day.AdvanceMinutes(290) && day.TrySleep() && day.NewspaperPreview == null && day.PreviousMarketSummary.Day == 1, "다음 날 신문과 전날 시장 통계"); // 날짜별 기사 초기화와 시장 마감 이력 표시
    }

    private static void Require(bool condition, string detail) // 단계별 검증 결과 확인
    {
        if (!condition) // 실패 조건 확인
        {
            throw new InvalidOperationException(detail); // 오류가 발생한 규칙 표시
        }
    }
}
