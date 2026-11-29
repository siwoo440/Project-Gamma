using System; // 시각과 검증 예외
using System.Linq; // 종목과 가격 비교
using ProjectGamma.Market; // 가격 엔진 사용

internal static class Program // 검증 실행 진입점
{ // 검증 클래스 시작
    private static void Main() // 가격 엔진 검증 실행
    { // 검증 순서 시작
        CheckInitialQuotesAndTick(); // 초기 종목과 첫 틱 확인
        CheckSeedAndFrameIndependence(); // 시드와 프레임 분할 확인
        CheckCatchUpLimit(); // 지연 프레임 상한 확인
        CheckSessionClose(); // 장 마감 경계 확인
        CheckDailyPriceLimits(); // 가격 제한과 변동 정지 확인
        CheckInvalidElapsedTime(); // 잘못된 시간 입력 확인
        CheckCallbackReentry(); // 가격 알림 중 재진입 확인
        Console.WriteLine("가격 엔진 검증 7개 통과"); // 검증 결과 표시
    } // 검증 순서 끝

    private static void CheckInitialQuotesAndTick() // 개장 상태와 첫 갱신 검증
    { // 초기 상태 검증 시작
        var market = new MarketEngine(42); // 고정 시드로 개장
        var openingQuotes = market.Quotes; // 최초 시세 보관
        var signals = 0; // 가격 갱신 알림 횟수
        market.Ticked += () => // 갱신 직후 상태 확인
        { // 알림 처리 시작
            signals++; // 갱신 횟수 증가
            Require(market.TickCount == signals, "틱 번호와 알림 횟수 불일치"); // 틱 처리 순서 확인
            Require(market.Quotes.Zip(openingQuotes, (quote, opening) => quote.Price != opening.Price).All(changed => changed), "세 종목 동시 갱신 실패"); // 세 종목 시세 일괄 반영 확인
        }; // 알림 등록 끝
        Require(market.MarketTime == TimeSpan.FromHours(9), "개장 시각 불일치"); // 오전 9시 확인
        Require(openingQuotes.Select(quote => quote.Ticker).SequenceEqual(new[] { "DBEN", "GAON", "NXGM" }), "초기 종목 불일치"); // 초기 티커 확인
        Require(openingQuotes.Select(quote => quote.Price).SequenceEqual(new[] { 35000, 25000, 45000 }), "초기 기준가 불일치"); // 기준가 확인
        market.Advance(1.75d); // 틱 간격 미만 경과
        Require(signals == 0 && market.TickCount == 0, "2초 전에 가격 갱신 발생"); // 조기 틱 미발생 확인
        market.Advance(0.25d); // 첫 틱 시각 도달
        Require(signals == 1 && market.MarketTime == TimeSpan.FromMinutes(550), "첫 틱 시각 불일치"); // 오전 9시 10분 확인
        Require(openingQuotes[0].Price == 35000, "이전 시세 스냅숏 변경"); // 이전 시세 보존 확인
    } // 초기 상태 검증 끝

    private static void CheckSeedAndFrameIndependence() // 재현성과 고정 틱 검증
    { // 재현성 검증 시작
        var longFrames = new MarketEngine(42); // 긴 프레임 비교 시장
        var differentSeed = new MarketEngine(17); // 다른 시드 비교 시장
        var sixtyHertz = new MarketEngine(42); // 초당 60프레임 비교 시장
        var oneTwentyHertz = new MarketEngine(42); // 초당 120프레임 비교 시장
        for (var tick = 0; tick < MarketEngine.TicksPerSession; tick++) // 하루 시세 비교 반복
        { // 틱별 비교 시작
            longFrames.Advance(2d); // 동일 경과 시간 일괄 반영
            for (var frame = 0; frame < 120; frame++) // 60프레임 기준으로 2초 분할
            { // 프레임별 시뮬레이션 시작
                sixtyHertz.Advance(1d / 60d); // 초당 60프레임의 경과 시간 반영
                oneTwentyHertz.Advance(1d / 120d); // 초당 120프레임의 첫 경과 시간 반영
                oneTwentyHertz.Advance(1d / 120d); // 초당 120프레임의 두 번째 경과 시간 반영
            } // 프레임별 시뮬레이션 끝
            Require(sixtyHertz.TickCount == longFrames.TickCount && oneTwentyHertz.TickCount == longFrames.TickCount, "프레임 간격에 따른 틱 지연"); // 같은 시간의 틱 번호 비교
            var expectedPrices = longFrames.Quotes.Select(quote => quote.Price); // 일괄 처리한 기준 시세
            Require(sixtyHertz.Quotes.Select(quote => quote.Price).SequenceEqual(expectedPrices), "60Hz 분할에 따른 시세 차이"); // 초당 60프레임 시세 확인
            Require(oneTwentyHertz.Quotes.Select(quote => quote.Price).SequenceEqual(expectedPrices), "120Hz 분할에 따른 시세 차이"); // 초당 120프레임 시세 확인
        } // 틱별 비교 끝
        differentSeed.Advance(2d); // 다른 시드 첫 틱 반영
        var reference = new MarketEngine(42); // 동일 개장 기준 시장
        reference.Advance(2d); // 기준 시장 첫 틱 반영
        Require(!reference.Quotes.Select(quote => quote.Price).SequenceEqual(differentSeed.Quotes.Select(quote => quote.Price)), "시드 변경 효과 없음"); // 시드별 변동 차이 확인
    } // 재현성 검증 끝

    private static void CheckCatchUpLimit() // 지연 프레임 상한 검증
    { // 틱 보정 검증 시작
        var market = new MarketEngine(42); // 테스트용 시장 생성
        market.Advance(21.5d); // 다섯 틱을 초과한 프레임
        Require(market.TickCount == 5, "프레임당 5틱 처리 제한 불일치"); // 초과 틱 폐기 확인
        market.Advance(0.25d); // 잔여 시간 일부 충족
        Require(market.TickCount == 5, "초과 틱이 다음 프레임으로 이월"); // 밀린 틱 미이월 확인
        market.Advance(0.25d); // 잔여 시간으로 다음 틱 도달
        Require(market.TickCount == 6, "잔여 시간으로 다음 틱 도달 실패"); // 틱 미만 시간 보존 확인
    } // 틱 보정 검증 끝

    private static void CheckSessionClose() // 하루 거래 시간 검증
    { // 마감 검증 시작
        var market = new MarketEngine(42); // 테스트용 시장 생성
        var signals = 0; // 마감 이후 갱신 감시
        market.Ticked += () => signals++; // 틱 알림 횟수 기록
        for (var tick = 0; tick < 39; tick++) // 하루 전체 틱 진행
        { // 거래일 반복 시작
            market.Advance(2d); // 한 틱 경과
        } // 거래일 반복 끝
        var closingQuotes = market.Quotes; // 종가 스냅숏 보관
        market.Advance(30d); // 마감 이후 시간 경과
        Require(!market.IsOpen && market.MarketTime == TimeSpan.FromMinutes(930), "15시 30분 폐장 실패"); // 폐장 시각 확인
        Require(signals == 39 && ReferenceEquals(closingQuotes, market.Quotes), "폐장 후 추가 시세 갱신"); // 폐장 후 종가 고정 확인
    } // 마감 검증 끝

    private static void CheckDailyPriceLimits() // 일간 가격 제한 검증
    { // 상한과 하한 검증 시작
        foreach (var falling in new[] { false, true }) // 상승과 하락 극단 변동 검증
        { // 방향 검증 시작
            var random = new LargeMoveRandom(); // 제한가에 도달할 큰 난수
            random.Falling = falling; // 검증할 변동 방향 설정
            var market = new MarketEngine(random); // 고정 난수 시장 생성
            var expectedLimit = falling ? 24500 : 45500; // 동보에너지 하한과 상한
            while (market.Quotes[0].Price != expectedLimit && market.TickCount < 20) // 제한가 도달까지 진행
            { // 제한가 접근 시작
                market.Advance(2d); // 큰 가격 변동 한 틱 적용
                Require(market.Quotes[0].Price >= 24500 && market.Quotes[0].Price <= 45500, "일간 가격 제한 초과"); // 양쪽 가격 제한 확인
            } // 제한가 접근 끝
            Require(market.Quotes[0].Price == expectedLimit, "일간 제한가 도달 실패"); // 제한가 정확성 확인
            random.Falling = !falling; // 제한가 반대 방향으로 난수 변경
            market.Advance(2d); // 제한가 도달 이후 한 틱 진행
            Require(market.Quotes[0].Price == expectedLimit, "제한가 도달 후 당일 가격 변경"); // 당일 추가 변동 정지 확인
        } // 방향 검증 끝
    } // 상한과 하한 검증 끝

    private static void CheckInvalidElapsedTime() // 잘못된 시간 입력 검증
    { // 시간 유효성 검증 시작
        var market = new MarketEngine(42); // 테스트용 시장 생성
        foreach (var elapsed in new[] { -1d, double.NaN, double.PositiveInfinity }) // 허용되지 않는 시간 값 순회
        { // 입력별 확인 시작
            var rejected = false; // 입력 거부 상태 초기화
            try // 잘못된 입력 시도
            { // 입력 시도 시작
                market.Advance(elapsed); // 잘못된 시간 전달
            } // 입력 시도 끝
            catch (ArgumentOutOfRangeException) // 입력 범위 예외 처리
            { // 거부 처리 시작
                rejected = true; // 정상 거부 표시
            } // 거부 처리 끝
            Require(rejected && market.TickCount == 0, "잘못된 시간 입력으로 시장 상태 변경"); // 입력 오류 시 상태 보존 확인
        } // 입력별 확인 끝
    } // 시간 유효성 검증 끝

    private static void CheckCallbackReentry() // 가격 알림 도중 틱 재진입 검증
    { // 재진입 확인 시작
        var market = new MarketEngine(42); // 테스트용 시장 생성
        var rejected = false; // 재진입 거부 상태
        Action listener = null; // 한 번만 실행되는 구독자 변수
        listener = () => // 최초 갱신 알림 처리
        { // 알림 처리 시작
            market.Ticked -= listener; // 추가 알림 전에 이 구독자 제거
            try // 알림에서 틱 진행 시도
            { // 재진입 시도 시작
                market.Advance(10d); // 갱신 도중 다시 시간 전달
            } // 재진입 시도 끝
            catch (InvalidOperationException) // 틱 중복 처리 방지
            { // 거부 처리 시작
                rejected = true; // 정상 거부 기록
            } // 거부 처리 끝
        }; // 알림 처리 등록 끝
        market.Ticked += listener; // 재진입을 시도할 구독자 등록
        market.Advance(2d); // 최초 틱과 알림 전달
        Require(rejected && market.TickCount == 1, "갱신 알림에서 중복 틱 발생"); // 재진입 거부와 틱 일관성 확인
        market.Advance(2d); // 다음 프레임 시간 전달
        Require(market.TickCount == 2, "갱신 종료 후 다음 틱 처리 실패"); // 정상 예약 처리 복구 확인
    } // 재진입 확인 끝

    private static void Require(bool condition, string message) // 검증 조건 검사
    { // 검증 조건 처리 시작
        if (!condition) // 검증 미충족 확인
        { // 실패 처리 시작
            throw new InvalidOperationException(message); // 실패 원인 보고
        } // 실패 처리 끝
    } // 검증 조건 처리 끝

    private sealed class LargeMoveRandom : Random // 제한가 검증용 난수
    { // 고정 난수 클래스 시작
        private bool nextIsAngle; // 정규분포 각도 입력 순서
        public bool Falling { get; set; } // 하락 방향 설정

        public override double NextDouble() // 순서에 따른 고정 난수 반환
        { // 고정 난수 반환 시작
            var value = nextIsAngle ? (Falling ? 0.5d : 0d) : 0.999999999999d; // 방향과 큰 변화량 선택
            nextIsAngle = !nextIsAngle; // 다음 입력 순서 전환
            return value; // 고정 난수 전달
        } // 고정 난수 반환 끝
    } // 고정 난수 클래스 끝
} // 검증 클래스 끝
