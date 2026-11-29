using System; // 뉴스 시나리오와 검증 실패 예외
using System.Linq; // 일반 기사와 확인 기사 공개를 따로 비교
using ProjectGamma.Market; // 시장 엔진과 뉴스 모델

internal static class MarketNewsChecks // 뉴스 기능 검증 묶음
{
    internal static void Run() // 뉴스 검증 실행 순서
    {
        CheckPublicationBeforePriceImpact(); // 공개 틱과 첫 충격 틱의 차이 검증
        CheckSourceProfilesAndDecay(); // 출처별 정책과 감쇠 가중치 검증
        CheckDecisionBeforeImpact(); // 헤드라인을 확인한 장중 진입 시점의 차이 검증
        CheckOverlappingHeadlines(); // 중복 뉴스와 한 프레임의 여러 틱 검증
        CheckPriceLimitAndUnaffectedStocks(); // 가격 제한과 나머지 종목의 변동 검증
        CheckPrototypeSchedule(); // 일반 게임 세션의 뉴스 일정 검증
        Console.WriteLine("시장 뉴스 검증 6개 통과"); // 뉴스 검증 결과 출력
    }

    private static void CheckPublicationBeforePriceImpact() // 뉴스 공개와 체결가 반영 경계 검증
    {
        var report = new MarketNews("DBEN", "공급계약 공시", MarketNewsSource.Disclosure, 1, 0.1d); // 한 틱 뒤에 영향을 주는 공시
        var market = new MarketEngine(new CalmRandom(), new[] { report }); // 기본 변동이 없는 뉴스 시장
        var notifications = 0; // 틱별 관찰 횟수
        market.Ticked += () => // 시세와 뉴스 상태를 같은 틱에서 확인
        {
            notifications++; // 화면 알림 횟수 기록
            if (market.TickCount == 1) // 뉴스가 공개되는 틱 확인
            {
                Require(market.PublishedNews.Count == 1 && market.PublishedNews[0].Headline == report.Headline, "공개 틱의 뉴스 누락"); // 화면에서 사용할 뉴스의 즉시 제공 확인
                Require(market.Quotes[0].Price == 35000, "발행 틱에 뉴스가 가격에 반영됨"); // 공개 틱의 기존 시세 보존 확인
            }
        };
        Require(market.PublishedNews.Count == 0, "발행 전 뉴스 노출"); // 발행 전 목록 공개 제한 확인
        market.Advance(2d); // 9시 10분 뉴스 공개
        market.Advance(1.99d); // 다음 틱 직전까지 경과
        Require(market.Quotes[0].Price == 35000 && notifications == 1, "다음 틱 전에 뉴스 충격 발생"); // 선행 진입 가능 구간 확인
        market.Advance(0.01d); // 9시 20분 첫 가격 충격
        Require(market.Quotes[0].Price == 38500 && market.GetCandles(0)[1].Close == 38500, "다음 틱의 시세 또는 캔들 반영 실패"); // 현재가와 캔들의 일치 확인
        market.Advance(2d); // 반영 기간 이후 진행
        Require(market.Quotes[0].Price == 38500 && market.Quotes[1].Price == 25000, "종료된 뉴스 재적용 또는 다른 종목 변동"); // 충격 재적용과 대상 혼입 방지 확인
    }

    private static void CheckSourceProfilesAndDecay() // 다섯 출처의 신뢰도와 가격 반영 정책 검증
    {
        var sources = new[] { MarketNewsSource.Disclosure, MarketNewsSource.EconomyArticle, MarketNewsSource.BreakingReport, MarketNewsSource.Community, MarketNewsSource.Unknown }; // 기획서의 출처 다섯 종류
        var credibility = new[] { 100, 85, 65, 40, 25 }; // 출처별 신뢰도 수치
        var durations = new[] { 1, 2, 4, 6, 8 }; // 출처별 가격 반영 틱 수
        for (var index = 0; index < sources.Length; index++) // 모든 출처의 충격 분할 검사
        {
            var item = new MarketNews("DBEN", "시험 뉴스", sources[index], 3, -0.12d); // 하락 뉴스의 충격 가중치 검증 대상
            Require(item.ReliabilityPercent == credibility[index] && item.ImpactTicks == durations[index], "출처별 신뢰도 또는 반영 기간 불일치"); // 기획서 수치 확인
            Require(item.FirstImpactTick == 4 && item.LastImpactTick == 3 + durations[index] && item.FirstImpactTime == TimeSpan.FromMinutes(580) && item.LastImpactTime == TimeSpan.FromMinutes(570 + durations[index] * 10), "실제 충격 구간과 표시 시각 불일치"); // 헤드라인의 최초·최종 반영 시각 확인
            Require(item.GetImpactPhase(3) == MarketNewsImpactPhase.Waiting && item.GetImpactPhase(3 + durations[index]) == MarketNewsImpactPhase.Finished, "대기 또는 반영 종료 표기 불일치"); // 공개 시점과 최종 가격 틱의 단계 확인
            Require(item.GetReturnAt(3) == 0d && item.GetReturnAt(4 + durations[index]) == 0d, "반영 구간 바깥의 충격 발생"); // 시작과 종료 경계 확인
            var total = 0d; // 분할 충격의 합계
            var previous = double.PositiveInfinity; // 첫 구간의 비교 기준
            for (var step = 1; step <= durations[index]; step++) // 뉴스가 반영되는 각 틱 검사
            {
                var magnitude = -item.GetReturnAt(3 + step); // 하락 방향 충격 크기
                Require(magnitude > 0 && magnitude < previous, "충격의 감쇠 또는 방향 불일치"); // 첫 틱 이후 단조 감쇠 확인
                total += magnitude; // 틱별 충격량 합산
                previous = magnitude; // 다음 충격 크기의 비교 기준
            }
            Require(Math.Abs(total - 0.12d) < 1e-10d, "전체 분할 충격이 설계값과 불일치"); // 가중치 합계 1 확인
            if (durations[index] >= 4) // 여러 틱에 걸쳐 반영되는 출처 확인
            {
                Require(Math.Abs(item.GetReturnAt(4) + 0.048d) < 1e-10d, "긴 반영 구간의 첫 틱 가중치 불일치"); // 첫 틱 40% 확인
            }
        }
    }

    private static void CheckDecisionBeforeImpact() // 뉴스 공개 직후와 반영 종료 후의 진입 가격 검증
    {
        var report = new MarketNews("DBEN", "생산 계약의 경제지 기사", MarketNewsSource.EconomyArticle, 3, 0.10d); // 두 틱 반영의 상승 기사 준비
        var engine = new MarketEngine(new CalmRandom(), new[] { report }); // 통제 가격에서 실제 거래 가능한 시장
        var early = new MarketAccount(engine); // 공시를 읽은 즉시 진입할 계좌
        var late = new MarketAccount(engine); // 모든 반영 뒤 진입할 대조 계좌
        engine.Advance(6d); // 09시 30분에 기사가 공개되도록 진행
        var published = engine.PublishedNews[0]; // 화면에 제공하는 공개 뉴스 한 건
        Require(published.ReportedDirection == 1 && published.GetImpactPhase(engine.TickCount) == MarketNewsImpactPhase.Waiting && !early.CanSeeNewsReliability, "신규 계좌의 공개 뉴스 상태 또는 신뢰도 해금 오류"); // 방향과 반영 단계가 표시 가능한 상태인지 확인
        var first = early.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true); // 첫 충격 전에 들어가는 매수
        engine.Advance(2d); // 첫 60% 반영 틱 진행
        Require(engine.Quotes[0].Price == 37100 && published.GetImpactPhase(engine.TickCount) == MarketNewsImpactPhase.Applying, "첫 충격과 진행 단계 불일치"); // 실제 시세와 표시 상태 동기화 확인
        engine.Advance(2d); // 나머지 40% 반영 틱 진행
        var second = late.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true); // 영향이 종료된 시가에서 뒤늦게 주문
        Require(first.UnitPrice == 35000 && second.UnitPrice == 38584 && early.GetPosition(0).UnrealizedProfit > late.GetPosition(0).UnrealizedProfit && published.GetImpactPhase(engine.TickCount) == MarketNewsImpactPhase.Finished, "뉴스 공개 후 선행 진입과 반영 종료 주문의 차이 누락"); // 뉴스 해석이 실제 거래 결과에 영향을 미치는지 검증
    }

    private static void CheckOverlappingHeadlines() // 같은 틱의 상쇄 충격과 지연 프레임 검증
    {
        var later = new MarketNews("GAON", "임대 계약 기사", MarketNewsSource.Disclosure, 4, 0.08d); // 다른 종목의 뒤늦은 뉴스
        var up = new MarketNews("DBEN", "계약 공시", MarketNewsSource.Disclosure, 2, 0.1d); // 같은 시각의 상승 뉴스
        var down = new MarketNews("DBEN", "비용 공시", MarketNewsSource.Disclosure, 2, -0.05d); // 같은 시각의 하락 뉴스
        var market = new MarketEngine(new CalmRandom(), new[] { later, up, down }); // 발행 순서가 섞인 뉴스 일정
        market.Advance(8d); // 네 틱을 한 프레임에서 처리
        Require(market.GetCandles(0)[1].Close == 35000 && market.GetCandles(0)[2].Close == 36750, "같은 틱의 충격 합산 또는 발행 지연 오류"); // 공개 시세와 합산 충격 확인
        Require(market.PublishedNews.Count == 3 && market.PublishedNews[0].Headline == up.Headline && market.PublishedNews[2].Headline == later.Headline, "뉴스 일정 순서 또는 동시 공개 누락"); // 동시 발생 및 시간순 공개 확인
        Require(market.Quotes[1].Price == 25000, "나중 뉴스의 발행 틱 반영"); // 마지막 공개 뉴스의 미반영 확인
        market.Advance(2d); // 다른 종목의 가격 반영 시작
        Require(market.Quotes[1].Price == 27000, "나중 뉴스의 반영 누락"); // 다음 틱의 독립적인 종목 가격 확인
    }

    private static void CheckPriceLimitAndUnaffectedStocks() // 뉴스 급등 제한과 종목별 난수 검증
    {
        var report = new MarketNews("DBEN", "대형 수주 공시", MarketNewsSource.Disclosure, 1, 0.2d); // 합산 시 상한을 넘는 공시
        var market = new MarketEngine(new Random(42), new[] { report, report }); // 가격 상한 시험용 뉴스 시장
        var baseline = new MarketEngine(new Random(42)); // 같은 시드의 뉴스 없는 대조 시장
        for (var tick = 0; tick < 8; tick++) // 상한 도달 이후까지 비교
        {
            market.Advance(2d); // 뉴스 시장 진행
            baseline.Advance(2d); // 대조 시장 진행
            Require(market.Quotes[1].Price == baseline.Quotes[1].Price && market.Quotes[2].Price == baseline.Quotes[2].Price, "상한가 종목의 뉴스가 다른 종목의 난수를 변경"); // 직접 대상 외 가격 유지 확인
        }
        Require(market.Quotes[0].Price == 45500, "뉴스 적용 후 일간 상한 미준수"); // 뉴스 주가의 상한 고정 확인
    }

    private static void CheckPrototypeSchedule() // 실제 게임의 공개 시각과 뉴스 목록 검증
    {
        var market = new MarketEngine(42); // 실제 씬과 같은 뉴스 일정의 시장 생성
        var expected = new[] { 3, 9, 15, 22, 28 }; // 프로토타입의 다섯 발행 틱
        var published = 0; // 이번 틱까지 발행한 뉴스 수
        Require(market.PublishedNews.Count == 0, "개장 전 프로토타입 뉴스 노출"); // 초기 뉴스 목록 비공개 확인
        for (var tick = 1; tick <= MarketEngine.TicksPerSession; tick++) // 한 거래일의 모든 발행 경계 확인
        {
            market.Advance(2d); // 실제 시장의 한 틱 경과
            if (published < expected.Length && tick == expected[published]) // 예정된 뉴스의 발행 시점 확인
            {
                published++; // 현재까지 발행된 뉴스 수 갱신
                var original = market.PublishedNews.Where(item => !item.IsCorrection).ToArray(); // 튜토리얼 고정 기사만 확인
                Require(original.Length == published && original[published - 1].PublishedTime == market.MarketTime, "프로토타입 뉴스 발행 시각 불일치"); // 뉴스 시각과 시장 틱의 일치 확인
            }
            Require(market.PublishedNews.Count(item => !item.IsCorrection) == published, "프로토타입 뉴스 발행 누락 또는 중복"); // 예정 시각의 원본 기사는 확인 뉴스와 분리
        }
    }

    private static void Require(bool condition, string message) // 개별 뉴스 검증 조건 검사
    {
        if (!condition) // 검증 실패 조건 확인
        {
            throw new InvalidOperationException(message); // 실패 원인 출력
        }
    }

    private sealed class CalmRandom : Random // 기본 변동을 없애는 테스트 난수
    {
        public override double NextDouble() => 0d; // 정규 난수 반지름을 0으로 고정
    }
}
