using System; // 봇 전용 난수와 매수 여유금 계산
using System.Collections.Generic; // 거래 가능한 종목 목록
using ProjectGamma.Market; // 실제 공개 뉴스·시장가 주문

internal enum BotKind // 기획서의 여섯 전략
{
    Idle, // 무행동
    Random, // 무작위
    BuyAndHold, // 매수보유
    NewsFollower, // 뉴스추종
    Reliability, // 신뢰도
    PerfectInformation // 완전정보
}

internal sealed class TradingBot // 현재 거래일에 적용할 전략
{
    private readonly BotKind kind; // 이번 캠페인의 전략
    private readonly Random random; // 가격과 뉴스를 변경하지 않는 전략용 난수
    private readonly NewsBot news; // 공개 뉴스에 반응하는 세 전략의 공통 매매

    internal TradingBot(BotKind kind, int seed, int stockCount) // 전략별 독립 실행 상태 초기화
    {
        this.kind = kind; // 캠페인 전체에 고정할 전략
        random = new Random(seed ^ 0x35052019); // 시장 시드와 분리한 무작위 주문 난수
        if (kind is BotKind.NewsFollower or BotKind.Reliability or BotKind.PerfectInformation) // 뉴스 기반 전략 확인
        {
            news = new NewsBot(kind, stockCount); // 종목별 보유 기간과 확인한 뉴스 기록
        }
    }

    internal void Trade(TradingCampaign campaign) // 시장이 열린 현재 틱에서 전략 적용
    {
        if (news != null) // 각 공개 시각에 매매하는 뉴스 전략 확인
        {
            news.Trade(campaign); // 현재 공개 뉴스와 종료 시각에 따른 매매
            return; // 개장 시 전용 전략 건너뛰기
        }
        if (kind == BotKind.Idle || campaign.Engine.TickCount != 0) // 무행동 또는 개장 시점이 아닌 틱 확인
        {
            return; // 시장가 주문 생략
        }
        var stocks = UnlockedStocks(campaign); // 현재 플레이어가 거래할 수 있는 종목
        if (kind == BotKind.BuyAndHold && campaign.TradingDay == 1) // 분산 배분을 최초 개장에만 실행
        {
            BuyEvenly(campaign, stocks); // 초기 가용 자금을 열린 종목에 균등 배분
        }
        else if (kind == BotKind.Random) // 무작위 전략의 매일 개장 행동 확인
        {
            TradeRandomly(campaign, stocks); // 주식이나 현금을 무작위로 선택해 주문
        }
    }

    private void TradeRandomly(TradingCampaign campaign, List<int> stocks) // 하루 한 번 매수·매도·관망 중 선택
    {
        var decision = random.Next(3); // 세 가지 선택에 같은 확률 적용
        if (decision == 0) // 거래를 하지 않는 날 확인
        {
            return; // 종목·현금 보유 유지
        }
        if (decision == 1 && stocks.Count > 0) // 매수와 해금된 종목 존재 여부 확인
        {
            var stock = stocks[random.Next(stocks.Count)]; // 해금된 후보에서 한 종목 선택
            Buy(campaign, stock, TradingFunds(campaign) / 2); // 매수용 자금의 절반 사용
        }
        else if (decision == 2) // 매도 여부 확인
        {
            stocks.RemoveAll(index => SellableQuantity(campaign.Account, index) == 0); // 주식이 없는 종목 제외
            if (stocks.Count > 0) // 실제 시장가로 팔 수 있는 종목 확인
            {
                var stock = stocks[random.Next(stocks.Count)]; // 보유 종목 중 하나 선택
                var shares = Math.Max(1, SellableQuantity(campaign.Account, stock) / 2); // 한 주 이상인 보유 수량의 절반
                Execute(campaign.Account, OrderSide.Sell, stock, shares); // 실제 수수료와 세금으로 매도
            }
        }
    }

    internal static List<int> UnlockedStocks(TradingCampaign campaign) // 계좌에서 현재 거래 가능한 종목 수집
    {
        var stocks = new List<int>(campaign.Engine.Quotes.Count); // 거래 가능 종목을 담을 목록
        for (var index = 0; index < campaign.Engine.Quotes.Count; index++) // 화면 종목의 고정 순서 순회
        {
            if (campaign.Account.IsStockUnlocked(index)) // 실제 계좌의 해금 등급 검증
            {
                stocks.Add(index); // 이번 결정에서 주문할 수 있는 종목 등록
            }
        }
        return stocks; // 해금된 종목 목록 반환
    }

    internal static void BuyEvenly(TradingCampaign campaign, List<int> stocks) // 대상 종목에 주문 예산 균등 배분
    {
        if (stocks.Count == 0) // 해금되어 있고 정보가 적용되는 종목 확인
        {
            return; // 매수할 종목이 없는 처리
        }
        var budget = TradingFunds(campaign) / stocks.Count; // 종목 한 개의 균등 예산
        foreach (var index in stocks) // 실제 주문 대상 종목 순회
        {
            Buy(campaign, index, budget); // 각 종목의 현재가와 비용에 맞춰 주문
        }
    }

    private static long TradingFunds(TradingCampaign campaign) // 생활비와 현재 고지서를 제외한 주식 예산
    {
        var reserve = TradingCampaign.DailyLivingCost * TradingCampaign.TradingDaysPerMonth; // 한 달 생활비 유보
        var interest = campaign.InterestPaid ? 0L : campaign.MonthlyInterest; // 이번 달의 미납 이자 유보
        return Math.Max(0L, campaign.Account.Cash - reserve - interest); // 현재 보유 현금의 투자 가능분
    }

    private static void Buy(TradingCampaign campaign, int stock, long budget) // 수수료를 포함한 현재가 매수
    {
        var account = campaign.Account; // 거래 수수료와 주문 계좌 확인
        var costPerShare = campaign.Engine.Quotes[stock].Price * (1m + account.FeeRate); // 한 주의 수수료 포함 예상 비용
        var shares = (int)Math.Min(int.MaxValue, decimal.Floor(budget / costPerShare)); // 예산 안의 정수 수량
        if (shares > 0) // 최소 한 주를 살 수 있는 경우 확인
        {
            Execute(account, OrderSide.Buy, stock, shares); // 실제 시장가 매수와 원장 기록
        }
    }

    internal static int SellableQuantity(MarketAccount account, int stock) => (int)Math.Min(int.MaxValue, account.GetAvailableShares(stock)); // 계좌에서 현재 주문 가능한 보유 수량

    internal static void SellAll(MarketAccount account, int stock) // 현재 거래 가능한 보유 주식 매도
    {
        var shares = SellableQuantity(account, stock); // 가용 주식에서 주문 수량 계산
        if (shares > 0) // 매도할 보유 주식 확인
        {
            Execute(account, OrderSide.Sell, stock, shares); // 실제 현재가와 비용으로 매도
        }
    }

    private static void Execute(MarketAccount account, OrderSide side, int stock, int shares) // 화면과 동일한 체결 API 사용
    {
        var result = account.ExecuteMarketOrder(side, stock, shares, confirmed: true); // 헤드리스 봇의 확인 및 실제 주문
        if (result.Error != MarketOrderError.None) // 봇이 사전 검증한 거래의 거절 여부 확인
        {
            throw new InvalidOperationException($"{side} 종목 {stock} 수량 {shares} 주문 오류 {result.Error}"); // 집계에 숨길 수 없는 주문 오류 표시
        }
    }
}

internal sealed class NewsBot // 공개 정보의 선별과 반영 기간 매매
{
    private readonly BotKind kind; // 뉴스 전략의 선택 기준
    private readonly int[] sellAt; // 뉴스에 따라 매수한 주식의 매도 예정 틱
    private int day; // 마지막으로 확인한 거래일
    private int seen; // 해당 거래일에 판단을 끝낸 공개 뉴스 수

    internal NewsBot(BotKind kind, int stockCount) // 뉴스 전략의 종목별 주문 상태 초기화
    {
        this.kind = kind; // 이후 공개 뉴스에 적용할 선별 정책
        sellAt = new int[stockCount]; // 뉴스 효과가 끝나면 매도할 종목별 기록
    }

    internal void Trade(TradingCampaign campaign) // 공개된 새 기사의 매매와 반영 종료 처리
    {
        var engine = campaign.Engine; // 현재 틱과 공개 목록을 가진 시장
        var newDay = day != campaign.TradingDay; // 전일 종가 이후 만료된 주문 확인
        if (newDay) // 전일 뉴스 목록이 개장 시 초기화된 경우
        {
            day = campaign.TradingDay; // 새 거래일 갱신
            seen = 0; // 첫 공개 기사부터 다시 확인
        }
        for (var index = 0; index < sellAt.Length; index++) // 종목별 반영 종료 시각 확인
        {
            if (sellAt[index] > 0 && (newDay || engine.TickCount >= sellAt[index])) // 매도 예정 시각 또는 장 마감 뒤 첫 거래 확인
            {
                TradingBot.SellAll(campaign.Account, index); // 반영 종료 직후 시장가 매도
                sellAt[index] = 0; // 기존 보유 기간 기록 지우기
            }
        }
        while (seen < engine.PublishedNews.Count) // 이미 발행한 새 기사만 순서대로 판단
        {
            var item = engine.PublishedNews[seen++]; // 이번 틱까지 공개된 내용 조회
            var truth = kind != BotKind.PerfectInformation || item.IsTrue; // 완전정보 봇만 내부 진위 조회
            if (item.ReportedDirection != 0 && Accepts(kind, item.Source, truth)) // 공개된 호악재 방향과 전략의 기준 적용
            {
                TradeNews(campaign, item); // 공개 대상과 반영 구간에 맞춘 주문
            }
        }
    }

    internal static bool Accepts(BotKind kind, MarketNewsSource source, bool truth) => kind switch // 공개 출처 또는 완전정보 기준 선택
    {
        BotKind.NewsFollower => true, // 모든 공개 뉴스의 주장 수용
        BotKind.Reliability => source is MarketNewsSource.Disclosure or MarketNewsSource.EconomyArticle, // 공개 출처로 판별한 신뢰도 85% 이상
        BotKind.PerfectInformation => truth, // 원래 주장이나 확인 뉴스의 실제 진위 사용
        _ => false // 뉴스 주문을 하지 않는 전략
    };

    private void TradeNews(TradingCampaign campaign, MarketNews item) // 동일한 방향과 주문 규칙의 뉴스 매매
    {
        var stocks = TradingBot.UnlockedStocks(campaign); // 현재 거래해도 되는 종목 후보
        stocks.RemoveAll(index => !item.Affects(campaign.Engine.Quotes[index].Ticker)); // 뉴스가 영향을 주는 공개 대상만 선택
        if (item.ReportedDirection > 0) // 기사에 나타난 호재 방향 확인
        {
            TradingBot.BuyEvenly(campaign, stocks); // 당장 사용 가능한 금액으로 해당 종목 매수
            foreach (var index in stocks) // 이번 뉴스의 실제 거래 대상 순회
            {
                sellAt[index] = Math.Max(sellAt[index], item.LastImpactTick); // 뒤에 끝나는 공개 반영 구간에 보유 종료 맞춤
            }
        }
        else // 악재가 공개된 경우 확인
        {
            foreach (var index in stocks) // 영향을 받는 보유 종목만 순회
            {
                TradingBot.SellAll(campaign.Account, index); // 가진 주식만 시장가로 매도
                sellAt[index] = 0; // 판매한 종목의 보유 기간 해제
            }
        }
    }
}
