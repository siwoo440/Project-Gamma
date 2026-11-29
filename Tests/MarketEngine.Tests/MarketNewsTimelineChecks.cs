using System; // 검증 오류와 시드 난수
using System.Collections.Generic; // 데이터 진단 보관
using System.Linq; // 대상 목록과 일정 비교
using ProjectGamma.Market; // 시장 뉴스 모델과 일정 엔진

internal static class MarketNewsTimelineChecks // 뉴스와 이벤트 데이터의 공개 규칙 검증
{
    internal static void Run() // 데이터와 일정의 회귀 검증 실행
    {
        CheckImportedTargetsAndTimes(); // 작성 데이터의 범위와 시각 검증
        CheckInvalidEntriesDoNotBlockLaterRows(); // 데이터 오류 행의 격리 검증
        CheckProbabilityAndRecurrenceLimits(); // 확률 경계와 중복 제한 검증
        CheckCampaignSchedule(); // 실제 데이터의 거래일별 일정 검증
        CheckMarketPublication(); // 다음 거래일의 공개와 종목별 시세 연결 검증
        Console.WriteLine("뉴스·이벤트 데이터 및 일정 검증 5개 통과"); // 검증 실행 결과
    }

    private static void CheckImportedTargetsAndTimes() // 지정 시각과 대상 일치 확인
    {
        const string news = "[{\"id\":\"N1\",\"headline\":\"공급 계약\",\"body\":\"계약 체결. 공급 시작.\",\"source\":\"Disclosure\",\"targets\":[\"DBEN\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"scripted\",\"tradingDay\":2,\"publishedTick\":3}]"; // 동보에너지 09시 30분 공시
        const string events = "[{\"id\":\"E1\",\"name\":\"업종 발표\",\"source\":\"EconomyArticle\",\"targets\":[\"semiconductor\"],\"impactMin\":-0.08,\"impactMax\":-0.08,\"category\":\"scripted\",\"tradingDay\":2,\"publishedTick\":9,\"delayTicks\":3},{\"id\":\"E2\",\"name\":\"시장 발표\",\"source\":\"Disclosure\",\"targets\":[\"ALL\"],\"impactMin\":-0.05,\"impactMax\":-0.05,\"category\":\"scripted\",\"tradingDay\":2,\"publishedTick\":15}]"; // 반도체 10시 30분과 시장 11시 30분
        var timeline = new MarketNewsTimeline(42, MarketNewsData.Parse(news, events)); // 근무일별 검증 일정
        Require(timeline.CreateSchedule(1).Count == 0, "다른 거래일의 지정 일정 노출"); // 날짜가 일치할 때만 후보 추가 확인
        var day = timeline.CreateSchedule(2); // 지정 기사 세 건의 공개일
        Require(day.Select(item => item.Id).SequenceEqual(new[] { "N1", "E1", "E2" }), "JSON 식별자 또는 정렬 불일치"); // 파일 간 일정과 공개 순서 확인
        Require(day[0].Ticker == "DBEN" && day[0].Affects("DBEN") && !day[0].Affects("TRSC") && day[0].Body.Length > 0, "종목 대상 또는 본문 누락"); // 티커와 뉴스 본문 확인
        Require(day[1].TargetLabel == "반도체" && day[1].Affects("TRSC") && !day[1].Affects("DBEN"), "산업군 대상 불일치"); // GDD 산업군 코드와 실제 종목 확인
        Require(day[2].TargetLabel == "시장" && day[2].TargetTickers.Count == StockCatalog.All.Count && day[2].Affects("ARCA"), "시장 이벤트의 전 종목 연결 누락"); // 현재 종목 수만큼 시장 범위 적용 확인
        Require(day[0].PublishedTime == TimeSpan.FromMinutes(570) && day[1].PublishedTime == TimeSpan.FromMinutes(630) && day[2].PublishedTime == TimeSpan.FromMinutes(690), "틱과 공개 시각 불일치"); // 실제 공개 시계와 데이터 틱 확인
        Require(day[1].ImpactTicks == 3 && day[1].GetReturnAt(9) == 0d && day[1].GetReturnAt(10) < 0d, "공개 시점 또는 데이터 충격 기간 불일치"); // 공개 다음 틱부터 출처별 충격 반영 확인
    }

    private static void CheckInvalidEntriesDoNotBlockLaterRows() // 잘못된 행 뒤의 유효 데이터 보존
    {
        const string news = "[null,{\"id\":\"wrong-type\",\"headline\":\"형식 오류\",\"source\":\"Disclosure\",\"targets\":[\"DBEN\"],\"impactMin\":\"0.05\",\"impactMax\":0.05,\"category\":\"small\"},{\"id\":\"wrong-target\",\"headline\":\"없는 종목\",\"source\":\"Disclosure\",\"targets\":[\"NOPE\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"small\"},{\"id\":\"N1\",\"headline\":\"유효 기사\",\"source\":\"Disclosure\",\"targets\":[\"DBEN\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"small\",\"probability\":null}]"; // 형식 오류·없는 대상·빈 선택 열을 가진 변환 형식
        const string events = "[{\"id\":\"N1\",\"name\":\"중복 이벤트\",\"source\":\"Disclosure\",\"targets\":[\"DBEN\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"small\"}]"; // 두 데이터 파일 사이의 중복 ID
        var messages = new List<string>(); // 읽기 오류의 기록 대상
        var data = MarketNewsData.Parse(news, events, messages.Add); // 오류 행을 포함한 두 시트 읽기
        var day = new MarketNewsTimeline(new FixedRandom(0d), data).CreateSchedule(2); // 유효 뉴스가 반드시 선택되는 난수
        Require(messages.Count == 4 && day.Count == 1 && day[0].Id == "N1", "잘못된 행, 중복 ID 또는 정상 행 처리 오류"); // 문제 행별 진단과 정상 일정 보존 확인
        messages.Clear(); // 새로운 파싱 오류만 확인할 준비
        Require(MarketNewsData.Parse("[ invalid", events, messages.Add).Count == 1 && messages.Count == 1, "JSON 파일 오류가 다른 파일까지 막음"); // 문법 오류 파일의 진단과 정상 파일 격리 확인
    }

    private static void CheckProbabilityAndRecurrenceLimits() // 틱별 확률과 재발 간격 확인
    {
        const string news = "[{\"id\":\"N1\",\"headline\":\"수주 공시\",\"source\":\"Disclosure\",\"targets\":[\"DBEN\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"small\",\"maxOccurrence\":5,\"cooldownDays\":1}]"; // 자주 성공하는 상황의 반복 기사 하나
        var data = MarketNewsData.Parse(news, "[]"); // 소규모 기사 확률만 검사하는 데이터
        var success = new MarketNewsTimeline(new FixedRandom(0.0799d), data); // 확률 문턱 바로 아래의 난수
        var boundary = new MarketNewsTimeline(new FixedRandom(0.08d), data); // 확률 문턱과 정확히 일치하는 난수
        var day = success.CreateSchedule(2); // 첫 자동 발생 거래일
        Require(day.Count == 1 && day[0].PublishedTick == 1 && boundary.CreateSchedule(2).Count == 0, "8% 미만 조건 또는 일별 재발 제한 오류"); // 확률 문턱과 같은 날 재발 차단 검증
        Require(ReferenceEquals(day, success.CreateSchedule(2)) && success.CreateSchedule(3).Count == 0 && success.CreateSchedule(4).Count == 1, "거래일 재조회 또는 하루 재발 제한 오류"); // 재조회와 다음 날 냉각 기간 검증
        const string repeated = "[{\"id\":\"N2\",\"headline\":\"공급 공시\",\"source\":\"Disclosure\",\"targets\":[\"DBEN\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"small\",\"maxOccurrence\":8}]"; // 하루에 반복 가능한 종목별 기사
        var repeatedDay = new MarketNewsTimeline(new FixedRandom(0d), MarketNewsData.Parse(repeated, "[]")).CreateSchedule(2); // 발생 판정의 연속 성공 처리
        Require(repeatedDay.Select(item => item.PublishedTick).SequenceEqual(new[] { 1, 5 }), "종목당 두 건 상한 또는 3틱 이내 중복 제한 오류"); // 1틱 뒤 2~4틱까지 대상 재등장 제한 확인
    }

    private static void CheckCampaignSchedule() // 실제 난수와 시트의 캠페인 일정 확인
    {
        var data = MarketNewsData.LoadDefault(); // 빌드에서 복사한 뉴스와 이벤트 JSON
        var first = new MarketNewsTimeline(42, data); // 기준 뉴스 전용 시드
        var second = new MarketNewsTimeline(42, MarketNewsData.LoadDefault()); // 별도로 불러온 데이터와 같은 시드의 대조 캠페인
        Require(first.CreateSchedule(1).Select(item => item.PublishedTick).SequenceEqual(new[] { 3, 9, 15, 22, 28 }), "첫날 다섯 기사 시각 변경"); // 기존 프로토타입 시각 보존 확인
        var fixedEvents = 0; // 캠페인에 예약된 성과 발표 횟수
        var crisisDays = new List<int>(); // 지정한 위기 거래일 목록
        for (var tradingDay = 2; tradingDay <= TradingCampaign.TradingDayLimit; tradingDay++) // 첫날 이후 모든 거래일 확인
        {
            var day = first.CreateSchedule(tradingDay); // 해당 거래일의 전체 일정
            var other = second.CreateSchedule(tradingDay); // 독립 난수로 생성한 같은 날짜 일정
            Require(day.SequenceEqual(other), "시드별 데이터 일정 재현 실패"); // 개별 제목과 공개 시각, 대상, 충격 재현 확인
            Require(day.Count(item => item.Id.StartsWith("DAILY_", StringComparison.Ordinal)) is >= 1 and <= 2, $"{tradingDay}거래일 시장 이벤트 수 불일치"); // 일별 예정 이벤트 수 확인
            for (var index = 0; index < day.Count; index++) // 각 일정의 시각과 적용 대상 확인
            {
                var item = day[index]; // 현재 검사할 뉴스 항목
                Require(item.PublishedTick + item.ImpactTicks <= MarketEngine.TicksPerSession, "폐장 뒤까지 남는 충격"); // 당일 가격에 반영 가능한 기간 확인
                Require(!day.Take(index).Any(previous => item.PublishedTick - previous.PublishedTick <= 3 && item.TargetTickers.Any(previous.Affects)), "3틱 이내 중복 종목 이벤트"); // 같은 대상의 근접 발행 방지 확인
                if (item.Id == "EARNINGS_CLBI") // 시트의 확정 성과 발표 확인
                {
                    Require((tradingDay - 15) % TradingCampaign.TradingDaysPerMonth == 0 && item.PublishedTick == 18 && item.Affects("CLBI"), "확정 성과 발표의 날짜·시각·대상 불일치"); // 월별 일정의 날짜와 장중 공개 시각 확인
                    fixedEvents++; // 반복 발생 여부 계산
                }
                if (item.Id.StartsWith("CRISIS_", StringComparison.Ordinal)) // 시트에서 예약한 시장 위기 확인
                {
                    Require(item.TargetTickers.Count == StockCatalog.All.Count && item.GetReturnAt(item.PublishedTick + 1) < 0d, "시장 위기의 대상 또는 방향 불일치"); // 위기의 전 종목 하락 충격 확인
                    crisisDays.Add(tradingDay); // 발생한 시장 위기 거래일 기록
                }
            }
        }
        Require(fixedEvents == TradingCampaign.TradingDayLimit / TradingCampaign.TradingDaysPerMonth, "캠페인 월별 성과 발표 누락 또는 중복"); // 캠페인의 모든 달별 성과 발표 보장
        Require(crisisDays.SequenceEqual(new[] { 48, 133 }), "3개월차·7개월차 위기 일정 누락"); // 계획된 시장 위기 발생일 확인
    }

    private static void CheckMarketPublication() // 엔진의 날짜 전환과 차례별 가격 반영 확인
    {
        const string events = "[{\"id\":\"SECTOR\",\"name\":\"반도체 공시\",\"source\":\"Disclosure\",\"targets\":[\"semiconductor\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"scripted\",\"tradingDay\":2,\"publishedTick\":2},{\"id\":\"MARKET\",\"name\":\"시장 공시\",\"source\":\"Disclosure\",\"targets\":[\"ALL\"],\"impactMin\":0.05,\"impactMax\":0.05,\"category\":\"scripted\",\"tradingDay\":2,\"publishedTick\":7}]"; // 같은 거래일의 산업군 이벤트와 시장 이벤트
        var timeline = new MarketNewsTimeline(42, MarketNewsData.Parse("[]", events)); // 다른 가격 난수를 사용한 일정 엔진
        var market = new MarketEngine(new FixedRandom(0d), newsTimeline: timeline); // 기본 시세 변동을 없앤 실제 시장 엔진
        market.AdvanceGameMinutes(MarketEngine.TicksPerSession * MarketEngine.MinutesPerTick); // 첫날 폐장까지 진행
        Require(market.PublishedNews.Count == 0 && market.TryOpenNextTradingDay() && market.TradingDay == 2, "첫날 노출 또는 다음 거래일 일정 연결 실패"); // 첫날 기사 미공개와 다음 날 정상 개장 확인
        var opening = market.Quotes.Select(quote => quote.Price).ToArray(); // 개장 갭을 적용한 당일 시작 가격
        market.AdvanceGameMinutes(20); // 산업군 이벤트 공개 시점 도달
        Require(market.PublishedNews.Count == 1 && market.PublishedNews[0].PublishedTime == market.MarketTime && market.Quotes.Select(quote => quote.Price).SequenceEqual(opening), "둘째 날 발행 시각 또는 공개 틱 가격 오류"); // 공개와 가격 충격의 선후 관계 확인
        market.AdvanceGameMinutes(10); // 다음 틱부터 반도체 종목 가격 갱신
        for (var index = 0; index < market.Quotes.Count; index++) // 등록 종목별 산업군 충격 검사
        {
            var quote = market.Quotes[index]; // 충격 반영 뒤 종목 시세
            Require((quote.Price > opening[index]) == (quote.Ticker == "TRSC"), "산업군 뉴스가 다른 종목에 반영됨"); // 산업군에 해당하는 종목에만 상승 확인
        }
        market.AdvanceGameMinutes(40); // 10시 10분의 시장 이벤트 공개
        Require(market.PublishedNews.Count == 2 && market.PublishedNews[1].Id == "MARKET", "시장 이벤트 공개 누락"); // 둘째 날 시장 이벤트 시각 확인
        var before = market.Quotes.Select(quote => quote.Price).ToArray(); // 시장 이벤트 가격 반영 직전 시세
        market.AdvanceGameMinutes(10); // 시장 충격을 적용할 다음 틱 진행
        Require(market.Quotes.Select((quote, index) => quote.Price > before[index]).All(rose => rose), "시장 이벤트가 일부 종목에서 누락됨"); // 전체 여섯 종목에 가격 반영 확인
    }

    private static void Require(bool condition, string message) // 검증 실패의 구체적인 원인 전달
    {
        if (!condition) // 테스트 실패 조건 확인
        {
            throw new InvalidOperationException(message); // 실패한 요구 사항 표기
        }
    }

    private sealed class FixedRandom : Random // 확률 경계를 재현하는 고정 난수
    {
        private readonly double value; // 고정된 확률 결과

        internal FixedRandom(double value) // 테스트할 경계값 저장
        {
            this.value = value; // 고정 난수 초기화
        }

        public override double NextDouble() => value; // 매 호출에 동일한 확률 반환
        public override int Next(int maxValue) => 0; // 가능한 자리 중 첫 번째 반환
    }
}
