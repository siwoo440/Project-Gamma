using System; // 시드 비교와 검증 예외
using System.Collections.Generic; // 실제 뉴스 데이터 목록
using System.Linq; // 공개 뉴스와 장중 가격의 순서 비교
using ProjectGamma.Market; // 실제 캠페인과 결산 유형

internal static class SimulationChecks // 헤드리스 실행기 재현 검증
{
    internal static void Run(IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains) // 전략 검증과 동일 시드 비교
    {
        CheckProductionMarket(definitions, chains); // 캐시한 입력과 기본 게임 진입점의 시세 비교
        var seeds = new[] { 1, 42, 730 }; // 전략마다 공통으로 사용할 검증 시드
        foreach (var kind in Enum.GetValues<BotKind>()) // 모든 봇의 실행 결과 검사
        {
            foreach (var seed in seeds) // 각 시드의 독립 실행 비교
            {
                var first = MarketSimulation.Run(kind, seed, definitions, chains); // 첫 번째 운영 캠페인 실행
                var second = MarketSimulation.Run(kind, seed, definitions, chains); // 같은 조건의 두 번째 실행
                Require(first == second, $"{kind} 시드 {seed}의 결과 불일치"); // 자산·기간·결산·거래·가격 추적값의 동일성
                Require(first.Outcome != CampaignOutcome.InProgress && first.Day > 0 && first.Day <= TradingCampaign.TradingDayLimit, "정상 결산 범위 벗어남"); // 실제 캠페인 종료 판정
            }
        }

        var idle = MarketSimulation.Run(BotKind.Idle, 42, definitions, chains); // 무행동 봇의 고정 결과 계산
        Require(idle.TradeCount == 0 && idle.Outcome == CampaignOutcome.Bankruptcy && idle.Reason == BankruptcyReason.NegativeNetAssets, "무거래 결산 또는 파산 원인 불일치"); // 실제 캠페인의 보호 기간과 계좌 규칙 확인
        Require(idle.Day == 22 && idle.NetAssets == -46410000L, "무행동 봇의 종료일 또는 순자산 불일치"); // 생활비 22회와 첫 달 이자 및 원금 반영 확인

        Require(NewsBot.Accepts(BotKind.NewsFollower, MarketNewsSource.Unknown, false), "뉴스추종 봇이 낮은 신뢰도의 거짓 뉴스 무시"); // 공개된 모든 기사를 따르는 전략 확인
        Require(!NewsBot.Accepts(BotKind.Reliability, MarketNewsSource.BreakingReport, true), "신뢰도 봇이 낮은 신뢰도의 참 뉴스 추종"); // 실제 진위와 무관한 공시·경제지 기준
        Require(NewsBot.Accepts(BotKind.Reliability, MarketNewsSource.EconomyArticle, false), "신뢰도 봇이 고신뢰도 뉴스의 숨은 진위 사용"); // 경제지 경계와 공개 출처만의 판정
        Require(NewsBot.Accepts(BotKind.PerfectInformation, MarketNewsSource.Unknown, true) && !NewsBot.Accepts(BotKind.PerfectInformation, MarketNewsSource.EconomyArticle, false), "완전정보 봇의 진위 선택 불일치"); // 출처와 별개인 실제 진위 기준
        CheckPublishedOrder(BotKind.NewsFollower, buys: true); // 거짓으로 판정된 호재도 공개 후 추종
        CheckPublishedOrder(BotKind.Reliability, buys: true); // 신뢰 출처의 호재를 공개 후 추종
        CheckPublishedOrder(BotKind.PerfectInformation, buys: false); // 알려진 거짓 호재를 매수 대상에서 제외
        Console.WriteLine("헤드리스 검증 통과. 봇 6종 × 시드 3개 × 재실행 2회, 기본 시장 42거래일과 시세·뉴스 일치, 공개 이후 주문 검증 완료."); // 재현 검증의 범위와 결과 출력
    }

    private static void CheckProductionMarket(IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains) // 실제 게임 진입점과 시뮬레이터의 데이터 비교
    {
        const int seed = 42; // 게임 기본 로더와 비교할 재현 시드
        var normal = new MarketEngine(seed); // 게임이 평소 생성하는 생산 시장
        var headless = MarketSimulation.CreateEngine(seed, definitions, chains); // 시뮬레이터의 미리 읽은 데이터로 생성한 시장
        for (var day = 1; day <= 42; day++) // 첫 달과 월 전환 뒤의 일정 검사
        {
            for (var tick = 1; tick <= MarketEngine.TicksPerSession; tick++) // 한 거래일의 39개 시장 틱 비교
            {
                normal.AdvanceGameMinutes(MarketEngine.MinutesPerTick); // 게임의 실제 장중 시세 처리
                headless.AdvanceGameMinutes(MarketEngine.MinutesPerTick); // 콘솔 실행에서도 같은 장중 시세 처리
                Require(normal.Quotes.SequenceEqual(headless.Quotes) && normal.PublishedNews.SequenceEqual(headless.PublishedNews), $"{day}거래일 {tick}틱 생산 시장과 시세·뉴스 불일치"); // 시드별 가격과 공개 기사 자체를 비교
            }
            if (day < 42) // 마지막 검증일 이전 확인
            {
                Require(normal.TryOpenNextTradingDay() && headless.TryOpenNextTradingDay(), $"{day}거래일 다음 시장 열기 실패"); // 생산 시장과 헤드리스 시장의 같은 순서로 날짜 전환
            }
        }
    }

    private static void CheckPublishedOrder(BotKind kind, bool buys) // 발행 시각과 진위에 따른 실제 시장가 주문 검증
    {
        var fake = new MarketNews("TEST_FALSE", "동보에너지", new[] { "DBEN" }, "수요 확대 보도", "수요가 늘었다는 보도", MarketNewsSource.EconomyArticle, 3, 0.05d, isTrue: false); // 3틱에 공개하는 고신뢰도 거짓 호재
        var campaign = new TradingCampaign(new MarketEngine(new Random(42), new[] { fake })); // 고정 기사 하나를 넣은 실제 운영 시장
        var bot = new TradingBot(kind, 42, campaign.Engine.Quotes.Count); // 같은 시장으로 비교할 뉴스 전략
        bot.Trade(campaign); // 뉴스가 발행되기 전 첫 투자 결정
        Require(campaign.Account.TradeHistory.Count == 0, $"{kind} 봇이 미래 뉴스에 반응함"); // 발행 전 주문 금지 확인
        campaign.AdvanceMinutes(fake.PublishedTick * MarketEngine.MinutesPerTick); // 발행 시각까지 실제 게임 틱 진행
        bot.Trade(campaign); // 이미 공개된 뉴스의 전략별 매수
        Require((campaign.Account.GetShares(0) > 0) == buys && campaign.Account.TradeHistory.Count == (buys ? 1 : 0), $"{kind} 봇의 뉴스 공개 이후 주문 불일치"); // 종목과 최초 체결 수 검증
        campaign.AdvanceMinutes((fake.LastImpactTick - fake.PublishedTick) * MarketEngine.MinutesPerTick); // 반영 종료 틱까지 가격 계산
        bot.Trade(campaign); // 가격 반영 구간 종료 후 보유 정리
        Require(campaign.Account.GetShares(0) == 0 && campaign.Account.TradeHistory.Count == (buys ? 2 : 0), $"{kind} 봇의 반영 종료 주문 불일치"); // 실제 매도와 포지션 종료 확인
    }

    private static void Require(bool condition, string message) // 확인 항목의 실패 원인 전달
    {
        if (!condition) // 기대 결과와 실제 결과 비교
        {
            throw new InvalidOperationException(message); // 실패 항목의 구체적인 원인 출력
        }
    }
}
