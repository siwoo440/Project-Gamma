using System; // 실패 유형과 결정적 시험 난수
using ProjectGamma.Market; // 캠페인·외출·아이템 규칙

internal static class ItemChecks // 아이템 거래와 효과의 실행 검증
{
    internal static void Run() // 구매·정산·배송 테스트 진입
    {
        var campaign = NewCampaign(); // 물품 구매 자금과 시계 준비
        Require(ItemCatalog.Items.Count == 11, "기획서 아이템 전체 카탈로그"); // 소모품과 장비 수 확인
        Require(!campaign.TryBuyItem(GameItem.Groceries), "방에서 외출 상품 구매 불가"); // 구매 위치 검증
        Require(campaign.TryStartOuting(OutingPlace.ConvenienceStore), "편의점 도착"); // 실제 장소 진입
        Require(!campaign.TryBuyItem(GameItem.ResearchReport), "다른 매장의 상품 구매 불가"); // 판매처 제약 적용
        Require(campaign.TryBuyItem(GameItem.Groceries) && campaign.GroceryDays == 7, "식료품 7일분 입고"); // 기존 냉장고와 재고 연동
        Require(campaign.TryBuyItem(GameItem.EconomicPaper) && campaign.ItemCount(GameItem.EconomicPaper) == 1, "경제지 한 부 구매"); // 소모품 개수 증가
        Require(campaign.TryReturnFromOuting() && campaign.TryEatMeal() && campaign.GroceryDays == 6, "귀가 뒤 냉장고 식료품 1회 소모"); // 외출과 기존 식사 동선 연결
        Require(!campaign.TryEatMeal(), "같은 날 식사 중복 적용 방지"); // 재고 사용 한 번 유지
        Require(campaign.AdvanceMinutes(930 - (int)campaign.TimeOfDay.TotalMinutes) && campaign.LastSettlement.ItemPurchases == 250000 && campaign.LastSettlement.MarketChange == 0, "매입비와 시장 손익 분리"); // 당일 소비 비용 정산 검증
        Require(campaign.LastSettlement.ClosingValue == campaign.Account.TotalValue, "마감 자산과 계좌 일치"); // 정산의 실제 총평가액 검증

        Require(campaign.TryStartOuting(OutingPlace.ElectronicsStore), "전자상가 도착"); // 장비 매장 진입
        Require(campaign.TryBuyItem(GameItem.CoffeeMachine) && !campaign.TryBuyItem(GameItem.CoffeeMachine), "배송 전 장비 중복 구매 제한"); // 예약과 실제 소지 여부 검사
        Require(!campaign.HasEquipment(GameItem.CoffeeMachine) && campaign.EquipmentDeliveryDay(GameItem.CoffeeMachine) == 2, "다음 거래일 장비 배송"); // 구매 당일에 설치 전 효과 없음
        Require(campaign.TryReturnFromOuting() && campaign.TrySleep(), "외출 복귀 후 정상 취침"); // 다음 거래일 개장
        Require(campaign.HasEquipment(GameItem.CoffeeMachine) && campaign.EquipmentDeliveryDay(GameItem.CoffeeMachine) == 0, "장비를 수령하고 지속 설치"); // 장비 배송 상태 초기화
        Require(campaign.TryUseCoffee() && !campaign.TryUseCoffee(), "커피 하루 한 번 사용"); // 하루 중복 활성화 방지
        Require(campaign.TryReadRoomMail() && campaign.TimeOfDay.TotalMinutes == 540, "한 번의 행동 시간 단축"); // 우편 10분을 커피 1회로 차감
        Require(campaign.TryEatMeal() && campaign.TimeOfDay.TotalMinutes == 560, "남는 시간 혜택 재사용 금지"); // 다른 행동의 정상 시간 유지
        Require(campaign.AdvanceMinutes(390) && campaign.TrySleep() && campaign.TryUseCoffee(), "다음 날 커피 효과 초기화"); // 설치 유지와 하루 간격 확인

        var limited = NewCampaign(50000); // 식료품 가격보다 부족한 현금으로 새 게임
        Require(limited.TryStartOuting(OutingPlace.ConvenienceStore) && !limited.TryBuyItem(GameItem.Groceries) && limited.GroceryDays == 0 && limited.Account.Cash == 50000, "현금 부족 시 결제·재고 보호"); // 실패한 구매의 무변경 보장
        Deferral(); // 은행에서 이월하고 다음 달에 한 번 내는 실제 경로
        NewsItems(); // 확인권·경제지·리포트의 발행 정보 소비
        MobileMarket(); // 설치한 스마트폰의 외출 매도
        Console.WriteLine("아이템 가격·정산·일일 소모·장비 배송·이자 이월·정보 확인·모바일 매도 검증 통과"); // 실제 검증 결과 출력
    }

    private static void Deferral() // 이월과 중복방지 및 다음 월의 실제 고지액 확인
    {
        var day = NewCampaign(70000000L); // 파산 조건에 닿지 않는 큰 검증 계좌
        Require(day.TryStartOuting(OutingPlace.Bank) && day.TryBuyItem(GameItem.InterestDeferral) && day.TryBuyItem(GameItem.InterestDeferral), "실제 은행에서 신청서 두 장 구입"); // 이월 신청서 재고를 충분히 준비
        Require(day.TryUseInterestDeferral() && !day.TryUseInterestDeferral() && day.ItemCount(GameItem.InterestDeferral) == 1, "같은 달 신청서 한 장만 소모"); // 결제 및 중복 이월 방지
        Require(!day.TryPayInterest(BankingChannel.Bank) && day.TryReturnFromOuting(), "이월 납부의 중복 지급 차단"); // 은행 창구의 실제 납부 상태
        while (day.TradingDay < 22) // 월초 고지서 도착까지 실시간 시계 경로 재사용
        {
            Require(day.AdvanceMinutes(930 - (int)day.TimeOfDay.TotalMinutes) && day.TrySleep(), "월초까지 일일 정산과 취침"); // 실제 적용된 월간 조건 통과
        }
        Require(day.ConsecutiveOverdue == 0 && day.CarriedDeferredInterest == 750000L && day.MonthlyInterest == 1500000L, "이월 이자를 다음 달에 합산하되 연체 처리 없음"); // 이번 월 청구 금액과 연체 여부 일치
        Require(day.TryStartOuting(OutingPlace.Bank) && !day.TryUseInterestDeferral() && day.TryPayInterest(BankingChannel.Bank) && day.TotalInterestPaid == 1500000L, "누적 이자의 중복 이월을 막고 정식 납부"); // 신청서 추가 재고가 있어도 이월분 납부
    }

    private static void NewsItems() // 예정 기사와 실제 발행 및 확인된 원문의 분리
    {
        var ticker = StockCatalog.All[0].OpeningQuote.Ticker; // 거래 가능한 첫 종목의 데이터
        var published = new MarketNews("CHECK", ticker, new[] { ticker }, "확인할 공개 기사", "본문", MarketNewsSource.Community, 1, 0.05d, isTrue: false); // 거짓으로 구성한 발행 기사
        var future = new MarketNewsDefinition // 다음 거래일 시계의 결정적 공개 일정 입력
        {
            Id = "FORECAST", // 사전 열람 시 알아볼 예정 기사 식별자
            Headline = "예정 기사", // 다음 날 공개할 실제 기사명
            Body = "본문", // 제품 뉴스의 내용
            TargetLabel = ticker, // 거래 가능한 종목 코드 표시
            Tickers = new[] { ticker }, // 같은 종목의 리포트에도 적용할 예정 기사
            Source = MarketNewsSource.Disclosure, // 실제 시장의 확정 사실 출처
            Category = MarketNewsCategory.Scripted, // 지정 날짜와 시각의 뉴스
            FixedTruth = true, // 테스트 기사 진위 결정
            ImpactMin = 0.03d, // 부호를 알 수 있는 작은 충격
            ImpactMax = 0.03d, // 매번 같은 효과 강도
            ImpactTicks = 1, // 기사 이후 한 시장 틱 영향
            Probability = 1d, // 날짜에 맞춰 열리는 기사
            TradingDay = 2, // 다음 거래일에 실제 발행
            PublishedTick = 3, // 개장 30분 후 기사 공개
            MaxOccurrence = 1 // 재발하지 않는 기사
        };
        var timeline = new MarketNewsTimeline(21, new[] { future }); // 실제 뉴스 엔진의 캐시 방식으로 일정 생성
        var market = new MarketEngine(new Random(21), new[] { published }, timeline); // 첫날 기사와 다음 날 일정이 있는 시장
        var day = new TradingCampaign(market, startingCash: 8000000L, startingRank: StockUnlockRank.D); // 휴대폰 구매가 가능한 D등급 계좌
        Require(day.TryBuyItem(GameItem.FactCheck) && day.TryBuyItem(GameItem.FactCheck) && !day.TryVerifyNews(published), "선공개 전 진위 확인 금지"); // 실제 발행되지 않은 원본의 확인 제한
        Require(day.AdvanceMinutes(30) && day.TryVerifyNews(published) && !day.TryVerifyNews(published) && day.ItemCount(GameItem.FactCheck) == 1, "발행한 기사 진위 확인 한 번만 사용"); // 같은 기사에 비용을 중복 지불하지 않음
        Require(day.TryStartOuting(OutingPlace.Bookstore) && day.TryBuyItem(GameItem.EconomicPaper) && day.TryBuyItem(GameItem.ResearchReport) && day.TryReturnFromOuting(), "서점에서 경제지와 리포트 구매"); // 실제 판매처와 귀가 동작
        Require(day.TryUseEconomicPaper() && !day.TryUseEconomicPaper() && day.TomorrowPaperHeadline?.Id == future.Id, "경제지가 다음 거래일 일정 한 건 공개"); // 게임의 실제 설정과 공개 정보 일치
        Require(day.TryUseResearchReport(0) && day.ResearchForecast(0)?.Direction == 1 && !day.TryUseResearchReport(0), "같은 종목의 추세 방향과 중복 소비 제한"); // 날짜별 종목 단서의 실제 적용
        Require(market.PublishedNews.Count == 1 && day.AdvanceMinutes(930 - (int)day.TimeOfDay.TotalMinutes) && day.TrySleep(), "선공개가 원래 장중 뉴스에 영향 없음"); // 예정 기사와 공개 목록 분리
        Require(market.PublishedNews.Count == 0 && day.AdvanceMinutes(30) && market.PublishedNews.Count == 1 && market.PublishedNews[0].Id == future.Id, "예정 기사가 다음 날 원래 틱에 공개"); // 선공개 후 실제 일정 보존
    }

    private static void MobileMarket() // 다음 날 배송과 외출 매도 전용 조작 검증
    {
        var day = NewCampaign(); // 장비와 주식을 마련할 시작 계좌
        Require(day.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 4, confirmed: true).Error == MarketOrderError.None, "실제 매도할 수량 확보"); // 정상 계좌의 시장가 매수
        Require(day.AdvanceMinutes(30) && day.TryStartOuting(OutingPlace.ElectronicsStore) && day.TryBuyItem(GameItem.Smartphone) && day.TryBuyItem(GameItem.BackupPower), "전자상가에서 모바일과 정전 대응 장비 구입"); // 배송할 영구 장비 구매
        Require(!day.CanUseMobileQuotes && !day.CancelsBlackout && day.TryReturnFromOuting(), "배송 전 장비 효과 차단"); // 당일 배송 대기 상태의 작동 제한
        Require(day.AdvanceMinutes(930 - (int)day.TimeOfDay.TotalMinutes) && day.TrySleep() && day.CancelsBlackout, "다음 날 정전 대응 장비 설치"); // 자정 및 정상 기상 배송 처리
        Require(day.TryStartOuting(OutingPlace.ConvenienceStore) && day.CanUseMobileQuotes && !day.TrySellOnMobile(0, 4, false, out _), "모바일 실제 매도의 확인 요청"); // 시장가 확인을 건너뛰지 않는 모바일 매도
        Require(day.TrySellOnMobile(0, 4, true, out _) && day.Account.GetShares(0) == 0 && !day.TrySellOnMobile(0, 4, true, out _), "실제 체결 한 번과 중복 매도 거절"); // 시장가 체결과 주식 재고 일치
    }

    private static TradingCampaign NewCampaign(long cash = 20000000L) => new TradingCampaign(new MarketEngine(new Random(21)), startingCash: cash); // 뉴스와 시세 난수를 고정한 계좌

    private static void Require(bool condition, string message) // 검증 시나리오별 통과 조건
    {
        if (!condition) // 예상과 다른 결과 확인
        {
            throw new InvalidOperationException(message); // 실패한 규칙의 설명 출력
        }
    }
}
