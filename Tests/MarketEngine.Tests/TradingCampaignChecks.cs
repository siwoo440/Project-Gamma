using System; // 거래일 시각과 검증 예외
using ProjectGamma.Market; // 시장·계좌·거래일 연결

internal static class TradingCampaignChecks // 프로토타입 거래일 검증 묶음
{
    internal static void Run() // 거래일 검증 실행 순서
    {
        CheckTwentyDays(); // 20거래일과 마지막 정산 검증
        CheckHoldingsPricesAndDailyRange(); // 보유량과 다음 거래일 시가 기준 검증
        CheckInterestPayment(); // 첫 달 이자 납부와 중복 차감 방지 검증
        CheckInsufficientCashAndOverdue(); // 현금 부족과 미납 기한 검증
        Console.WriteLine("거래일·정산 검증 4개 통과"); // 거래일 검증 결과 출력
    }

    private static void CheckTwentyDays() // 완전한 20거래일과 종료 경계 확인
    {
        var campaign = new TradingCampaign(42); // 실제 씬과 같은 시작 시나리오
        var market = campaign.Engine; // 거래일에 따라 이어지는 시장 엔진
        Require(campaign.Account.Cash == 5000000 && campaign.DebtBalance == 50000000, "초기 현금·채무 불일치"); // 보통 난이도 시작값 확인
        Open(campaign); // 첫 아침을 지나 기준가로 개장
        for (var day = 1; day <= 20; day++) // 첫날부터 마지막 거래일까지 순회
        {
            Require(campaign.TradingDay == day && market.MarketTime == TimeSpan.FromHours(9) && market.GetCandles(0).Count == 0 && market.PublishedNews.Count == 0, "다음 거래일 시작 상태 불일치"); // 개장 시각과 당일 시세 데이터 초기화 확인
            Require(!campaign.TrySleep(), "장중에 거래일을 건너뜀"); // 마감 이후부터 취침 허용 확인
            Close(campaign); // 39틱을 모두 처리해 장 마감
            Require(market.PublishedNews.Count == (day == 1 ? 5 : 0), "첫날 뉴스 예시가 뒤 거래일에 다시 발행됨"); // 첫 거래일 전용 뉴스 일정 확인
            var cash = 5000000L - 30000L * day; // 거래 없는 정산 후 예상 현금
            Require(campaign.LastSettlement.Day == day && campaign.LastSettlement.MarketChange == 0 && campaign.LastSettlement.DailyChange == -30000 && campaign.Account.Cash == cash, "일일 정산 금액 불일치"); // 생활비 차감과 순변동 확인
            market.Advance(10d); // 같은 날의 마감 이후 경과 시간 처리
            Require(campaign.Account.Cash == cash, "마감 후 생활비 중복 차감"); // 정산이 한 번만 발생하는지 확인
            Require(campaign.IsComplete == (day == 20), "20거래일 완료 경계 불일치"); // 마지막 거래일에서만 종료 확인
            var closingQuotes = market.Quotes; // 개장 갭 검증용 종가 스냅숏
            Require(campaign.TrySleep() == (day < 20), "다음 거래일 취침 규칙 불일치"); // 마지막 날의 추가 거래일 차단 확인
            if (day < 20) // 실제 다음 거래일이 열린 경우 확인
            {
                Open(campaign); // 다음 날 아침이 끝나면 갭 시가 적용
                for (var index = 0; index < closingQuotes.Count; index++) // 모든 종목의 개장 갭 검사
                {
                    var opening = market.Quotes[index].Price * 100L; // 정수 비율 비교를 위한 시가 환산
                    Require(opening >= closingQuotes[index].Price * 97L && opening <= closingQuotes[index].Price * 103L, "개장 갭이 3% 한도를 넘음"); // 원 단위 시가의 실제 범위 확인
                }
            }
        }
        Require(campaign.Account.Cash == 4400000 && campaign.DebtBalance == 50000000, "20거래일 종료 잔고 불일치"); // 거래 없는 최종 현금과 채무 확인
    }

    private static void CheckHoldingsPricesAndDailyRange() // 거래일별 보유량·시가·제한가 연결
    {
        var random = new LargeMoveRandom(); // 장중 제한가까지 움직이는 난수
        var market = new MarketEngine(random, startOpen: false); // 장중 상한까지 상승하는 시험 시장
        var campaign = new TradingCampaign(market); // 같은 시장에 연결한 거래일 시나리오
        Open(campaign); // 첫 아침 이후 매매 가능 상태 설정
        campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 2, confirmed: true); // 기존 계좌로 동보에너지 두 주 매수
        Close(campaign); // 첫 거래일 상한가 마감
        var closing = market.Quotes[0].Price; // 다음 개장의 기준인 첫날 종가
        Require(closing == 45500, "첫날 상한가 시험값 불일치"); // 최초 시가의 30% 상한 확인
        Require(campaign.LastSettlement.MarketChange == 2L * (closing - 35000) && campaign.LastSettlement.ClosingValue == campaign.Account.GetAccountValue(), "정산의 시장 손익 또는 자산 불일치"); // 장중 거래와 종가 평가의 손익 확인
        var yesterday = campaign.Account.GetAccountValue(); // 비용 차감 후 전일 총평가액
        Require(campaign.TrySleep(), "둘째 거래일 열기 실패"); // 첫 정산 후 정상 취침
        Open(campaign); // 둘째 날 아침을 지나 개장
        var opening = market.Quotes[0].Price; // 둘째 거래일의 시가
        Require(opening > closing && opening <= Math.Round(closing * 1.03d, MidpointRounding.AwayFromZero), "전일 종가 기준 개장 갭 불일치"); // 전일 종가와 최대 시가 갭 비교
        Require(campaign.Account.GetShares(0) == 2 && campaign.Account.Cash == 4900000 && market.IsOpen, "다음 거래일의 보유량·현금 불일치"); // 기존 계좌의 상태 보존 확인
        Close(campaign); // 둘째 거래일 상한가 마감
        Require(market.Quotes[0].Price == opening * 13 / 10 && market.Quotes[0].Price > closing, "둘째 거래일 상한가 재설정 실패"); // 새 시가 기준 가격 제한 확인
        Require(campaign.LastSettlement.DailyChange == campaign.Account.GetAccountValue() - yesterday, "둘째 거래일 손익 기준 불일치"); // 정산한 전일 자산을 기준으로 계산 확인
        Require(campaign.TrySleep(), "셋째 거래일 열기 실패"); // 원 단위 하락 제한가 검증 준비
        Open(campaign); // 셋째 날의 시가 적용
        var thirdOpening = market.Quotes[0].Price; // 하한 계산 시 소수점이 생기는 시가
        Require(thirdOpening % 10 != 0, "하한의 원 단위 반올림 시험값 불일치"); // 내림과 올림 차이가 있는 시가 확인
        random.Falling = true; // 하락 방향의 큰 기본 변동 선택
        Close(campaign); // 셋째 거래일 하한가 마감
        Require(market.Quotes[0].Price == (thirdOpening * 7 + 9) / 10, "원 단위 가격이 30% 하한을 넘음"); // 정수 가격이 실제 하락 제한을 준수하는지 확인
    }

    private static void CheckInterestPayment() // 첫 달 이자의 1회 납부와 정산 반영
    {
        var campaign = new TradingCampaign(42); // 첫 달 1일차의 시작 캠페인
        Require(campaign.MonthlyInterest == 750000 && !campaign.TryPayInterest(), "초기 이자 계산 또는 납부 시점 불일치"); // 월 이자율 1.5%와 정산 전 제한 확인
        Open(campaign); // 아침 생활 이후 장 개장
        Close(campaign); // 이자를 납부할 수 있는 첫 마감 처리
        Require(campaign.TryPayInterest() && !campaign.TryPayInterest(), "같은 고지서의 이자 중복 납부"); // 한 달 한 번 납부 보장 확인
        Require(campaign.Account.Cash == 4220000 && campaign.InterestPaid && campaign.DebtBalance == 50000000, "납부 후 현금·채무 불일치"); // 원금 관리와 현금 차감 확인
        Require(campaign.LastSettlement.InterestPaid == 750000 && campaign.LastSettlement.DailyChange == -780000, "이자 수납이 정산서에 반영되지 않음"); // 납부 당일의 비용과 최종 손익 확인
        campaign.TrySleep(); // 기존 잔고로 둘째 아침 시작
        Open(campaign); // 둘째 아침 이후 새 거래일 개장
        Close(campaign); // 둘째 날 비용 정산
        Require(campaign.LastSettlement.MarketChange == 0 && campaign.LastSettlement.DailyChange == -30000 && !campaign.TryPayInterest(), "이자를 다음 날 다시 반영"); // 전일에 납부한 이자 중복 차감 방지 확인

        var lastEligible = new TradingCampaign(42); // 납부 기한의 마지막 날 검증용 캠페인
        Open(lastEligible); // 첫날 거래 가능 상태 설정
        for (var day = 1; day <= 4; day++) // 납부하지 않고 다섯째 거래일까지 진행
        {
            Close(lastEligible); // 현재 거래일 정산
            lastEligible.TrySleep(); // 취침으로 다음 아침 이동
            Open(lastEligible); // 다음 날 09시 새 시가 적용
        }
        Close(lastEligible); // 납부 기한의 마지막 거래일 정산
        Require(lastEligible.TryPayInterest() && lastEligible.Account.Cash == 4100000, "5거래일 정산의 이자 납부 실패"); // 마지막 정산에서 납부할 수 있는지 확인
    }

    private static void CheckInsufficientCashAndOverdue() // 비용 부족 처리와 납부 기한 확인
    {
        var campaign = new TradingCampaign(42); // 첫 달 비용 검증용 시장
        Open(campaign); // 현금 전액 주문을 위한 첫 개장
        campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 1, 200, confirmed: true); // 현금 전액으로 가온리츠 매수
        for (var day = 1; day <= 5; day++) // 첫 달 이자 납부 가능 다섯 거래일 진행
        {
            Close(campaign); // 생활비와 이자 납부 가능 상태 확인
            Require(campaign.LastSettlement.LivingCostPaid == 0 && campaign.Account.Cash == 0 && campaign.Account.GetShares(1) == 200, "생활비 부족이 잔고나 보유 주식을 변경"); // 현금이 부족할 때 잔고와 수량 보존 확인
            Require(!campaign.TryPayInterest() && !campaign.InterestOverdue, "납부 가능 기간의 부족 처리 또는 연체 표시 오류"); // 이자 차감 실패와 납부 기간 유지 확인
            campaign.TrySleep(); // 다음 날짜까지 진행
            Open(campaign); // 날마다 개장 후 정산 준비
        }
        Require(campaign.TradingDay == 6 && campaign.InterestOverdue && !campaign.TryPayInterest(), "5거래일 이후 미납 판정 실패"); // 미납 기한 경계 확인
    }

    private static void Open(TradingCampaign campaign) // 아침 생활 시간 이후의 개장
    {
        Require(campaign.AdvanceMinutes(120) && campaign.Engine.IsOpen, "07시 기상 이후 장 개장 실패"); // 아침 두 시간 경과 확인
    }

    private static void Close(TradingCampaign campaign) // 틱 제한을 지키며 하루 마감
    {
        for (var tick = 0; tick < MarketEngine.TicksPerSession; tick++) // 거래일의 모든 틱 처리
        {
            campaign.Engine.Advance(2d); // 다음 시장 틱 진행
        }
    }

    private static void Require(bool condition, string message) // 개별 검증 조건 확인
    {
        if (!condition) // 실패한 동작 확인
        {
            throw new InvalidOperationException(message); // 검증 실패 사유 전달
        }
    }

    private sealed class LargeMoveRandom : Random // 제한가 도달과 개장 갭 재현
    {
        private bool useRadius; // 하락 난수의 반지름과 각도 구분
        public bool Falling { get; set; } // 하락 변동 선택

        public override double NextDouble() // 큰 상승 또는 하락 난수 반환
        {
            useRadius = !useRadius; // 반지름과 각도 계산 차례 교대
            return Falling && !useRadius ? 0.5d : 0.999999d; // 큰 반지름과 선택한 방향의 각도
        }
    }
}
