using System; // 시드 난수와 틱 간격 계산
using System.Collections.Generic; // 일별 일정과 캠페인 발생 기록
using System.Linq; // 발생 후보와 공개 목록 정렬

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal sealed class MarketNewsTimeline // 거래일마다 뉴스·이벤트의 공개 일정 생성
    {
        private const int MinimumSpacing = 4; // 동일 종목 뉴스의 최소 발행 틱 간격
        private const int DailyStockLimit = 2; // 종목별 하루 일반 뉴스 발생 상한
        private const int RecentHistoryLimit = 20; // 재추첨 가중치에 반영하는 최근 기사 수
        private const int CrisisCooldownDays = 20; // 캠페인 시장 위기의 공통 재발 제한
        private readonly Random random; // 가격 난수에서 분리한 뉴스 발생 난수
        private readonly Random truthRandom; // 기사 발생과 독립된 진위·정정 난수
        private readonly IReadOnlyList<MarketNewsDefinition> definitions; // 검증한 뉴스·이벤트 정의
        private readonly IReadOnlyDictionary<string, MarketEventChain> chains; // 선행 기사와 결과 발표 사이의 규칙
        private readonly Dictionary<int, List<(MarketNewsDefinition Definition, int Tick, MarketNewsReference Predecessor)>> pendingResults = new Dictionary<int, List<(MarketNewsDefinition, int, MarketNewsReference)>>(); // 결과 예정일별 공개 전 후속 기사
        private readonly List<IReadOnlyList<MarketNews>> schedules = new List<IReadOnlyList<MarketNews>>(); // 재생성하지 않는 거래일별 전체 공개 일정
        private readonly Dictionary<string, (int Count, int LastTradingDay)> occurrence = new Dictionary<string, (int, int)>(); // ID별 발생 횟수와 마지막 거래일
        private readonly Queue<string> recentIds = new Queue<string>(); // 최근 기사 ID와 재추첨 기록
        private int lastCrisisDay; // 이전 시장 위기가 발생한 거래일

        internal MarketNewsTimeline(int seed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains = null) : this(new Random(seed ^ 0x45D2AB17), definitions, new Random(seed ^ 0x28716FC3), chains) // 발생과 진위에 서로 다른 시드 배정
        {
        }

        internal MarketNewsTimeline(Random random, IReadOnlyList<MarketNewsDefinition> definitions, Random truthRandom = null, IReadOnlyDictionary<string, MarketEventChain> chains = null) // 시드 재현 또는 확률 테스트용 난수 연결
        {
            this.random = random ?? throw new ArgumentNullException(nameof(random)); // 뉴스 발생 난수 저장
            this.truthRandom = truthRandom ?? new Random(0); // 명시하지 않은 테스트에서도 진위를 동일하게 재현
            this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions)); // 본문과 발생 조건 저장
            this.chains = chains; // 지정한 연속 이벤트의 일정과 분기 연결
        }

        internal IReadOnlyList<MarketNews> CreateSchedule(int tradingDay) // 해당 거래일의 시간순 뉴스·이벤트 일정 조회
        {
            if (tradingDay < 1) // 거래일은 첫날부터 시작하는지 검사
            {
                throw new ArgumentOutOfRangeException(nameof(tradingDay)); // 유효하지 않은 거래일 거절
            }
            while (schedules.Count < tradingDay) // 이전 거래일부터 발생 순서대로 계산
            {
                schedules.Add(BuildDay(schedules.Count + 1)); // 일정 재조회 시 상태 중복 변경 방지
            }
            return schedules[tradingDay - 1]; // 요청한 거래일의 읽기 전용 일정 반환
        }

        private IReadOnlyList<MarketNews> BuildDay(int tradingDay) // 한 거래일의 확정 일정과 발생 추첨 처리
        {
            var day = new List<MarketNews>(); // 조건을 만족한 당일 발생 기사
            if (pendingResults.Remove(tradingDay, out var results)) // 오늘 공개할 후속 발표 확인
            {
                foreach (var result in results) // 이전 거래일에 예약한 결과 순회
                {
                    Add(result.Definition, result.Tick, tradingDay, day, result.Predecessor); // 정확한 틱에 선행 기사와 연결된 결과 추가
                }
            }
            var scripted = definitions.Where(item => IsScheduledFor(item, tradingDay)).OrderBy(item => item.PublishedTick); // 날짜가 일치하는 고정 일정
            foreach (var item in scripted) // 지정된 공개 시각 순회
            {
                if (CanUse(item, tradingDay) && CanPlace(item, item.PublishedTick, day)) // 중복·재발 조건을 충족한 확정 일정 확인
                {
                    Add(item, item.PublishedTick, tradingDay, day); // 먼저 정해진 이벤트 자리 확보
                }
            }
            if (tradingDay > 1) // 첫날의 튜토리얼 뉴스 시각 보존
            {
                var dailyCount = random.Next(2) + 1; // 한 거래일의 시장 이벤트 목표 한두 건
                for (var index = 0; index < dailyCount; index++) // 일별 시장 이벤트 자리 배정
                {
                    TryAddDaily(MarketNewsCategory.Daily, tradingDay, day); // 시장 이벤트를 확률 없이 일별 추가
                }
                TryAddDaily(MarketNewsCategory.Rumor, tradingDay, day); // 루머의 거래일당 발생 판정
                TryAddDaily(MarketNewsCategory.Medium, tradingDay, day); // 중규모 이벤트의 거래일당 발생 판정
                TryAddDaily(MarketNewsCategory.Block, tradingDay, day); // 기관 거래의 거래일당 발생 판정
                for (var tick = 1; tick < MarketEngine.TicksPerSession; tick++) // 가격에 반영 가능한 장중 공개 틱 순회
                {
                    TryAddSmall(tradingDay, tick, day); // 소규모 뉴스의 틱별 발생 판정
                }
            }

            var ordered = day.OrderBy(item => item.PublishedTick).ToArray(); // 일반 뉴스의 발생 이력에 사용할 순서
            foreach (var item in ordered) // 시간순으로 최근 기록 갱신
            {
                recentIds.Enqueue(item.Id); // 당일 공개 기사 ID를 최신 기록에 추가
                if (recentIds.Count > RecentHistoryLimit) // 최근 스무 건의 범위를 넘겼는지 확인
                {
                    recentIds.Dequeue(); // 가장 오래된 기사 기록 제외
                }
            }
            foreach (var item in ordered) // 원본 발생 제한과 별도로 거짓 정보의 확인 기사 처리
            {
                if (!item.IsTrue) // 실제로 거짓인 원본 한 건마다 확인
                {
                    var latestDelay = Math.Min(6, MarketEngine.TicksPerSession - 1 - item.PublishedTick); // 확인 기사 충격을 폐장 전까지 적용할 가용 시간
                    var delay = truthRandom.Next(latestDelay) + 1; // 공개 이후 1~6틱 중 확인할 시점
                    var multiplier = 1.2d + truthRandom.NextDouble() * 0.3d; // 원충격에 적용할 역방향 120~150% 배율
                    day.Add(item.CreateCorrection(item.PublishedTick + delay, multiplier)); // 일반 기사 다음에 공개할 정정 일정 추가
                }
            }
            return Array.AsReadOnly(day.OrderBy(item => item.PublishedTick).ToArray()); // 원본과 정정을 함께 시간순 공개
        }

        private static bool IsScheduledFor(MarketNewsDefinition item, int tradingDay) // 고정 이벤트와 월별 실적 발표 날짜 확인
        {
            var daysSinceFirst = tradingDay - item.TradingDay; // 최초 예약일로부터 흐른 거래일
            return daysSinceFirst == 0 || (item.Category == MarketNewsCategory.Earnings && daysSinceFirst > 0 && daysSinceFirst % TradingCampaign.TradingDaysPerMonth == 0); // 최초 예약일과 매월 같은 거래일의 공개 일정
        }

        private void TryAddDaily(MarketNewsCategory category, int tradingDay, List<MarketNews> day) // 일별 후보와 공개 시간 선택
        {
            var candidates = definitions.Where(item => item.Category == category && CanUse(item, tradingDay) && !day.Any(published => published.Id == item.Id)) // 당일에 아직 발생하지 않은 후보 확인
                .Select(item => (Item: item, Slots: Enumerable.Range(1, item.LatestTick).Where(tick => CanPlace(item, tick, day)).ToArray())) // 각 후보를 배치할 공개 가능 틱 조사
                .Where(candidate => candidate.Slots.Length > 0).ToArray(); // 공개 가능한 자리의 후보만 추첨
            var chosen = Choose(candidates, candidate => candidate.Item); // 최근 발생 빈도를 반영한 후보 추첨
            if (chosen.Item == null || (category != MarketNewsCategory.Daily && random.NextDouble() >= chosen.Item.Probability)) // 후보 부재 또는 일별 확률 실패 확인
            {
                return; // 해당 분류의 일정 미발생
            }
            Add(chosen.Item, chosen.Slots[random.Next(chosen.Slots.Length)], tradingDay, day); // 뽑힌 이벤트를 공개 가능한 틱에 배정
        }

        private void TryAddSmall(int tradingDay, int tick, List<MarketNews> day) // 한 장중 틱의 소규모 뉴스 발생 처리
        {
            var candidates = definitions.Where(item => item.Category == MarketNewsCategory.Small && CanUse(item, tradingDay) && CanPlace(item, tick, day)).ToArray(); // 종목과 시간 조건을 충족한 소규모 기사
            var chosen = Choose(candidates, candidate => candidate); // 최근에 덜 등장한 기사에 더 높은 가중치 적용
            if (chosen != null && random.NextDouble() < chosen.Probability) // 기본 8% 또는 데이터에 설정한 발생 확률 확인
            {
                Add(chosen, tick, tradingDay, day); // 다음 틱부터 가격에 영향을 줄 기사 생성
            }
        }

        private T Choose<T>(IReadOnlyList<T> candidates, Func<T, MarketNewsDefinition> getDefinition) // 최근 발생 기사의 재추첨 가중치 적용
        {
            if (candidates.Count < 2) // 무작위 선택이 불필요한 후보 수 확인
            {
                return candidates.Count == 1 ? candidates[0] : default; // 하나의 후보 사용 또는 추첨 생략
            }

            var weights = candidates.Select(candidate => 1d / (1 + recentIds.Count(id => id == getDefinition(candidate).Id))).ToArray(); // 최근 등장 횟수에 반비례하는 선택 가중치
            var draw = random.NextDouble() * weights.Sum(); // 모든 가중치를 합친 범위에서 선택
            for (var index = 0; index < candidates.Count - 1; index++) // 후보별 선택 구간 확인
            {
                draw -= weights[index]; // 현재 후보가 차지하는 가중치 빼기
                if (draw < 0d) // 현재 후보의 선택 구간에 난수가 속하는지 확인
                {
                    return candidates[index]; // 해당 후보 선택 완료
                }
            }
            return candidates[candidates.Count - 1]; // 남은 구간의 마지막 후보 선택
        }

        private bool CanUse(MarketNewsDefinition item, int tradingDay) // 캠페인 횟수와 재발 냉각 기간 확인
        {
            var previous = occurrence.TryGetValue(item.Id, out var record) ? record : default; // 해당 ID의 기존 발생 이력
            var idAvailable = previous.Count < item.MaxOccurrence && (previous.Count == 0 || item.CooldownDays == 0 || tradingDay - previous.LastTradingDay > item.CooldownDays); // 최대 횟수와 ID별 제한 검사
            var categoryAvailable = item.Category != MarketNewsCategory.Macro || lastCrisisDay == 0 || tradingDay - lastCrisisDay > CrisisCooldownDays; // 시장 위기 간 20거래일 제한 검사
            return idAvailable && categoryAvailable; // 모든 캠페인 중복 제한을 통과한 후보
        }

        private static bool CanPlace(MarketNewsDefinition item, int tick, List<MarketNews> day) // 가격 충격과 당일 대상의 공개 간격 확인
        {
            if (tick > item.LatestTick) // 장 마감 전 충격 반영 기간 확인
            {
                return false; // 충격을 당일에 모두 반영할 수 없는 틱 제외
            }
            foreach (var ticker in item.Tickers) // 작성 데이터와 연결된 종목별 중복 확인
            {
                var matching = day.Where(existing => existing.Affects(ticker)); // 동일 종목이 대상인 기존 이벤트 확인
                if (matching.Any(existing => Math.Abs(tick - existing.PublishedTick) < MinimumSpacing)) // 이전 또는 나중 일정과 3틱 이내 중복 확인
                {
                    return false; // 동일 대상의 근접 이벤트 생략
                }
                if (!item.IsMarketWide && matching.Count(existing => !existing.IsMarketWide) >= DailyStockLimit) // 개별 종목의 하루 뉴스 상한 확인
                {
                    return false; // 종목의 당일 허용 발생 건수 초과
                }
            }
            return true; // 대상 종목과 시각이 유효한 공개 슬롯
        }

        private void Add(MarketNewsDefinition item, int tick, int tradingDay, List<MarketNews> day, MarketNewsReference predecessor = default) // 공개 뉴스와 캠페인 발생 기록 생성
        {
            var shock = item.ImpactMin == item.ImpactMax ? item.ImpactMin : item.ImpactMin + (item.ImpactMax - item.ImpactMin) * random.NextDouble(); // 고정 충격 또는 작성 범위 안의 난수
            var isTrue = item.Source == MarketNewsSource.Disclosure || (item.FixedTruth ?? truthRandom.NextDouble() < MarketNews.GetSourceProfile(item.Source).Reliability / 100d); // 공시·고정 진위 또는 출처별 확률을 적용
            var forecast = isTrue ? ReserveFollowUp(item.Id, tradingDay, tick) : default; // 실제로 발생한 이벤트에만 후속 결과 예약
            day.Add(new MarketNews(item.Id, item.TargetLabel, item.Tickers, item.Headline, item.Body, item.Source, tick, shock, item.ImpactTicks, item.IsMarketWide, isTrue, tradingDay: tradingDay, followUpDay: forecast.Day, followUpTitle: forecast.Title, predecessor: predecessor, confirmationHeadline: item.ConfirmationHeadline, confirmationBody: item.ConfirmationBody)); // 원문과 아직 비공개인 정정문을 같은 일정에 연결
            occurrence.TryGetValue(item.Id, out var previous); // 해당 기사 ID의 이전 발생 횟수 조회
            occurrence[item.Id] = (previous.Count + 1, tradingDay); // 횟수와 최근 발생 날짜 저장
            if (item.Category == MarketNewsCategory.Macro) // 시장 위기 구분 확인
            {
                lastCrisisDay = tradingDay; // 다른 시장 위기의 재발 제한 시작
            }
        }

        private (int Day, string Title) ReserveFollowUp(string id, int tradingDay, int tick) // 선행 기사의 공개일을 기준으로 결과 발표 예약
        {
            if (chains == null || !chains.TryGetValue(id, out var chain) || tradingDay + chain.DelayDays > TradingCampaign.TradingDayLimit) // 연속 규칙과 캠페인 종료일 검증
            {
                return default; // 이 기사에는 알려 줄 다음 일정이 없음
            }
            var dueDay = tradingDay + chain.DelayDays; // 선행 기사 이후의 실제 거래일 수 적용
            if (!pendingResults.TryGetValue(dueDay, out var results)) // 같은 날짜의 다른 예약이 있는지 확인
            {
                results = new List<(MarketNewsDefinition, int, MarketNewsReference)>(); // 새로운 날짜의 결과 발표 목록 생성
                pendingResults.Add(dueDay, results); // 공개할 다음 거래일 등록
            }
            var outcome = truthRandom.NextDouble() < chain.PositiveProbability ? chain.Positive : chain.Negative; // 확률에 따른 비공개 결과 결정
            results.Add((outcome, chain.PublishedTick, new MarketNewsReference(id, tradingDay, tick))); // 예정 날짜와 시각까지 후속 발표 비공개
            return (dueDay, chain.ForecastTitle); // 결과를 밝히지 않는 일정 제목과 날짜를 표시
        }
    }
}
