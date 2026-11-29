using System; // 포트폴리오 검증 예외와 시각
using ProjectGamma.Market; // 시장 계좌와 거래 내역

internal static class PortfolioChecks // 보유 현황과 거래 이력 검증
{
    internal static void Run() // 포트폴리오와 내역 검사 실행
    {
        var campaign = new TradingCampaign(new MarketEngine(new ReservedOrderChecks.RallyRandom())); // 재현 가능한 거래일 생성
        var account = campaign.Account; // 실제 계좌 참조
        var buy = account.ExecuteMarketOrder(OrderSide.Buy, 0, 4, confirmed: true); // 첫 매수 체결
        campaign.AdvanceMinutes(28); // 틱 사이의 실제 체결 시각으로 이동
        account.ExecuteMarketOrder(OrderSide.Buy, 1, 2); // 확인하지 않은 주문의 이력 제외 검사
        var sell = account.ExecuteMarketOrder(OrderSide.Sell, 0, 1, confirmed: true); // 오른 가격에서 한 주 매도
        var position = account.GetPosition(0); // 첫 매수와 잔여 원가 조회
        Require(position.Quantity == 3 && position.Value == 3L * position.UnitPrice && position.FirstBought.Day == 1 && position.FirstBought.Minute == 540, "보유 수량·평가액·최초 매수 시점 불일치"); // 남은 주식의 기준 정보 확인
        Require(position.UnrealizedProfit == position.Value - position.CostBasis && position.AverageCost == account.GetAverageCost(0), "보유 원가와 평가 손익 불일치"); // 수수료 포함 원가 기준 확인
        Require(account.TotalValue == account.Cash + account.ReservedCash + position.Value && campaign.NetAssets == account.TotalValue - campaign.DebtBalance, "총평가액과 순자산 공식 불일치"); // 현금과 시가를 포함한 합계 확인
        var history = account.TradeHistory; // 실제 체결만 포함하는 원장
        Require(history.Count == 2 && history[0].Fee == buy.Fee && history[1].Tax == sell.Tax && history[1].RealizedProfit == sell.RealizedProfit, "체결 내역의 세금과 수수료 불일치"); // 실패한 주문 제외와 비용 보존
        Require(history[1].Timestamp.Day == 1 && history[1].Timestamp.Minute == 568 && history[1].HoldingMinutes == 28, "거래 시각과 보유 기간 불일치"); // 장중 분과 보유 시간 확인
        campaign.AdvanceMinutes(390); // 첫날 장 마감
        campaign.TrySleep(); // 다음 날 장 시작
        account.ExecuteMarketOrder(OrderSide.Sell, 0, 3, confirmed: true); // 남은 주식 전량 매도
        Require(account.GetPosition(0).FirstBought.Day == 0 && history[2].Timestamp.Day == 2 && history[2].HoldingMinutes == 1440, "다음 날의 거래 이력 또는 보유 시점 초기화 실패"); // 날짜 진행과 재매수 준비 확인
        account.ExecuteMarketOrder(OrderSide.Buy, 0, 1, confirmed: true); // 같은 종목 새 포지션 생성
        Require(account.GetPosition(0).FirstBought.Day == 2 && history[3].Kind == MarketTradeKind.Market, "재매수 시 새 시점 저장 실패"); // 과거 포지션의 날짜 미재사용 확인
        Console.WriteLine("포트폴리오·거래 내역 검증 1개 통과"); // 검증 결과 표시
    }

    private static void Require(bool condition, string message) // 포트폴리오 검증 조건 검사
    {
        if (!condition) // 예상과 다른 값 확인
        {
            throw new InvalidOperationException(message); // 정확한 실패 원인 출력
        }
    }
}
