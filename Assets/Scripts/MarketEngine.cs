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

    public sealed class MarketEngine // 한 거래일의 가격과 틱 처리
    {
        public const int TicksPerSession = 39; // 한 거래일의 전체 틱 수
        internal const int MinutesPerTick = 10; // 한 틱의 게임 시간
        internal const int OpeningMinute = 9 * 60; // 오전 9시 개장
        internal const int ClosingMinute = OpeningMinute + TicksPerSession * MinutesPerTick; // 마지막 틱의 15시 30분 폐장
        private const double SecondsPerTick = 2d; // 기본 속도의 틱 간격
        private const double TickBoundaryTolerance = 1e-9d; // 누적 시간의 계산 오차 허용폭
        private const int MaxTicksPerFrame = 5; // 지연 프레임의 최대 처리 틱

        private static readonly double VolatilityScale = 1d / Math.Sqrt(TicksPerSession); // 일간 변동성의 틱 분산 비율
        private static readonly (StockQuote Opening, double DailyVolatility)[] InitialStocks = // 초기 해금 종목과 일간 변동성
        {
            (new StockQuote("DBEN", "동보에너지", 35000), 0.03d), // 정유·에너지 초기 시세
            (new StockQuote("GAON", "가온리츠", 25000), 0.015d), // 부동산 초기 시세
            (new StockQuote("NXGM", "넥시스게임즈", 45000), 0.03d) // 게임 산업 초기 시세
        };

        private readonly Random random; // 시장 세션의 시드 난수
        private readonly List<MarketCandle>[] candleHistory; // 종목별 거래일 캔들 이력
        private readonly IReadOnlyList<MarketCandle>[] candleViews; // 종목별 공개 읽기 전용 이력
        private MarketNews[] newsSchedule; // 해당 거래일의 시장 틱 단위 뉴스 일정
        private readonly List<MarketNews> publishedNews = new List<MarketNews>(); // 실제 공개된 뉴스 이력
        private readonly int[] openingPrices; // 당일 가격 제한의 기준 시가
        private double remainingSeconds; // 한 틱에 못 미친 누적 시간
        private bool advancing; // 틱 처리 중 재진입 감시
        private bool sessionStarted; // 첫 거래일의 개장 여부

        public IReadOnlyList<StockQuote> Quotes { get; private set; } // 현재 틱의 전체 종목 시세
        public IReadOnlyList<MarketNews> PublishedNews { get; } // 공개 이후에만 조회하는 시간순 뉴스 목록
        public int TickCount { get; private set; } // 처리한 거래 틱 수
        internal static TimeSpan SessionOpeningTime => TimeSpan.FromMinutes(OpeningMinute); // 거래일의 개장 시각
        public TimeSpan MarketTime => SessionOpeningTime.Add(TimeSpan.FromMinutes(TickCount * MinutesPerTick)); // 현재 장중 시각
        internal int TradingMinute => OpeningMinute + TickCount * MinutesPerTick + (IsOpen ? (int)Math.Floor((remainingSeconds + TickBoundaryTolerance) * MinutesPerTick / SecondsPerTick) : 0); // 마지막 틱 이후의 분까지 포함한 시각
        public bool IsOpen => sessionStarted && TickCount < TicksPerSession; // 장 운영 상태
        internal bool IsUpdating => advancing; // 시세 알림 중 날짜와 시계 변경 차단
        public event Action Ticked; // 전체 시세 갱신 완료 알림
        public IReadOnlyList<MarketCandle> GetCandles(int stockIndex) => candleViews[stockIndex]; // 시세 목록 순서에 따른 종목의 캔들 조회

        public MarketEngine(int seed) : this(seed, true) // 독립 가격 엔진의 기존 개장 상태
        {
        }

        internal MarketEngine(int seed, bool startOpen) : this(new Random(seed), MarketNews.PrototypeSchedule, startOpen) // 아침부터 시작하는 캠페인의 시장 생성
        {
        }

        internal MarketEngine(Random random, IEnumerable<MarketNews> news = null, bool startOpen = true) // 시장 난수와 최초 시세 및 뉴스 일정 초기화
        {
            this.random = random ?? throw new ArgumentNullException(nameof(random)); // 난수 공급원 저장
            newsSchedule = news?.OrderBy(item => item.PublishedTick).ToArray() ?? Array.Empty<MarketNews>(); // 시간순 발행 일정 사본 보관
            PublishedNews = publishedNews.AsReadOnly(); // 발행한 뉴스만 읽기 전용으로 공개
            var opening = new StockQuote[InitialStocks.Length]; // 최초 시세 배열 할당
            openingPrices = new int[opening.Length]; // 거래일의 기준가 배열 할당
            candleHistory = new List<MarketCandle>[opening.Length]; // 최초 종목 수만큼 이력 영역 할당
            candleViews = new IReadOnlyList<MarketCandle>[opening.Length]; // 종목별 조회 영역 할당
            for (var index = 0; index < opening.Length; index++) // 초기 종목 순회
            {
                opening[index] = InitialStocks[index].Opening; // 기준가로 최초 시세 배치
                openingPrices[index] = opening[index].Price; // 첫날 가격 제한의 시가 저장
                candleHistory[index] = new List<MarketCandle>(TicksPerSession); // 최대 한 거래일분의 이력 생성
                candleViews[index] = candleHistory[index].AsReadOnly(); // 갱신을 반영하는 읽기 전용 이력 공개
            }
            Quotes = Array.AsReadOnly(opening); // 읽기 전용 초기 시세 공개
            if (startOpen) // 독립 시장의 즉시 개장 요청 확인
            {
                TryOpenTradingDay(); // 첫날 시가와 뉴스 공개
            }
        }

        internal bool TryOpenTradingDay() // 첫 시가 또는 전일 종가에서 개장
        {
            if (IsOpen || advancing) // 장중 또는 마감 알림 처리 중의 개장 요청 차단
            {
                return false; // 현재 시장 상태 유지
            }
            if (!sessionStarted) // 전일 종가가 없는 첫 개장 확인
            {
                sessionStarted = true; // 첫날 기준가로 시장 활성화
                PublishNews(); // 개장 시점에 발행 예정인 뉴스 공개
                return true; // 무작위 시가 갭 없이 개장 완료
            }

            var open = new StockQuote[Quotes.Count]; // 새 거래일의 개장 시세 배열
            for (var index = 0; index < open.Length; index++) // 종목별 전일 종가에서 다음 시가 계산
            {
                var close = Quotes[index]; // 첫 거래일 또는 그 이후의 마감 시세
                var gap = random.NextDouble() * 0.06d - 0.03d; // 전일 종가 기준 최대 3% 개장 갭
                var price = Math.Round(close.Price * (1d + gap), MidpointRounding.AwayFromZero); // 원 단위 개장 가격
                var lower = (close.Price * 97L + 99L) / 100L; // 3% 하한을 지키도록 올림한 가격
                var upper = Math.Min(int.MaxValue, close.Price * 103L / 100L); // 3% 상한을 지키도록 내림한 가격
                openingPrices[index] = (int)Math.Max(lower, Math.Min(upper, price)); // 갭 범위 안의 당일 기준가 설정
                open[index] = new StockQuote(close.Ticker, close.Name, openingPrices[index]); // 종목을 유지한 새 시가 준비
                candleHistory[index].Clear(); // 당일 10분봉의 표시 이력 초기화
            }

            Quotes = Array.AsReadOnly(open); // 새로 계산한 전체 시가 공개
            TickCount = 0; // 거래 시각을 09시 개장으로 이동
            remainingSeconds = 0d; // 이전 날의 미처리 프레임 시간 제거
            newsSchedule = Array.Empty<MarketNews>(); // 첫날에 공개하는 뉴스 예시의 재발행 방지
            publishedNews.Clear(); // 뉴스 바의 당일 기사 초기화
            return true; // 새 거래일 개장 완료
        }

        public void Advance(double elapsedSeconds) => Advance(elapsedSeconds, MaxTicksPerFrame); // 실제 프레임에서 제한된 시장 틱 처리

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
                    UpdatePrices(nextTick); // 이전에 공개된 뉴스와 함께 세 종목 가격 계산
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

        private void PublishNews() // 현재 틱까지 발행 예정인 뉴스 공개
        {
            while (publishedNews.Count < newsSchedule.Length && newsSchedule[publishedNews.Count].PublishedTick <= TickCount) // 시간순 일정에서 이번 공개 대상 확인
            {
                publishedNews.Add(newsSchedule[publishedNews.Count]); // 발행한 순서대로 뉴스 이력에 추가
            }
        }

        private void UpdatePrices(int tick) // 한 틱의 전체 가격 계산
        {
            var nextQuotes = new StockQuote[InitialStocks.Length]; // 새 틱의 시세 배열
            for (var index = 0; index < nextQuotes.Length; index++) // 종목별 가격 계산
            {
                var previous = Quotes[index]; // 직전 틱의 시세
                var definition = InitialStocks[index]; // 개장가와 변동성 기준
                var baseReturn = NextNormal() * definition.DailyVolatility * VolatilityScale; // 제한가 여부와 무관한 종목별 기본 난수 배정
                var lower = (openingPrices[index] * 7L + 9L) / 10L; // 당일 시가 기준 30% 하한을 지키도록 올림한 가격
                var upper = Math.Min(int.MaxValue, openingPrices[index] * 13L / 10L); // 당일 시가 기준 상승 제한가
                if (previous.Price == lower || previous.Price == upper) // 일간 제한가 도달 확인
                {
                    nextQuotes[index] = previous; // 남은 거래일 동안 제한가 유지
                    continue; // 다음 종목 처리
                }

                var eventReturn = GetNewsReturn(previous.Ticker, tick); // 해당 종목의 공개 뉴스 분할 충격
                var rounded = Math.Round(previous.Price * (1d + baseReturn + eventReturn), MidpointRounding.AwayFromZero); // 기본 변동과 뉴스 충격의 원 단위 반올림
                var price = (int)Math.Max(lower, Math.Min(upper, rounded)); // 일간 가격 범위 안의 정수 시세
                nextQuotes[index] = new StockQuote(previous.Ticker, previous.Name, price); // 새 종목 시세 준비
            }
            Quotes = Array.AsReadOnly(nextQuotes); // 모든 종목 시세를 한 번에 공개
        }

        private double GetNewsReturn(string ticker, int tick) // 해당 종목에 적용할 뉴스 충격 합계
        {
            var total = 0d; // 이번 틱의 뉴스 수익률 시작값
            foreach (var item in publishedNews) // 이미 발행한 모든 뉴스 확인
            {
                if (item.Ticker == ticker) // 현재 종목을 대상으로 한 뉴스 확인
                {
                    total += item.GetReturnAt(tick); // 기간에 따른 개별 충격 합산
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
