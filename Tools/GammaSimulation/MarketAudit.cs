using System; // 시세의 실측과 변동 계산
using System.Collections.Generic; // 날짜별 공개 및 기사 연결 자료
using System.Linq; // 전체 종목과 공개 이력 순회
using System.Threading.Tasks; // 독립 시드를 고정 순서로 기록하는 병렬 실행
using ProjectGamma.Market; // 배포 게임의 가격과 뉴스 엔진

internal static partial class MarketAudit // 보통 난이도 시장의 252거래일 실증
{
    private const double NumericTolerance = 1e-12d; // 소수 충격 합산의 경계 오차
    private const double LargeShock = 0.15d; // 기준 충격 절대값 15% 이상
    private const double SmallShock = 0.08d; // 소규모 충격의 8% 상한
    private static readonly (string Id, int Day, int Tick)[] crises = { ("CRISIS_CREDIT", 48, 22), ("CRISIS_DEMAND", 133, 15) }; // 현재 배포 자료의 두 시장 위기와 공개 시점

    private sealed class PriceRun // 종목과 시드별 가격 원본 요약
    {
        internal int Base; // 첫 거래일 시가 기준
        internal int Min; // 전체 세션의 관측 최저가
        internal int Max; // 전체 세션의 관측 최고가
        internal int Close; // 현재까지 마지막으로 관측한 종가
        internal int DailyViolations; // 시가 기준 제한 범위를 벗어난 종목 거래일
        internal int PreviousCloseViolations; // 전일 종가 기준 범위를 벗어난 종목 거래일
        internal int LowerHits; // 시가 기준 하한에 닿은 종목 거래일
        internal int UpperHits; // 시가 기준 상한에 닿은 종목 거래일
        internal int SplitThresholdDays; // 기준가 20배를 넘어선 종목 거래일
        internal double LowestSessionReturn; // 시가 대비 가장 낮은 관측 수익률
        internal double HighestSessionReturn; // 시가 대비 가장 높은 관측 수익률
        internal double LogReturnSum; // 직전 종가 대비 수익률의 로그 합
        internal double LogReturnSquareSum; // 직전 종가 대비 수익률 로그의 제곱합
        internal double PriceReturn => (double)Close / Base - 1d; // 252거래일의 연간 가격 수익률
        internal double ObservedVolatility => Math.Sqrt(Math.Max(0d, LogReturnSquareSum / TradingCampaign.TradingDayLimit - Math.Pow(LogReturnSum / TradingCampaign.TradingDayLimit, 2d))); // 시드별 일간 로그 수익률의 모집단 변동성

        internal PriceRun(int price) // 시가로 전체 캠페인의 범위 시작
        {
            Base = Min = Max = Close = price; // 첫 공개 가격이 최저가와 최고가 후보
        }

        internal void Record(IReadOnlyList<MarketCandle> session, int open) // 해당 거래일의 39개 실측 가격 봉 집계
        {
            var high = open; // 첫 가격을 상단 후보로 사용
            var low = open; // 첫 가격을 하단 후보로 사용
            foreach (var candle in session) // 엔진의 실제 10분봉 극값 포함
            {
                high = Math.Max(high, candle.High); // 현재 거래일의 가장 높은 관측 가격
                low = Math.Min(low, candle.Low); // 현재 거래일의 가장 낮은 관측 가격
            }
            var previousClose = Close; // 하룻밤의 갭을 포함한 비교 기준
            Close = session[session.Count - 1].Close; // 그날 거래의 실제 종가
            Min = Math.Min(Min, low); // 전체 저점 기록
            Max = Math.Max(Max, high); // 전체 고점 기록
            var lower = (open * 7L + 9L) / 10L; // 원 단위 올림을 적용한 시가 대비 하한
            var upper = Math.Min(int.MaxValue, open * 13L / 10L); // 원 단위 내림을 적용한 시가 대비 상한
            DailyViolations += low < lower || high > upper ? 1 : 0; // 시가 대비 ±30% 제한 위반 여부
            PreviousCloseViolations += low * 10L < previousClose * 7L || high * 10L > previousClose * 13L ? 1 : 0; // 전일 종가 대비 ±30% 범위의 초과 여부
            LowerHits += low == lower ? 1 : 0; // 당일 하한가를 정확히 방문했는지 표시
            UpperHits += high == upper ? 1 : 0; // 당일 상한가를 정확히 방문했는지 표시
            SplitThresholdDays += high > Base * 20L ? 1 : 0; // 기획의 1대5 분할 시세 조건에 해당한 거래일
            LowestSessionReturn = Math.Min(LowestSessionReturn, (double)low / open - 1d); // 당일 시작 가격에 대한 최소 비율
            HighestSessionReturn = Math.Max(HighestSessionReturn, (double)high / open - 1d); // 당일 시작 가격에 대한 최대 비율
            var logReturn = Math.Log((double)Close / previousClose); // 갭을 포함한 일별 종가 로그 수익률
            LogReturnSum += logReturn; // 캠페인 동안 일별 변동성 계산 자료
            LogReturnSquareSum += logReturn * logReturn; // 로그 수익률의 제곱 평균 계산 자료
        }
    }

    private sealed class MonthRun // 월별 실측 발행 건수와 가격 충격
    {
        internal int Published; // 확인을 포함한 화면의 전체 발행 건수
        internal int Originals; // 확인을 제외한 원본 발행 건수
        internal int LowReliability; // 커뮤니티 루머와 출처 불명의 기사 건수
        internal int False; // 원본의 실제 거짓 판정 건수
        internal int Large; // 원본 충격 절대값이 15% 이상인 건수
        internal int LargeWithSensitivity; // 대상 종목 중 민감도 적용 후 15% 이상인 원본 건수
        internal int LargeCorrections; // 확인 기사 중 15% 이상인 충격 건수
        internal int OverSmall; // 원본 충격 절대값이 소형 상한 8%를 넘는 건수
        internal int DaysInTarget; // 그날 실제 발행 건수가 3~5인 거래일
    }

    private sealed class TimelineRun // 검증한 모든 공개 순서와 위기 진행
    {
        internal int Corrections; // 확인 기사 발행 수
        internal int InvalidCorrections; // 원본 키·방향·지연·배율 검증 실패 수
        internal int Forecasts; // 발행한 원문에 붙은 후속 일정 수
        internal int FollowUps; // 실제 발행한 후속 발표 수
        internal int InvalidFollowUps; // 연결·공개일·시각·발표 내용의 오류 수
        internal int InvalidPublication; // 실제 진행과 공개 예정 시각이 어긋난 건수
        internal int TrialStart; // 12일 20틱의 임상 진입 발행 수
        internal int TrialSuccess; // 27일 15틱의 임상 성공 공시 수
        internal int TrialFailure; // 27일 15틱의 임상 실패 공시 수
        internal int FirstCrisis; // 48일 22틱 위기 발행 수
        internal int SecondCrisis; // 133일 15틱 위기 발행 수
        internal readonly double[] CrisisSameDay = new double[crises.Length]; // 여섯 종목의 첫날 동일금액 평균
        internal readonly double[] CrisisSevenDays = new double[crises.Length]; // 여섯 종목의 7거래일 동일금액 평균
    }

    private sealed record AuditRun(int Seed, PriceRun[] Prices, MonthRun[] Months, TimelineRun Timeline); // 재현용 시드와 실제 관측 요약

    internal static void Run(string directory, int count, int firstSeed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains, string newsHash, string eventsHash, string chainsHash) // 배포 데이터로 시장 감사와 재현 파일 작성
    {
        var runs = new AuditRun[count]; // 정렬과 재현을 위해 시드 순으로 확보한 결과 칸
        Parallel.For(0, count, index => runs[index] = Observe(firstSeed + index, definitions, chains)); // 결과 순서에 의존하지 않는 병렬 시장 실행
        WriteAudit(directory, runs, newsHash, eventsHash, chainsHash); // 요약 및 시드별 원본 결과 출력
        Console.WriteLine($"시장 {count:N0}회 × {TradingCampaign.TradingDayLimit}거래일 완료. 결과 폴더 {directory}"); // 조기 종료 없이 완료한 시장 수 안내
    }

    private static AuditRun Observe(int seed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains) // 실제 게임 엔진으로 연간 시세 직접 수집
    {
        var engine = MarketSimulation.CreateEngine(seed, definitions, chains); // 보통 난이도와 배포 일정으로 시장 초기화
        var prices = engine.Quotes.Select(quote => new PriceRun(quote.Price)).ToArray(); // 잠겨 있는 종목도 거래소에서 함께 시세를 생성
        var opens = new int[prices.Length]; // 실제 개장 틱에서 기록할 당일 기준가
        var months = Enumerable.Range(0, TradingCampaign.TradingDayLimit / TradingCampaign.TradingDaysPerMonth).Select(_ => new MonthRun()).ToArray(); // 정확한 21거래일 단위의 통계 슬롯
        var timeline = new TimelineRun(); // 공개 틱과 사후 기사 확인의 시드별 결과
        var seen = new Dictionary<(string Id, int Day, int Tick), MarketNews>(); // 실제 발행된 원본을 일정·정정이 참고할 키
        var corrections = new HashSet<(string Id, int Day, int Tick)>(); // 거짓 원본당 하나의 확인 유무 검사
        var followUps = new HashSet<(string Id, int Day, int Tick)>(); // 예약한 원본당 하나의 발표 유무 검사
        var initialCrisisPrices = new int[crises.Length, prices.Length]; // 알려진 위기의 공개 틱에 실제 보인 자료
        var publicationCursor = 0; // 현재 장에 실제 발행된 기사 중 처리한 수
        engine.Ticked += () => CheckPublication(engine, timeline, ref publicationCursor); // 공개 예정일과 엔진 알림의 실제 틱 일치 확인
        for (var day = 1; day <= TradingCampaign.TradingDayLimit; day++) // 캠페인 경제나 거래 중단 없이 시장을 연간 실행
        {
            publicationCursor = 0; // 새로운 거래일의 발행 목록은 비어 있는 상태
            if (day > 1 && !engine.TryOpenNextTradingDay()) // 이전 장이 닫혀 실제 개장이 가능한지 확인
            {
                throw new InvalidOperationException($"시드 {seed}, {day}거래일 시장 개장 실패"); // 데이터 집계 전에 날짜 전환 오류 전달
            }
            CheckPublication(engine, timeline, ref publicationCursor); // 시가에 공개한 초기 뉴스도 검증
            for (var index = 0; index < prices.Length; index++) // 진짜 개장 가격을 종목별 저장
            {
                opens[index] = engine.Quotes[index].Price; // 장 마감 후에는 확인할 수 없는 당일 시가
            }
            engine.AdvanceGameMinutes(MarketEngine.TicksPerSession * MarketEngine.MinutesPerTick); // 게임의 실제 시계로 39개 틱 전체 처리
            if (engine.IsOpen || engine.TradingDay != day || engine.TickCount != MarketEngine.TicksPerSession) // 예정된 거래일과 틱 수 검증
            {
                throw new InvalidOperationException($"시드 {seed}, {day}거래일 시장 마감 불일치"); // 실제 실행에 빠진 자료가 있을 때 실패
            }
            for (var index = 0; index < prices.Length; index++) // 실제로 생성된 종목별 관측 시세
            {
                prices[index].Record(engine.GetCandles(index), opens[index]); // 당일 고·저가와 종가 및 상하한 집계
            }
            var month = months[(day - 1) / TradingCampaign.TradingDaysPerMonth]; // 발행 날짜의 캠페인 월
            var count = engine.PublishedNews.Count; // 현재 날짜의 화면 발행 건수
            month.DaysInTarget += count >= 3 && count <= 5 ? 1 : 0; // 하루 3~5건에 드는 날짜 수
            foreach (var news in engine.PublishedNews) // 예정표 대신 실제 발행한 원문과 확인만 사용
            {
                ObserveNews(news, month, timeline, seen, corrections, followUps, chains); // 진위·충격·공개 연결의 실측 확인
            }
            ObserveCrisis(engine, timeline, initialCrisisPrices); // 두 공식 위기의 실제 종가 변화를 별도 집계
        }
        timeline.InvalidCorrections += seen.Count(entry => !entry.Value.IsTrue && !corrections.Contains(entry.Key)); // 연간 발행한 거짓 정보의 정정 누락 확인
        timeline.InvalidFollowUps += seen.Count(entry => entry.Value.FollowUpDay > 0 && !followUps.Contains(entry.Key)); // 아직 결과가 없는 공개 일정 확인
        return new AuditRun(seed, prices, months, timeline); // 해당 시드에서 실측한 연간 원본 기록
    }

    private static void CheckPublication(MarketEngine engine, TimelineRun timeline, ref int cursor) // 앞선 공개 기록을 다시 집계하지 않는 시간 검증
    {
        while (cursor < engine.PublishedNews.Count) // 시가와 각 틱에 새로 발행한 모든 기사 검사
        {
            var article = engine.PublishedNews[cursor++]; // 실제 출시 목록에 처음 등장한 기사
            timeline.InvalidPublication += article.TradingDay == engine.TradingDay && article.PublishedTick == engine.TickCount && article.FirstImpactTick == engine.TickCount + 1 && article.LastImpactTick <= MarketEngine.TicksPerSession ? 0 : 1; // 선공개와 다음 틱부터의 장중 반영 검증
        }
    }

    private static void ObserveNews(MarketNews news, MonthRun month, TimelineRun timeline, Dictionary<(string Id, int Day, int Tick), MarketNews> seen, HashSet<(string Id, int Day, int Tick)> corrections, HashSet<(string Id, int Day, int Tick)> followUps, IReadOnlyDictionary<string, MarketEventChain> chains) // 공개 기사 한 건의 원본과 역충격 또는 후속 일정 검증
    {
        month.Published++; // 화면에 공개한 전체 기사 건수
        var shock = TotalShock(news); // 해당 시드의 뉴스 반영분 총합
        if (!string.IsNullOrEmpty(news.CorrectionOfId)) // 독립 원문과 거짓 정보를 정정하는 공시 구분
        {
            timeline.Corrections++; // 확인 공시는 원본과 별도 집계
            month.LargeCorrections += IsLarge(shock) ? 1 : 0; // 대형 정정 충격 횟수 기록
            var key = (news.CorrectionOfId, news.TradingDay, news.CorrectionOfTick); // 확인 공시가 참조한 정확한 공개 시점
            var delay = news.PublishedTick - news.CorrectionOfTick; // 원본과 실제 확인 공시의 틱 간격
            if (!seen.TryGetValue(key, out var original) || original.IsTrue || delay < 1 || delay > 6 || !corrections.Add(key)) // 원본 존재, 진위와 한 번만 발행되는지 확인
            {
                timeline.InvalidCorrections++; // 원본 또는 발생 시각 오류 수
                return; // 유효한 원본에만 역충격 확인
            }
            var ratio = -shock / TotalShock(original); // 반대 방향의 원래 충격 대비 비율
            timeline.InvalidCorrections += ratio >= 1.2d - NumericTolerance && ratio <= 1.5d + NumericTolerance ? 0 : 1; // 원래 기사와 반대 방향 120~150% 검증
            return; // 확인을 제외한 진위 비율에 중복 포함 방지
        }

        month.Originals++; // 정정을 제외한 실제 공개 원문 수
        month.LowReliability += news.ReliabilityPercent <= 40 ? 1 : 0; // 루머 이하에 해당하는 원문 횟수
        month.False += news.IsTrue ? 0 : 1; // 작성 시드에서 실제 거짓으로 결정한 횟수
        month.Large += IsLarge(shock) ? 1 : 0; // 민감도 적용 전 절대 충격 15% 이상 원문 수
        month.LargeWithSensitivity += StockCatalog.All.Any(stock => news.Affects(stock.OpeningQuote.Ticker) && IsLarge(shock * (news.ReliabilityPercent <= 40 ? stock.RumorSensitivity : stock.EventSensitivity))) ? 1 : 0; // 실제 대상 종목 민감도 기준의 15% 이상 원문 수
        month.OverSmall += Math.Abs(shock) > SmallShock + NumericTolerance ? 1 : 0; // 첫 달 소규모 한정 검증과 함께 사용할 횟수
        timeline.Forecasts += news.FollowUpDay > 0 ? 1 : 0; // 실제 발행한 일정 예고 건수
        if (!string.IsNullOrEmpty(news.Predecessor.Id)) // 실제 후속 결과가 연간 발행 이력에 나타난 경우
        {
            timeline.FollowUps++; // 실제 결과 발행 건수
            var key = (news.Predecessor.Id, news.Predecessor.Day, news.Predecessor.Tick); // 결과가 참조한 선행 원본의 실제 키
            var valid = seen.TryGetValue(key, out var original) && original.IsTrue && original.FollowUpDay == news.TradingDay // 이전에 공개된 실제 원본에 기록한 일정과 비교
                && chains != null && chains.TryGetValue(key.Id, out var chain) && original.FollowUpTitle == chain.ForecastTitle // 원본의 공개 일정 제목과 규칙 연결
                && news.TradingDay == key.Day + chain.DelayDays && news.PublishedTick == chain.PublishedTick // 예고 이후 정확한 일자와 장중 시각 적용
                && (news.Id == chain.Positive.Id || news.Id == chain.Negative.Id) && followUps.Add(key); // 실제 성공·실패 결과 중 하나의 발표만 허용
            timeline.InvalidFollowUps += valid ? 0 : 1; // 발표 위반 검증 결과
        }
        if (!seen.TryAdd((news.Id, news.TradingDay, news.PublishedTick), news)) // 실제 같은 시각의 원본 ID 중복 확인
        {
            timeline.InvalidPublication++; // 같은 공개 자료가 두 번 등록된 경우
        }
        timeline.TrialStart += news.Id == "TRIAL_START_CLBI" && news.TradingDay == 12 && news.PublishedTick == 20 ? 1 : 0; // 셀리언바이오 12일 임상 시작 횟수
        timeline.TrialSuccess += news.Id == "TRIAL_SUCCESS_CLBI" && news.TradingDay == 27 && news.PublishedTick == 15 ? 1 : 0; // 27일 성공 발표 횟수
        timeline.TrialFailure += news.Id == "TRIAL_FAILURE_CLBI" && news.TradingDay == 27 && news.PublishedTick == 15 ? 1 : 0; // 27일 실패 발표 횟수
    }

    private static double TotalShock(MarketNews news) // 이벤트 강도 합산에 사용하는 실제 게임의 분할 충격 API
    {
        var total = 0d; // 출처별 모든 분할분의 합계 시작점
        for (var tick = news.FirstImpactTick; tick <= news.LastImpactTick; tick++) // 반영 예정 범위 전체의 충격 조회
        {
            total += news.GetReturnAt(tick); // 현재 대상에 적용하기 전 원래 뉴스 충격
        }
        return total; // 기사별 총 충격
    }

    private static bool IsLarge(double shock) => Math.Abs(shock) + NumericTolerance >= LargeShock; // 기획의 15% 이상 경계 판정

    private static void ObserveCrisis(MarketEngine engine, TimelineRun timeline, int[,] initialPrices) // 위기 공개 틱에서 당일 및 7거래일 뒤의 실제 시세 관측
    {
        for (var crisis = 0; crisis < crises.Length; crisis++) // 현재 데이터의 두 스크립트 검증
        {
            var spec = crises[crisis]; // 현재 검증할 공식 기사 시점
            if (engine.TradingDay == spec.Day && engine.PublishedNews.Any(news => news.Id == spec.Id && news.PublishedTick == spec.Tick)) // 실제로 계획된 날과 틱에 위기가 공개되었는지 확인
            {
                timeline.FirstCrisis += crisis == 0 ? 1 : 0; // 3개월차 실제 위기 공개 횟수
                timeline.SecondCrisis += crisis == 1 ? 1 : 0; // 7개월차 실제 위기 공개 횟수
                for (var index = 0; index < engine.Quotes.Count; index++) // 공개와 동시에 관측한 실제 여섯 종목 가격
                {
                    var initial = engine.GetCandles(index)[spec.Tick - 1].Close; // 다음 틱의 기사 충격을 반영하기 전 마지막 가격
                    initialPrices[crisis, index] = initial; // 이후 엿새가 지나도 남겨둘 기준가
                    timeline.CrisisSameDay[crisis] += ((double)engine.Quotes[index].Price / initial - 1d) / engine.Quotes.Count; // 시세 동일비중의 당일 누적 등락
                }
            }
            if (engine.TradingDay == spec.Day + 6 && initialPrices[crisis, 0] > 0) // 발행 당일을 포함한 7거래일 종가 확보
            {
                for (var index = 0; index < engine.Quotes.Count; index++) // 같은 기준가를 유지한 여섯 종목 순회
                {
                    timeline.CrisisSevenDays[crisis] += ((double)engine.Quotes[index].Price / initialPrices[crisis, index] - 1d) / engine.Quotes.Count; // 전체 구간의 관측 수익률 평균
                }
            }
        }
    }
}
