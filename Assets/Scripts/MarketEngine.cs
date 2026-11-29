using System; // 시간 처리와 정규분포 계산
using System.Collections.Generic; // 읽기 전용 시세 목록

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{ // 시장 영역 시작
    public readonly struct StockQuote // 변경할 수 없는 종목 시세
    { // 시세 구조 시작
        public string Ticker { get; } // 종목 식별 코드
        public string Name { get; } // 종목 표시 이름
        public int Price { get; } // 원 단위 현재가

        public StockQuote(string ticker, string name, int price) // 종목 시세 생성
        { // 시세 초기화 시작
            Ticker = ticker; // 종목 코드 저장
            Name = name; // 표시 이름 저장
            Price = price; // 현재가 저장
        } // 시세 초기화 끝
    } // 시세 구조 끝

    public sealed class MarketEngine // 한 거래일의 가격과 틱 처리
    { // 시장 엔진 시작
        public const int TicksPerSession = 39; // 한 거래일의 전체 틱 수
        private const int MinutesPerTick = 10; // 한 틱의 게임 시간
        private const int OpeningMinute = 9 * 60; // 오전 9시 개장
        private const double SecondsPerTick = 2d; // 기본 속도의 틱 간격
        private const double TickBoundaryTolerance = 1e-9d; // 누적 시간의 계산 오차 허용폭
        private const int MaxTicksPerFrame = 5; // 지연 프레임의 최대 처리 틱

        private static readonly double VolatilityScale = 1d / Math.Sqrt(TicksPerSession); // 일간 변동성의 틱 분산 비율
        private static readonly (StockQuote Opening, double DailyVolatility)[] InitialStocks = // 초기 해금 종목과 일간 변동성
        { // 초기 종목 목록 시작
            (new StockQuote("DBEN", "동보에너지", 35000), 0.03d), // 정유·에너지 초기 시세
            (new StockQuote("GAON", "가온리츠", 25000), 0.015d), // 부동산 초기 시세
            (new StockQuote("NXGM", "넥시스게임즈", 45000), 0.03d) // 게임 산업 초기 시세
        }; // 초기 종목 목록 끝

        private readonly Random random; // 시장 세션의 시드 난수
        private double remainingSeconds; // 한 틱에 못 미친 누적 시간
        private bool advancing; // 틱 처리 중 재진입 감시

        public IReadOnlyList<StockQuote> Quotes { get; private set; } // 현재 틱의 전체 종목 시세
        public int TickCount { get; private set; } // 처리한 거래 틱 수
        public TimeSpan MarketTime => TimeSpan.FromMinutes(OpeningMinute + TickCount * MinutesPerTick); // 현재 장중 시각
        public bool IsOpen => TickCount < TicksPerSession; // 장 운영 상태
        public event Action Ticked; // 전체 시세 갱신 완료 알림

        public MarketEngine(int seed) : this(new Random(seed)) // 시드가 지정된 시장 세션 생성
        { // 시드 생성자 시작
        } // 시드 생성자 끝

        internal MarketEngine(Random random) // 시장 난수와 최초 시세 초기화
        { // 시장 초기화 시작
            this.random = random ?? throw new ArgumentNullException(nameof(random)); // 난수 공급원 저장
            var opening = new StockQuote[InitialStocks.Length]; // 최초 시세 배열 할당
            for (var index = 0; index < opening.Length; index++) // 초기 종목 순회
            { // 초기 종목 처리 시작
                opening[index] = InitialStocks[index].Opening; // 기준가로 최초 시세 배치
            } // 초기 종목 처리 끝
            Quotes = Array.AsReadOnly(opening); // 읽기 전용 개장 시세 공개
        } // 시장 초기화 끝

        public void Advance(double elapsedSeconds) // 경과 시간에 해당하는 고정 틱 진행
        { // 시장 시간 처리 시작
            if (elapsedSeconds < 0d || double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds)) // 경과 시간 유효성 검사
            { // 잘못된 시간 처리 시작
                throw new ArgumentOutOfRangeException(nameof(elapsedSeconds)); // 잘못된 경과 시간 거부
            } // 잘못된 시간 처리 끝

            if (advancing) // 갱신 알림 도중 시간 재전달 확인
            { // 재진입 처리 시작
                throw new InvalidOperationException("가격 갱신 알림 중에는 틱을 진행할 수 없습니다."); // 틱 중복 처리 방지
            } // 재진입 처리 끝

            if (!IsOpen) // 마감 이후 시장 확인
            { // 마감 처리 시작
                return; // 종가 유지
            } // 마감 처리 끝

            var elapsed = remainingSeconds + elapsedSeconds; // 이전 잔여 시간과 현재 시간 합산
            var correctedElapsed = elapsed + TickBoundaryTolerance; // 틱 경계의 작은 계산 오차 보정
            var dueTicks = (int)Math.Min(correctedElapsed / SecondsPerTick, MaxTicksPerFrame); // 한 프레임에 처리할 틱 제한
            var ticksToProcess = Math.Min(dueTicks, TicksPerSession - TickCount); // 장 마감까지 가능한 틱 계산
            remainingSeconds = Math.Max(0d, correctedElapsed % SecondsPerTick - TickBoundaryTolerance); // 보정량을 제외한 잔여 시간 보관

            advancing = true; // 갱신 중 재진입 차단
            try // 갱신 상태의 정상 복구 보장
            { // 틱 묶음 실행 시작
                for (var tick = 0; tick < ticksToProcess; tick++) // 처리 가능한 틱 순회
                { // 고정 틱 실행 시작
                    UpdatePrices(); // 세 종목 가격 일괄 계산
                    TickCount++; // 시장 틱 번호 이동
                    Ticked?.Invoke(); // 새 시각과 시세 알림
                } // 고정 틱 실행 끝
            } // 틱 묶음 실행 끝
            finally // 구독자 오류와 관계없는 처리 상태 복구
            { // 갱신 상태 해제 시작
                advancing = false; // 다음 프레임의 진행 허용
            } // 갱신 상태 해제 끝
        } // 시장 시간 처리 끝

        private void UpdatePrices() // 한 틱의 전체 가격 계산
        { // 시세 계산 시작
            var nextQuotes = new StockQuote[InitialStocks.Length]; // 새 틱의 시세 배열
            for (var index = 0; index < nextQuotes.Length; index++) // 종목별 가격 계산
            { // 개별 종목 처리 시작
                var previous = Quotes[index]; // 직전 틱의 시세
                var definition = InitialStocks[index]; // 개장가와 변동성 기준
                var lower = definition.Opening.Price * 7 / 10; // 일간 하락 제한가
                var upper = definition.Opening.Price * 13 / 10; // 일간 상승 제한가
                if (previous.Price == lower || previous.Price == upper) // 일간 제한가 도달 확인
                { // 제한가 유지 시작
                    nextQuotes[index] = previous; // 남은 거래일 동안 제한가 유지
                    continue; // 다음 종목 처리
                } // 제한가 유지 끝

                var baseReturn = NextNormal() * definition.DailyVolatility * VolatilityScale; // 해당 종목의 기본 틱 수익률
                var rounded = (int)Math.Round(previous.Price * (1d + baseReturn), MidpointRounding.AwayFromZero); // 원 단위 반올림
                var price = Math.Max(lower, Math.Min(upper, rounded)); // 일간 가격 범위 적용
                nextQuotes[index] = new StockQuote(previous.Ticker, previous.Name, price); // 새 종목 시세 준비
            } // 개별 종목 처리 끝
            Quotes = Array.AsReadOnly(nextQuotes); // 모든 종목 시세를 한 번에 공개
        } // 시세 계산 끝

        private double NextNormal() // 평균 0과 분산 1의 정규 난수 생성
        { // 정규 난수 계산 시작
            var radius = Math.Sqrt(-2d * Math.Log(1d - random.NextDouble())); // 로그 특이점을 피한 반지름
            var angle = 2d * Math.PI * random.NextDouble(); // 변환에 사용하는 각도
            return radius * Math.Cos(angle); // 박스·뮬러 정규 난수 반환
        } // 정규 난수 계산 끝
    } // 시장 엔진 끝
} // 시장 영역 끝
