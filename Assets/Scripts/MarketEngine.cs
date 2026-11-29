using System; // 시간 처리와 정규분포 계산
using System.Collections.Generic; // 읽기 전용 시세 목록
using System.Linq; // 뉴스의 시간순 정렬

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct StockQuote // 변경할 수 없는 종목 시세
    {
        public string Ticker { get; } // 종목 식별 코드
        public string Name { get; } // 종목 표시 이름
        public int Price { get; } // 원 단위 현재가

        public StockQuote(string ticker, string name, int price) // 종목 시세 생성
        {
            Ticker = ticker; // 종목 코드 저장
            Name = name; // 표시 이름 저장
            Price = price; // 현재가 저장
        }
    }

    public readonly struct MarketCandle // 변경할 수 없는 10분봉 기록
    {
        public TimeSpan OpenTime { get; } // 봉의 시작 시각
        public int Open { get; } // 구간 시작 가격
        public int High { get; } // 구간의 관측 최고가
        public int Low { get; } // 구간의 관측 최저가
        public int Close { get; } // 구간 종료 가격

        internal MarketCandle(TimeSpan openTime, int open, int close) // 두 관측값으로 캔들 생성
        {
            OpenTime = openTime; // 시작 시각 저장
            Open = open; // 시작 가격 저장
            High = Math.Max(open, close); // 관측 최고가 계산
            Low = Math.Min(open, close); // 관측 최저가 계산
            Close = close; // 종료 가격 저장
        }
    }

    public sealed partial class MarketEngine // 한 거래일의 가격과 틱 처리
    {
        public const int TicksPerSession = 39; // 한 거래일의 전체 틱 수
        internal const int MinutesPerTick = 10; // 한 틱의 게임 시간
        internal const int OpeningMinute = 9 * 60; // 오전 9시 개장
        internal const int ClosingMinute = OpeningMinute + TicksPerSession * MinutesPerTick; // 마지막 틱의 15시 30분 폐장
        private const double SecondsPerTick = 2d; // 기본 속도의 틱 간격
        private const double TickBoundaryTolerance = 1e-9d; // 누적 시간의 계산 오차 허용폭
        private const int MaxTicksPerFrame = 5; // 지연 프레임의 최대 처리 틱

        private static readonly double VolatilityScale = 1d / Math.Sqrt(TicksPerSession); // 일간 변동성의 틱 분산 비율
        private readonly Random random; // 시장 세션의 시드 난수
        private readonly List<MarketCandle>[] candleHistory; // 종목별 거래일 캔들 이력
        private readonly IReadOnlyList<MarketCandle>[] candleViews; // 종목별 공개 읽기 전용 이력
        private readonly MarketNewsTimeline newsTimeline; // 거래일별 기사와 이벤트의 발생 규칙
        private MarketNews[] newsSchedule; // 해당 거래일의 시장 틱 단위 뉴스 일정
        private readonly List<MarketNews> publishedNews = new List<MarketNews>(); // 실제 공개된 뉴스 이력
        private readonly List<MarketNews> newsHistory = new List<MarketNews>(); // 전체 캠페인의 공개 뉴스 기록
        private readonly int[] openingPrices; // 당일 가격 제한의 기준 시가
        private double remainingSeconds; // 한 틱에 못 미친 누적 시간
        private bool advancing; // 틱 처리 중 재진입 감시
        private bool campaignEnded; // 최종 결산 이후 추가 틱과 개장 차단

        public CampaignDifficulty Difficulty { get; } // 저장과 캠페인이 공유하는 난이도
        public CampaignDifficultySettings DifficultySettings { get; } // 가격·부채·생활비의 선택 난이도 수치
        public IReadOnlyList<StockQuote> Quotes { get; private set; } // 현재 틱의 전체 종목 시세
        public IReadOnlyList<MarketNews> PublishedNews { get; } // 공개 이후에만 조회하는 시간순 뉴스 목록
        public IReadOnlyList<MarketNews> NewsHistory { get; } // 이전 거래일에도 실제로 공개됐던 뉴스
        public int TickCount { get; private set; } // 처리한 거래 틱 수
        public int TradingDay { get; private set; } = 1; // 실제 체결 날짜의 기준 거래일
        internal static TimeSpan SessionOpeningTime => TimeSpan.FromMinutes(OpeningMinute); // 거래일의 개장 시각
        public TimeSpan MarketTime => SessionOpeningTime.Add(TimeSpan.FromMinutes(TickCount * MinutesPerTick)); // 현재 장중 시각
        internal int TradingMinute => OpeningMinute + TickCount * MinutesPerTick + (IsOpen ? (int)Math.Floor((remainingSeconds + TickBoundaryTolerance) * MinutesPerTick / SecondsPerTick) : 0); // 마지막 틱 이후의 분까지 포함한 시각
        public bool IsOpen => !campaignEnded && TickCount < TicksPerSession; // 캠페인 종료도 포함한 장 운영 상태
        internal bool IsUpdating => advancing; // 시세 알림 중 날짜와 시계 변경 차단
        public event Action Ticked; // 전체 시세 갱신 완료 알림
        public IReadOnlyList<MarketCandle> GetCandles(int stockIndex) => candleViews[stockIndex]; // 시세 목록 순서에 따른 종목의 캔들 조회
        internal int MaximumOpeningPrice(int stockIndex) => (int)Math.Min(int.MaxValue, Quotes[stockIndex].Price * 103L / 100L); // 현재 종가에서 가능한 다음 시가 상한

        public MarketEngine(int seed) : this(seed, CampaignDifficulty.Normal) // 기존 보통 난이도의 개장
        {
        }

        public MarketEngine(int seed, CampaignDifficulty difficulty) : this(seed, MarketNewsData.LoadReplayBundle(), difficulty) // 선택한 난이도와 시작 데이터로 개장
        {
        }

        internal MarketEngine(Random random, IEnumerable<MarketNews> news = null, MarketNewsTimeline newsTimeline = null, CampaignDifficulty difficulty = CampaignDifficulty.Normal) // 가격 난수와 뉴스 일정 초기화
        {
            Difficulty = difficulty; // 시장에서 유지할 선택 난이도
            DifficultySettings = CampaignDifficultySettings.For(difficulty); // 시작 값과 가격 배율의 공통 기준
            this.random = random ?? throw new ArgumentNullException(nameof(random)); // 난수 공급원 저장
            this.newsTimeline = newsTimeline; // 날짜 전환에 사용할 뉴스 발생 규칙 저장
            newsSchedule = (news ?? newsTimeline?.CreateSchedule(TradingDay))?.OrderBy(item => item.PublishedTick).ToArray() ?? Array.Empty<MarketNews>(); // 첫날의 시간순 발행 일정 보관
            PublishedNews = publishedNews.AsReadOnly(); // 발행한 뉴스만 읽기 전용으로 공개
            NewsHistory = newsHistory.AsReadOnly(); // 실제로 발행한 전체 기간의 뉴스 기록
            var opening = new StockQuote[StockCatalog.All.Count]; // 잠긴 종목을 포함한 최초 시세 배열
            openingPrices = new int[opening.Length]; // 거래일의 기준가 배열 할당
            candleHistory = new List<MarketCandle>[opening.Length]; // 최초 종목 수만큼 이력 영역 할당
            candleViews = new IReadOnlyList<MarketCandle>[opening.Length]; // 종목별 조회 영역 할당
            for (var index = 0; index < opening.Length; index++) // 초기 종목 순회
            {
                opening[index] = StockCatalog.All[index].OpeningQuote; // 등록된 기준가로 최초 시세 배치
                openingPrices[index] = opening[index].Price; // 첫날 가격 제한의 시가 저장
                candleHistory[index] = new List<MarketCandle>(TicksPerSession); // 최대 한 거래일분의 이력 생성
                candleViews[index] = candleHistory[index].AsReadOnly(); // 갱신을 반영하는 읽기 전용 이력 공개
            }
            Quotes = Array.AsReadOnly(opening); // 09시 개장 시세 공개
            PublishNews(); // 개장 시점에 발행 예정인 뉴스 공개
        }

        internal bool TryOpenNextTradingDay() // 전일 종가 기준으로 다음 거래일 개장
        {
            if (campaignEnded || IsOpen || advancing) // 종료·장중·마감 알림 중의 개장 요청 차단
            {
                return false; // 현재 시장 상태 유지
            }

            var open = new StockQuote[Quotes.Count]; // 새 거래일의 개장 시세 배열
            for (var index = 0; index < open.Length; index++) // 종목별 전일 종가에서 다음 시가 계산
            {
                var close = Quotes[index]; // 첫 거래일 또는 그 이후의 마감 시세
                var gap = random.NextDouble() * 0.06d - 0.03d; // 전일 종가 기준 최대 3% 개장 갭
                var price = Math.Round(close.Price * (1d + gap), MidpointRounding.AwayFromZero); // 원 단위 개장 가격
                var lower = Math.Max(StockCatalog.All[index].PriceFloor, (close.Price * 97L + 99L) / 100L); // 종목 하한과 갭 하한 적용
                var upper = MaximumOpeningPrice(index); // 예약 준비금 계산과 같은 시가 상한
                openingPrices[index] = (int)Math.Max(lower, Math.Min(upper, price)); // 갭 범위 안의 당일 기준가 설정
                open[index] = new StockQuote(close.Ticker, close.Name, openingPrices[index]); // 종목을 유지한 새 시가 준비
                candleHistory[index].Clear(); // 당일 10분봉의 표시 이력 초기화
            }

            Quotes = Array.AsReadOnly(open); // 새로 계산한 전체 시가 공개
            TradingDay++; // 이번 개장과 같은 날짜로 체결 기록 갱신
            TickCount = 0; // 거래 시각을 09시 개장으로 이동
            remainingSeconds = 0d; // 이전 날의 미처리 프레임 시간 제거
            newsSchedule = newsTimeline?.CreateSchedule(TradingDay).ToArray() ?? Array.Empty<MarketNews>(); // 새 거래일의 JSON 뉴스와 이벤트 일정 연결
            publishedNews.Clear(); // 뉴스 바의 당일 기사 초기화
            PublishNews(); // 새 개장 시각으로 지정된 기사 먼저 공개
            return true; // 새 거래일 개장 완료
        }

        public void Advance(double elapsedSeconds) => Advance(elapsedSeconds, MaxTicksPerFrame); // 실제 프레임에서 제한된 시장 틱 처리

        internal void EndCampaign() => campaignEnded = true; // 마지막 순자산과 시세를 확정한 뒤 시장 종료

        internal void AdvanceGameMinutes(int minutes) => Advance(minutes * SecondsPerTick / MinutesPerTick, TicksPerSession); // 행동 경과를 시장 마감까지 한꺼번에 처리

        private void Advance(double elapsedSeconds, int tickLimit) // 시간과 진행 경로에 따른 고정 틱 처리
        {
            if (elapsedSeconds < 0d || double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds)) // 경과 시간 유효성 검사
            {
                throw new ArgumentOutOfRangeException(nameof(elapsedSeconds)); // 잘못된 경과 시간 거부
            }

            if (advancing) // 갱신 알림 도중 시간 재전달 확인
            {
                throw new InvalidOperationException("가격 갱신 알림 중에는 틱을 진행할 수 없습니다."); // 틱 중복 처리 방지
            }

            if (!IsOpen) // 마감 이후 시장 확인
            {
                return; // 종가 유지
            }

            var elapsed = remainingSeconds + elapsedSeconds; // 이전 잔여 시간과 현재 시간 합산
            var correctedElapsed = elapsed + TickBoundaryTolerance; // 틱 경계의 작은 계산 오차 보정
            var dueTicks = (int)Math.Min(correctedElapsed / SecondsPerTick, tickLimit); // 실시간 프레임이나 행동에 맞는 틱 제한
            var ticksToProcess = Math.Min(dueTicks, TicksPerSession - TickCount); // 장 마감까지 가능한 틱 계산
            remainingSeconds = Math.Max(0d, correctedElapsed % SecondsPerTick - TickBoundaryTolerance); // 보정량을 제외한 잔여 시간 보관

            advancing = true; // 갱신 중 재진입 차단
            try // 갱신 상태의 정상 복구 보장
            {
                for (var tick = 0; tick < ticksToProcess; tick++) // 처리 가능한 틱 순회
                {
                    var openTime = MarketTime; // 틱 이전 구간 시작 시각
                    var openingQuotes = Quotes; // 갱신 이전 구간 시작 가격
                    var nextTick = TickCount + 1; // 이번 틱의 종가와 뉴스 처리 시점
                    UpdatePrices(nextTick); // 이전에 공개된 뉴스와 함께 여섯 종목 가격 계산
                    for (var index = 0; index < candleHistory.Length; index++) // 모든 종목의 봉 기록
                    {
                        candleHistory[index].Add(new MarketCandle(openTime, openingQuotes[index].Price, Quotes[index].Price)); // 한 구간의 관측 가격 저장
                    }
                    TickCount = nextTick; // 시장 틱 번호 이동
                    PublishNews(); // 가격 갱신 이후 이번 틱의 뉴스 공개
                    Ticked?.Invoke(); // 새 시각·시세·뉴스 알림
                }
            }
            finally // 구독자 오류와 관계없는 처리 상태 복구
            {
                advancing = false; // 다음 프레임의 진행 허용
            }
        }

        internal IReadOnlyList<MarketNews> PeekNewsSchedule(int day) => day == TradingDay ? newsSchedule : newsTimeline?.CreateSchedule(day) ?? Array.Empty<MarketNews>(); // 같은 시드의 공개 일정 조회로 발행 시각과 시장 유지

        internal MarketNews? GetNextUnpublishedNews(int ticksAhead = int.MaxValue) // 신문과 선행 알림의 미발행 기사 조회 공유
        {
            foreach (var item in newsSchedule) // 오늘의 정해진 공개 일정 순회
            {
                if (item.PublishedTick > TickCount && item.PublishedTick - TickCount <= ticksAhead && !item.IsCorrection && item.Predecessor.Id == null) // 허용한 틱 범위의 미발행 일반 기사 확인
                {
                    return item; // 신문용 열람만 제공하고 가격과 발행 상태 유지
                }
            }
            return null; // 더 이상 발행될 기사가 없는 상태
        }

        private void PublishNews() // 현재 틱까지 발행 예정인 뉴스 공개
        {
            while (publishedNews.Count < newsSchedule.Length && newsSchedule[publishedNews.Count].PublishedTick <= TickCount) // 시간순 일정에서 이번 공개 대상 확인
            {
                var item = newsSchedule[publishedNews.Count]; // 공개 시점에 도달한 기사
                publishedNews.Add(item); // 이날 시세에 반영할 뉴스 목록에 추가
                newsHistory.Add(item); // 여러 날짜에서 연결할 뉴스 기록에 추가
            }
        }

        private void UpdatePrices(int tick) // 한 틱의 전체 가격 계산
        {
            var nextQuotes = new StockQuote[Quotes.Count]; // 새 틱의 전체 시세 배열
            for (var index = 0; index < nextQuotes.Length; index++) // 종목별 가격 계산
            {
                var previous = Quotes[index]; // 직전 틱의 시세
                var definition = StockCatalog.All[index]; // 종목의 변동성과 하한 설정
                var baseReturn = NextNormal() * definition.DailyVolatility * VolatilityScale * DifficultySettings.VolatilityMultiplier; // 제한가 여부와 무관한 종목별 기본 난수 배정
                var sessionLower = (openingPrices[index] * 7L + 9L) / 10L; // 당일 시가 기준 30% 하한
                var upper = Math.Min(int.MaxValue, openingPrices[index] * 13L / 10L); // 당일 시가 기준 상승 제한가
                if (previous.Price == sessionLower || previous.Price == upper) // 일간 제한가 도달 확인
                {
                    nextQuotes[index] = previous; // 남은 거래일 동안 제한가 유지
                    continue; // 다음 종목 처리
                }

                var lower = Math.Max(sessionLower, definition.PriceFloor); // 종목 기준가의 최저가 추가 적용
                var eventReturn = GetNewsReturn(definition, tick); // 해당 종목의 공개 뉴스 분할 충격
                var rounded = Math.Round(previous.Price * (1d + baseReturn + eventReturn), MidpointRounding.AwayFromZero); // 기본 변동과 뉴스 충격의 원 단위 반올림
                var price = (int)Math.Max(lower, Math.Min(upper, rounded)); // 일간 가격 범위 안의 정수 시세
                nextQuotes[index] = new StockQuote(previous.Ticker, previous.Name, price); // 새 종목 시세 준비
            }
            Quotes = Array.AsReadOnly(nextQuotes); // 모든 종목 시세를 한 번에 공개
        }

        private double GetNewsReturn(StockDefinition definition, int tick) // 종목 민감도에 따른 뉴스 충격 합계
        {
            var total = 0d; // 이번 틱의 뉴스 수익률 시작값
            foreach (var item in publishedNews) // 이미 발행한 모든 뉴스 확인
            {
                if (item.Affects(definition.OpeningQuote.Ticker)) // 현재 종목이 뉴스·이벤트의 실제 대상에 포함되는지 확인
                {
                    var isRumor = item.ImpactSource == MarketNewsSource.Community || item.ImpactSource == MarketNewsSource.Unknown; // 확인 뉴스도 원본의 가격 민감도로 계산
                    var sensitivity = isRumor ? definition.RumorSensitivity : definition.EventSensitivity; // 출처에 맞는 종목별 민감도
                    total += item.GetReturnAt(tick) * sensitivity; // 기간과 민감도에 따른 개별 충격 합산
                }
            }
            return total; // 기본 시세 변동에 더할 뉴스 수익률
        }

        private double NextNormal() // 평균 0과 분산 1의 정규 난수 생성
        {
            var radius = Math.Sqrt(-2d * Math.Log(1d - random.NextDouble())); // 로그 특이점을 피한 반지름
            var angle = 2d * Math.PI * random.NextDouble(); // 변환에 사용하는 각도
            return radius * Math.Cos(angle); // 박스·뮬러 정규 난수 반환
        }
    }
}
