using System; // 시각과 검증 예외
using System.Linq; // 종목과 가격 비교
using ProjectGamma.Market; // 가격 엔진 사용

internal static class Program // 검증 실행 진입점
{
    private static void Main() // 가격 엔진 검증 실행
    {
        CheckInitialQuotesAndTick(); // 초기 종목과 첫 틱 확인
        CheckSeedAndFrameIndependence(); // 시드와 프레임 분할 확인
        CheckCatchUpLimit(); // 지연 프레임 상한 확인
        CheckSessionClose(); // 장 마감 경계 확인
        CheckDailyPriceLimits(); // 가격 제한과 변동 정지 확인
        CheckInvalidElapsedTime(); // 잘못된 시간 입력 확인
        CheckCallbackReentry(); // 가격 알림 중 재진입 확인
        CheckCandlesFollowEveryStock(); // 종목별 10분봉의 가격과 시각 확인
        CheckCandlesAcrossCatchUpAndClose(); // 지연 프레임과 장 마감의 이력 확인
        MarketAccountChecks.Run(); // 시장가 주문과 잔고 검증
        MarketNewsChecks.Run(); // 뉴스 출처와 시세 반영 순서 검증
        MarketNewsTimelineChecks.Run(); // 전체 거래일의 뉴스 데이터와 대상·공개 시각 검증
        TradingCampaignChecks.Run(); // 거래일 반복과 일일 정산 검증
        CampaignClockChecks.Run(); // 생활 시각과 시장 틱 연결 검증
        RoomRoutineChecks.Run(); // 우편·식사·신문과 당일 생활비 재정산 검증
        OutingChecks.Run(); // 방문 장소·시장 소모·귀가 시각 검증
        BankingChecks.Run(); // 금융 경로의 해금과 이자·원금 정산 검증
        ItemChecks.Run(); // 실제 아이템 구매·소비·배송과 정산 검증
        StockCatalogChecks.Run(); // 여섯 종목의 해금과 가격 규칙 검증
        RankUnlockChecks.Run(); // E부터 S 등급의 해금 경계와 지정가 주문 검증
        RankToolsChecks.Run(); // C등급 분산 매수와 B등급 상관 분석 검증
        ReservedOrderChecks.Run(); // 예약 주문의 자금·수량·개장 체결 검증
        PortfolioChecks.Run(); // 포트폴리오의 평가액과 거래 이력 검증
        CampaignResultChecks.Run(); // 원금 상환과 캠페인 종료를 검증
        FullCampaignChecks.Run(); // 252거래일의 전체 가격·경제·시각 흐름 검증
        GameSaveChecks.Run(); // 캠페인 전체 복원·수동 슬롯·손상 백업 검증
        SaveBoundaryChecks.Run(); // 외출·취침 복원 후 시세와 뉴스 100틱 재현 검증
        ContentDataChecks.Run(); // 개발용 데이터 시트와 게임이 읽는 콘텐츠 검사
        DifficultyChecks.Run(); // 난이도별 시작과 저장 재현 검증
        DemoCampaignChecks.Run(); // 데모 거래일 경계와 본편 인계 검증
        Console.WriteLine("가격 엔진 검증 7개 통과"); // 검증 결과 표시
        Console.WriteLine("캔들 이력 검증 2개 통과"); // 캔들 검증 결과 표시
    }

    private static void CheckCandlesFollowEveryStock() // 모든 종목의 독립적인 캔들 검증
    {
        var market = new MarketEngine(42); // 개장 시장 생성
        var previous = market.Quotes; // 최초 가격 스냅숏
        Require(previous.Select((quote, index) => market.GetCandles(index).Count).All(count => count == 0), "첫 틱 전에 캔들 존재"); // 개장 전 빈 이력 확인
        market.Ticked += () => // 전체 캔들 기록 직후 검증
        {
            for (var index = 0; index < previous.Count; index++) // 각 종목의 독립 이력 순회
            {
                var candles = market.GetCandles(index); // 현재 종목의 이력
                var candle = candles[candles.Count - 1]; // 가장 최근 캔들
                var opening = previous[index].Price; // 직전 틱 현재가
                var closing = market.Quotes[index].Price; // 이번 틱 현재가
                Require(candles.Count == market.TickCount && candle.OpenTime == market.MarketTime - TimeSpan.FromMinutes(10), "봉 개수 또는 시작 시각 불일치"); // 10분 간격과 알림 순서 확인
                Require(candle.Open == opening && candle.Close == closing, "봉의 시작·종료 가격 불일치"); // 종목별 시가와 종가 확인
                Require(candle.High == Math.Max(opening, closing) && candle.Low == Math.Min(opening, closing), "봉의 관측 고가·저가 불일치"); // 관측한 가격 범위 확인
            }
            previous = market.Quotes; // 다음 봉의 시작 가격 저장
        };
        market.Advance(6d); // 세 구간 연속 처리
        Require(market.GetCandles(0)[0].Open == 35000 && market.GetCandles(1)[0].Open == 25000 && market.GetCandles(2)[0].Open == 45000, "종목 이력 간 가격 혼입"); // 종목별 개장가 분리 확인
    }

    private static void CheckCandlesAcrossCatchUpAndClose() // 지연 프레임과 마지막 시각 검증
    {
        var market = new MarketEngine(17); // 다른 시드로 검증 시장 생성
        var candles = market.GetCandles(1); // 장 시작에 보관한 읽기 전용 이력
        market.Advance(22d); // 다섯 틱 처리 상한 초과
        Require(candles.Count == 5, "지연 프레임의 중간 캔들 누락"); // 같은 이력에 중간 틱 전부 기록 확인
        for (var tick = 5; tick < MarketEngine.TicksPerSession; tick++) // 폐장까지 남은 틱 순회
        {
            market.Advance(2d); // 다음 캔들 진행
        }
        market.Advance(10d); // 폐장 후 시간 진행 시도
        Require(candles.Count == 39 && candles[38].OpenTime == TimeSpan.FromMinutes(920), "마지막 15시 20분 봉 또는 마감 처리 불일치"); // 15시 30분 완성 봉 확인
        Require(candles.Zip(candles.Skip(1), (left, right) => left.Close == right.Open).All(continuous => continuous), "연속 봉의 시가와 종가 단절"); // 봉 사이 가격 연속성 확인
    }

    private static void CheckInitialQuotesAndTick() // 개장 상태와 첫 갱신 검증
    {
        var market = new MarketEngine(42); // 고정 시드로 개장
        var openingQuotes = market.Quotes; // 최초 시세 보관
        var signals = 0; // 가격 갱신 알림 횟수
        market.Ticked += () => // 갱신 직후 상태 확인
        {
            signals++; // 갱신 횟수 증가
            Require(market.TickCount == signals, "틱 번호와 알림 횟수 불일치"); // 틱 처리 순서 확인
            Require(market.Quotes.Zip(openingQuotes, (quote, opening) => quote.Price != opening.Price).All(changed => changed), "여섯 종목 동시 갱신 실패"); // 해금과 무관한 전체 시세 갱신 확인
        };
        Require(market.MarketTime == TimeSpan.FromHours(9), "개장 시각 불일치"); // 오전 9시 확인
        Require(openingQuotes.Select(quote => quote.Ticker).SequenceEqual(new[] { "DBEN", "GAON", "NXGM", "TRSC", "CLBI", "ARCA" }), "시장에 기획서의 여섯 종목이 없거나 순서가 다름"); // 초기 세 종목과 표준 해금 순서 확인
        Require(openingQuotes.Select(quote => quote.Price).SequenceEqual(new[] { 35000, 25000, 45000, 80000, 120000, 50000 }), "초기 기준가 불일치"); // 여섯 종목 기준가 확인
        market.Advance(1.75d); // 틱 간격 미만 경과
        Require(signals == 0 && market.TickCount == 0, "2초 전에 가격 갱신 발생"); // 조기 틱 미발생 확인
        market.Advance(0.25d); // 첫 틱 시각 도달
        Require(signals == 1 && market.MarketTime == TimeSpan.FromMinutes(550), "첫 틱 시각 불일치"); // 오전 9시 10분 확인
        Require(openingQuotes[0].Price == 35000, "이전 시세 스냅숏 변경"); // 이전 시세 보존 확인
    }

    private static void CheckSeedAndFrameIndependence() // 재현성과 고정 틱 검증
    {
        var longFrames = new MarketEngine(42); // 긴 프레임 비교 시장
        var differentSeed = new MarketEngine(17); // 다른 시드 비교 시장
        var sixtyHertz = new MarketEngine(42); // 초당 60프레임 비교 시장
        var oneTwentyHertz = new MarketEngine(42); // 초당 120프레임 비교 시장
        for (var tick = 0; tick < MarketEngine.TicksPerSession; tick++) // 하루 시세 비교 반복
        {
            longFrames.Advance(2d); // 동일 경과 시간 일괄 반영
            for (var frame = 0; frame < 120; frame++) // 60프레임 기준으로 2초 분할
            {
                sixtyHertz.Advance(1d / 60d); // 초당 60프레임의 경과 시간 반영
                oneTwentyHertz.Advance(1d / 120d); // 초당 120프레임의 첫 경과 시간 반영
                oneTwentyHertz.Advance(1d / 120d); // 초당 120프레임의 두 번째 경과 시간 반영
            }
            Require(sixtyHertz.TickCount == longFrames.TickCount && oneTwentyHertz.TickCount == longFrames.TickCount, "프레임 간격에 따른 틱 지연"); // 같은 시간의 틱 번호 비교
            var expectedPrices = longFrames.Quotes.Select(quote => quote.Price); // 일괄 처리한 기준 시세
            Require(sixtyHertz.Quotes.Select(quote => quote.Price).SequenceEqual(expectedPrices), "60Hz 분할에 따른 시세 차이"); // 초당 60프레임 시세 확인
            Require(oneTwentyHertz.Quotes.Select(quote => quote.Price).SequenceEqual(expectedPrices), "120Hz 분할에 따른 시세 차이"); // 초당 120프레임 시세 확인
        }
        differentSeed.Advance(2d); // 다른 시드 첫 틱 반영
        var reference = new MarketEngine(42); // 동일 개장 기준 시장
        reference.Advance(2d); // 기준 시장 첫 틱 반영
        Require(!reference.Quotes.Select(quote => quote.Price).SequenceEqual(differentSeed.Quotes.Select(quote => quote.Price)), "시드 변경 효과 없음"); // 시드별 변동 차이 확인
    }

    private static void CheckCatchUpLimit() // 지연 프레임 상한 검증
    {
        var market = new MarketEngine(42); // 테스트용 시장 생성
        market.Advance(21.5d); // 다섯 틱을 초과한 프레임
        Require(market.TickCount == 5, "프레임당 5틱 처리 제한 불일치"); // 초과 틱 폐기 확인
        market.Advance(0.25d); // 잔여 시간 일부 충족
        Require(market.TickCount == 5, "초과 틱이 다음 프레임으로 이월"); // 밀린 틱 미이월 확인
        market.Advance(0.25d); // 잔여 시간으로 다음 틱 도달
        Require(market.TickCount == 6, "잔여 시간으로 다음 틱 도달 실패"); // 틱 미만 시간 보존 확인
    }

    private static void CheckSessionClose() // 하루 거래 시간 검증
    {
        var market = new MarketEngine(42); // 테스트용 시장 생성
        var signals = 0; // 마감 이후 갱신 감시
        market.Ticked += () => signals++; // 틱 알림 횟수 기록
        for (var tick = 0; tick < 39; tick++) // 하루 전체 틱 진행
        {
            market.Advance(2d); // 한 틱 경과
        }
        var closingQuotes = market.Quotes; // 종가 스냅숏 보관
        market.Advance(30d); // 마감 이후 시간 경과
        Require(!market.IsOpen && market.MarketTime == TimeSpan.FromMinutes(930), "15시 30분 폐장 실패"); // 폐장 시각 확인
        Require(signals == 39 && ReferenceEquals(closingQuotes, market.Quotes), "폐장 후 추가 시세 갱신"); // 폐장 후 종가 고정 확인
    }

    private static void CheckDailyPriceLimits() // 일간 가격 제한 검증
    {
        foreach (var falling in new[] { false, true }) // 상승과 하락 극단 변동 검증
        {
            var random = new LargeMoveRandom(); // 제한가에 도달할 큰 난수
            random.Falling = falling; // 검증할 변동 방향 설정
            var market = new MarketEngine(random); // 고정 난수 시장 생성
            var expectedLimit = falling ? 24500 : 45500; // 동보에너지 하한과 상한
            while (market.Quotes[0].Price != expectedLimit && market.TickCount < 20) // 제한가 도달까지 진행
            {
                market.Advance(2d); // 큰 가격 변동 한 틱 적용
                Require(market.Quotes[0].Price >= 24500 && market.Quotes[0].Price <= 45500, "일간 가격 제한 초과"); // 양쪽 가격 제한 확인
            }
            Require(market.Quotes[0].Price == expectedLimit, "일간 제한가 도달 실패"); // 제한가 정확성 확인
            random.Falling = !falling; // 제한가 반대 방향으로 난수 변경
            market.Advance(2d); // 제한가 도달 이후 한 틱 진행
            Require(market.Quotes[0].Price == expectedLimit, "제한가 도달 후 당일 가격 변경"); // 당일 추가 변동 정지 확인
        }
    }

    private static void CheckInvalidElapsedTime() // 잘못된 시간 입력 검증
    {
        var market = new MarketEngine(42); // 테스트용 시장 생성
        foreach (var elapsed in new[] { -1d, double.NaN, double.PositiveInfinity }) // 허용되지 않는 시간 값 순회
        {
            var rejected = false; // 입력 거부 상태 초기화
            try // 잘못된 입력 시도
            {
                market.Advance(elapsed); // 잘못된 시간 전달
            }
            catch (ArgumentOutOfRangeException) // 입력 범위 예외 처리
            {
                rejected = true; // 정상 거부 표시
            }
            Require(rejected && market.TickCount == 0, "잘못된 시간 입력으로 시장 상태 변경"); // 입력 오류 시 상태 보존 확인
        }
    }

    private static void CheckCallbackReentry() // 가격 알림 도중 틱 재진입 검증
    {
        var market = new MarketEngine(42); // 테스트용 시장 생성
        var rejected = false; // 재진입 거부 상태
        Action listener = null; // 한 번만 실행되는 구독자 변수
        listener = () => // 최초 갱신 알림 처리
        {
            market.Ticked -= listener; // 추가 알림 전에 이 구독자 제거
            try // 알림에서 틱 진행 시도
            {
                market.Advance(10d); // 갱신 도중 다시 시간 전달
            }
            catch (InvalidOperationException) // 틱 중복 처리 방지
            {
                rejected = true; // 정상 거부 기록
            }
        };
        market.Ticked += listener; // 재진입을 시도할 구독자 등록
        market.Advance(2d); // 최초 틱과 알림 전달
        Require(rejected && market.TickCount == 1, "갱신 알림에서 중복 틱 발생"); // 재진입 거부와 틱 일관성 확인
        market.Advance(2d); // 다음 프레임 시간 전달
        Require(market.TickCount == 2, "갱신 종료 후 다음 틱 처리 실패"); // 정상 예약 처리 복구 확인
    }

    private static void Require(bool condition, string message) // 검증 조건 검사
    {
        if (!condition) // 검증 미충족 확인
        {
            throw new InvalidOperationException(message); // 실패 원인 보고
        }
    }

    private sealed class LargeMoveRandom : Random // 제한가 검증용 난수
    {
        private bool nextIsAngle; // 정규분포 각도 입력 순서
        public bool Falling { get; set; } // 하락 방향 설정

        public override double NextDouble() // 순서에 따른 고정 난수 반환
        {
            var value = nextIsAngle ? (Falling ? 0.5d : 0d) : 0.999999999999d; // 방향과 큰 변화량 선택
            nextIsAngle = !nextIsAngle; // 다음 입력 순서 전환
            return value; // 고정 난수 전달
        }
    }
}
