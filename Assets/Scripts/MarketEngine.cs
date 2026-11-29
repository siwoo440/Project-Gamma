using System; // 시간 처리와 정규분포 계산
using System.Collections.Generic; // 읽기 전용 시세 목록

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
        private const int OpeningMinute = 9 * 60; // 오전 9시 개장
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
        private double remainingSeconds; // 한 틱에 못 미친 누적 시간
        private bool advancing; // 틱 처리 중 재진입 감시

        public IReadOnlyList<StockQuote> Quotes { get; private set; } // 현재 틱의 전체 종목 시세
        public int TickCount { get; private set; } // 처리한 거래 틱 수
        internal static TimeSpan SessionOpeningTime => TimeSpan.FromMinutes(OpeningMinute); // 거래일의 개장 시각
        public TimeSpan MarketTime => SessionOpeningTime.Add(TimeSpan.FromMinutes(TickCount * MinutesPerTick)); // 현재 장중 시각
        public bool IsOpen => TickCount < TicksPerSession; // 장 운영 상태
        public event Action Ticked; // 전체 시세 갱신 완료 알림
        public IReadOnlyList<MarketCandle> GetCandles(int stockIndex) => candleViews[stockIndex]; // 시세 목록 순서에 따른 종목의 캔들 조회

        public MarketEngine(int seed) : this(new Random(seed)) // 시드가 지정된 시장 세션 생성
        {
        }

        internal MarketEngine(Random random) // 시장 난수와 최초 시세 초기화
        {
            this.random = random ?? throw new ArgumentNullException(nameof(random)); // 난수 공급원 저장
            var opening = new StockQuote[InitialStocks.Length]; // 최초 시세 배열 할당
            candleHistory = new List<MarketCandle>[opening.Length]; // 최초 종목 수만큼 이력 영역 할당
            candleViews = new IReadOnlyList<MarketCandle>[opening.Length]; // 종목별 조회 영역 할당
            for (var index = 0; index < opening.Length; index++) // 초기 종목 순회
            {
                opening[index] = InitialStocks[index].Opening; // 기준가로 최초 시세 배치
                candleHistory[index] = new List<MarketCandle>(TicksPerSession); // 최대 한 거래일분의 이력 생성
                candleViews[index] = candleHistory[index].AsReadOnly(); // 갱신을 반영하는 읽기 전용 이력 공개
            }
            Quotes = Array.AsReadOnly(opening); // 읽기 전용 개장 시세 공개
        }

        public void Advance(double elapsedSeconds) // 경과 시간에 해당하는 고정 틱 진행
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
            var dueTicks = (int)Math.Min(correctedElapsed / SecondsPerTick, MaxTicksPerFrame); // 한 프레임에 처리할 틱 제한
            var ticksToProcess = Math.Min(dueTicks, TicksPerSession - TickCount); // 장 마감까지 가능한 틱 계산
            remainingSeconds = Math.Max(0d, correctedElapsed % SecondsPerTick - TickBoundaryTolerance); // 보정량을 제외한 잔여 시간 보관

            advancing = true; // 갱신 중 재진입 차단
            try // 갱신 상태의 정상 복구 보장
            {
                for (var tick = 0; tick < ticksToProcess; tick++) // 처리 가능한 틱 순회
                {
                    var openTime = MarketTime; // 틱 이전 구간 시작 시각
                    var openingQuotes = Quotes; // 갱신 이전 구간 시작 가격
                    UpdatePrices(); // 세 종목 가격 일괄 계산
                    for (var index = 0; index < candleHistory.Length; index++) // 모든 종목의 봉 기록
                    {
                        candleHistory[index].Add(new MarketCandle(openTime, openingQuotes[index].Price, Quotes[index].Price)); // 한 구간의 관측 가격 저장
                    }
                    TickCount++; // 시장 틱 번호 이동
                    Ticked?.Invoke(); // 새 시각과 시세 알림
                }
            }
            finally // 구독자 오류와 관계없는 처리 상태 복구
            {
                advancing = false; // 다음 프레임의 진행 허용
            }
        }

        private void UpdatePrices() // 한 틱의 전체 가격 계산
        {
            var nextQuotes = new StockQuote[InitialStocks.Length]; // 새 틱의 시세 배열
            for (var index = 0; index < nextQuotes.Length; index++) // 종목별 가격 계산
            {
                var previous = Quotes[index]; // 직전 틱의 시세
                var definition = InitialStocks[index]; // 개장가와 변동성 기준
                var lower = definition.Opening.Price * 7 / 10; // 일간 하락 제한가
                var upper = definition.Opening.Price * 13 / 10; // 일간 상승 제한가
                if (previous.Price == lower || previous.Price == upper) // 일간 제한가 도달 확인
                {
                    nextQuotes[index] = previous; // 남은 거래일 동안 제한가 유지
                    continue; // 다음 종목 처리
                }

                var baseReturn = NextNormal() * definition.DailyVolatility * VolatilityScale; // 해당 종목의 기본 틱 수익률
                var rounded = (int)Math.Round(previous.Price * (1d + baseReturn), MidpointRounding.AwayFromZero); // 원 단위 반올림
                var price = Math.Max(lower, Math.Min(upper, rounded)); // 일간 가격 범위 적용
                nextQuotes[index] = new StockQuote(previous.Ticker, previous.Name, price); // 새 종목 시세 준비
            }
            Quotes = Array.AsReadOnly(nextQuotes); // 모든 종목 시세를 한 번에 공개
        }

        private double NextNormal() // 평균 0과 분산 1의 정규 난수 생성
        {
            var radius = Math.Sqrt(-2d * Math.Log(1d - random.NextDouble())); // 로그 특이점을 피한 반지름
            var angle = 2d * Math.PI * random.NextDouble(); // 변환에 사용하는 각도
            return radius * Math.Cos(angle); // 박스·뮬러 정규 난수 반환
        }
    }
}
