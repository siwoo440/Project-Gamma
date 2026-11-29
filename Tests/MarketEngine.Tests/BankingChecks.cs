using System; // 시각 검증과 오류 전달
using System.Linq; // 자동이체 안내와 강제 매도 원장 검색
using ProjectGamma.Market; // 게임이 사용하는 은행과 시장 규칙

internal static class BankingChecks // 은행 경로와 이자·원금 정산 검증
{
    internal static void Run() // 은행·인터넷뱅킹·자동이체의 회귀 검사 실행
    {
        CheckBankVisitAndAccounting(); // 실제 방문과 장중 이자·원금 분리 확인
        CheckClosedBankBlocksPayment(); // 폐점 이후의 은행 요청 거절 확인
        CheckInternetBanking(); // D등급 방 안에서의 10분과 입력 검증
        CheckAutomaticTransfer(); // C등급 첫날과 새 달의 자동 수납 확인
        CheckAutomaticFailure(); // 자동이체 실패 안내와 수동 결제 재시도 확인
        CheckForcedSaleAccounting(); // 이자와 강제 체결 비용 분리 확인
        CheckEarlyPayoffAfterInterest(); // 장중 원금 완납 이후 이자 정산 보존 확인
        Console.WriteLine("은행·인터넷뱅킹·자동이체 검증 7개 통과"); // 금융 경로 검증 결과 표시
    }

    private static void CheckBankVisitAndAccounting() // 처음부터 은행 창구를 이용하는 경로 검증
    {
        var campaign = new TradingCampaign(42); // E등급 기본 첫 거래일 개장
        Require(!campaign.TryPayInterest(BankingChannel.Bank) && !campaign.TryPayInterest(BankingChannel.Internet) && !campaign.TryRepayDebt(BankingChannel.Internet, 100000L), "기본 등급이 은행 밖에서 금융 업무 실행"); // 시작 등급의 불법 납부 경로 차단 확인
        Require(campaign.TryStartOuting(OutingPlace.ConvenienceStore) && !campaign.TryPayInterest(BankingChannel.Bank) && campaign.TryReturnFromOuting(), "편의점에서 은행 창구 사용 가능"); // 방문한 장소와 은행 업무의 일치 확인
        Require(campaign.TryStartOuting(OutingPlace.Bank) && campaign.CanPayInterest(BankingChannel.Bank), "은행에 도착한 뒤 이자 납부 제한"); // 실제 은행에 도착한 플레이어 확인
        var arrival = campaign.TimeOfDay; // 은행 창구에서 공통으로 쓰는 시각
        Require(campaign.TryPayInterest(BankingChannel.Bank) && !campaign.TryPayInterest(BankingChannel.Bank), "은행 창구에서 월 이자 중복 납부 또는 정상 납부 실패"); // 같은 고지서 한 번만 수납 확인
        Require(campaign.TryRepayDebt(BankingChannel.Bank, 100000L) && campaign.TimeOfDay == arrival, "은행 창구에서 원금 거절 또는 외출 시간 이중 차감"); // 지불 후 은행 방문 시간이 별도로 늘어나지 않는지 확인
        Require(campaign.TryReturnFromOuting() && campaign.TimeOfDay == TimeSpan.FromHours(12), "은행 방문과 편의점 왕복 시각 불일치"); // 60분과 120분의 정해진 소요 시간 확인
        campaign.AdvanceMinutes(210); // 15시 30분 마감까지 시장 진행
        var settlement = campaign.LastSettlement; // 그날의 생활비와 이자·원금 정산
        Require(settlement.MarketChange == 0L && settlement.InterestPaid == 750000L && settlement.PrincipalPaid == 100000L && settlement.DailyChange == -880000L && settlement.ClosingValue == 4120000L, "장중 이자와 원금이 일일 시장 손익에 중복 포함"); // 고정된 현금과 별도 지출 집계 확인
    }

    private static void CheckClosedBankBlocksPayment() // 늦게 머무르면 실제 폐점에 따라 창구를 잠그는지 검증
    {
        var campaign = new TradingCampaign(77); // 마지막 방문 가능 시각 검증용 거래일
        campaign.AdvanceMinutes(330); // 14시 30분까지 진행
        Require(campaign.TryStartOuting(OutingPlace.Bank), "은행이 용무를 마칠 수 있는 마지막 방문 거절"); // 15시 도착이 가능한 은행 확인
        campaign.AdvanceMinutes(60); // 은행에 머문 상태의 16시 폐점 시각
        Require(!campaign.CanUseBanking(BankingChannel.Bank) && !campaign.TryPayInterest(BankingChannel.Bank) && !campaign.TryRepayDebt(BankingChannel.Bank, 100000L) && campaign.TryReturnFromOuting(), "폐점 후 이자나 원금 지급 허용 또는 귀가 차단"); // 폐점과 무관한 정상 귀가 허용 확인
    }

    private static void CheckInternetBanking() // D등급의 방 안 온라인 금융과 시계 확인
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingRank: StockUnlockRank.D); // 인터넷뱅킹을 사용할 수 있는 초기 계좌
        Require(campaign.TryPayInterest(BankingChannel.Internet) && campaign.TimeOfDay == TimeSpan.FromMinutes(550) && campaign.Engine.TickCount == 1, "D등급 온라인 이자의 장중 10분 미반영"); // 첫 주문 기회 한 틱 경과 확인
        Require(!campaign.TryRepayDebt(BankingChannel.Internet, 99999L) && campaign.TimeOfDay == TimeSpan.FromMinutes(550), "잘못된 상환액도 인터넷뱅킹 시간 소모"); // 금액 검증 실패 시 상태 보존 확인
        Require(campaign.TryRepayDebt(BankingChannel.Internet, 100000L) && campaign.TimeOfDay == TimeSpan.FromMinutes(560), "인터넷 원금 상환의 10분 경과 실패"); // 두 번째 업무의 정확한 시간 확인
        Require(campaign.TryStartOuting(OutingPlace.ConvenienceStore) && !campaign.TryRepayDebt(BankingChannel.Internet, 100000L) && campaign.TryReturnFromOuting(), "인터넷뱅킹을 외출 중에도 허용"); // D등급도 방에서만 인터넷뱅킹 허용 확인
        campaign.AdvanceMinutes(810); // 23시 50분까지 진행
        Require(campaign.TimeOfDay == TimeSpan.FromMinutes(1430) && !campaign.TryRepayDebt(BankingChannel.Internet, 100000L) && campaign.TradingDay == 1, "자정과 겹치는 온라인 상환 처리"); // 다음 날로 거래가 넘어가는 요청 차단 확인
    }

    private static void CheckAutomaticTransfer() // C등급의 월초 자동이체와 비용 정산 검증
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingDebt: 1000000L, startingRank: StockUnlockRank.C); // 첫날부터 자동이체 가능 상태
        Require(campaign.InterestPaid && campaign.TotalInterestPaid == 15000L && campaign.Account.Cash == 4985000L && campaign.Engine.TickCount == 0, "첫 거래일 자동이체 시각 또는 출금 실패"); // 시작 09시와 이자 1회 출금 확인
        Require(!campaign.TryPayInterest(BankingChannel.Internet) && campaign.Engine.TickCount == 0, "이미 낸 자동이체 고지서에 추가 시간이나 지급 발생"); // 수납 완료 후 수동 요청 무효 확인
        campaign.AdvanceMinutes(390); // 첫 거래일 마감 진행
        Require(campaign.LastSettlement.MarketChange == 0L && campaign.LastSettlement.InterestPaid == 15000L && campaign.LastSettlement.DailyChange == -45000L, "월초 자동이체가 일일 정산에 누락 또는 중복"); // 당일 생활비와 자동 이자의 병기 확인
        while (campaign.TradingDay <= TradingCampaign.TradingDaysPerMonth) // 두 번째 달의 첫 개장 직전까지 날짜 순회
        {
            if (campaign.Engine.IsOpen) // 현재 날짜가 열린 경우 확인
            {
                campaign.AdvanceMinutes(390); // 보유 주식 없이 해당 거래일 마감
            }
            Require(campaign.TrySleep(), "테스트 월간 거래일 취침 실패"); // 다음 날짜의 실제 개장 처리
        }
        Require(campaign.TradingDay == 22 && campaign.InterestPaid && campaign.TotalInterestPaid == 30000L && campaign.Engine.TickCount == 0, "새 달 자동이체 누락 또는 월중 중복 납부"); // 22일 09시의 두 번째 고지서 수납 확인
        campaign.AdvanceMinutes(390); // 두 번째 달의 첫 거래일 정산
        Require(campaign.LastSettlement.InterestPaid == 15000L && campaign.LastSettlement.MarketChange == 0L, "다음 달 자동이체가 시장 손익에 이월"); // 각 월의 이자를 실제 결제일에만 반영 확인
    }

    private static void CheckAutomaticFailure() // 현금 부족 자동이체가 자산 처분이나 즉시 연체로 이어지지 않는지 검증
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingCash: 700000L, startingRank: StockUnlockRank.C); // 이자보다 적은 가용 현금의 자동이체 계좌
        Require(campaign.AutoTransferFailedThisMonth && !campaign.InterestPaid && !campaign.InterestOverdue && campaign.TotalInterestPaid == 0L && campaign.Account.Cash == 700000L, "자동이체 실패가 현금 차감 또는 즉시 연체를 일으킴"); // 수동 납부를 시도할 수 있는 고지서 유지 확인
        Require(campaign.RoomMail.Count(mail => mail.Kind == RoomMailKind.AutoTransferFailed) == 1 && campaign.Account.TradeHistory.Count == 0, "자동이체 실패 안내 중복 또는 자산 강제 매도"); // 현금 부족 알림 한 건과 빈 체결 원장 확인
        Require(campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 2, confirmed: true).Error == MarketOrderError.None, "수동 납부 강제 매도에 쓸 보유량 확보 실패"); // 추가 매도로도 부족한 잔고 준비
        Require(!campaign.TryPayInterest(BankingChannel.Internet) && campaign.InterestOverdue && campaign.Account.GetShares(0) == 0 && campaign.TimeOfDay == TimeSpan.FromMinutes(550), "자동 실패 후 수동 강제 매도·연체 규칙 또는 금융 시간 변경"); // 수동 납부 시 예정된 규칙 적용 확인
        Require(campaign.RoomMail.Count(mail => mail.Kind == RoomMailKind.AutoTransferFailed) == 1, "수동 납부 처리로 자동이체 실패 우편 중복"); // 같은 달 자동 시도 한 건 확인
        var invested = new TradingCampaign(new MarketEngine(42), startingCash: 1000000L, startingRank: StockUnlockRank.C); // 초기 납부 후 다음 달까지 주식을 보유할 계좌
        Require(invested.InterestPaid && invested.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 4, confirmed: true).Error == MarketOrderError.None, "월초 자동이체 후 보유 주식 준비 실패"); // 다음 달 자동이체의 강제 매도 여부를 확인할 주식
        while (invested.TradingDay <= TradingCampaign.TradingDaysPerMonth) // 다음 달 첫 거래일의 자동이체까지 진행
        {
            invested.AdvanceMinutes(390); // 새 거래일까지 그날 시세와 생활비 정산
            Require(invested.TrySleep(), "현금 부족 자동이체 검증의 취침 실패"); // 정확한 월 경계 진입 확인
        }
        Require(invested.AutoTransferFailedThisMonth && !invested.InterestOverdue && invested.Account.GetShares(0) == 4 && invested.Account.TradeHistory.Count == 1, "현금 부족 자동이체로 보유 주식 강제 매도 또는 연체 발생"); // 실제 보유 주식과 체결 원장을 보존하는 월초 실패 확인
    }

    private static void CheckForcedSaleAccounting() // 장중 은행의 강제 매도 비용과 실제 체결 시각 검증
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingCash: 800000L); // 보유 주식을 팔면 이자를 충당할 수 있는 계좌
        Require(campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 3, confirmed: true).Error == MarketOrderError.None && campaign.TryStartOuting(OutingPlace.Bank), "은행 납부 전 주식과 방문 준비 실패"); // 소액 부족을 만드는 주식 보유와 출발 확인
        Require(campaign.TryPayInterest(BankingChannel.Bank) && campaign.TryReturnFromOuting(), "장중 강제 매도 이자 납부 실패"); // 남은 현금과 매도 대금의 실제 수납 확인
        Require(campaign.Account.TradeHistory.Any(trade => trade.Kind == MarketTradeKind.ForcedSale && trade.Timestamp.Minute == 570), "장중 강제 매도 거래 종류나 체결 시각 불일치"); // 09시 30분 은행 창구에서의 강제 체결 확인
        campaign.AdvanceMinutes(270); // 장 마감까지 정상 시장 시각 진행
        var settlement = campaign.LastSettlement; // 강제 매도 및 이자가 들어간 일일 정산
        Require(settlement.ForcedSaleLoss > 0L && settlement.InterestPaid == 750000L && settlement.ClosingValue - 800000L == settlement.DailyChange, "강제 매도 손실·이자가 장중 손익에 중복 또는 누락"); // 당일 순변동과 실제 계좌 금액의 일치 확인
    }

    private static void CheckEarlyPayoffAfterInterest() // 장중에 완납한 날의 이자와 원금 분리 검증
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingDebt: 100000L, startingRank: StockUnlockRank.D); // 두 번의 온라인 업무로 전액 완납할 계좌
        Require(campaign.TryPayInterest(BankingChannel.Internet) && campaign.TryRepayDebt(BankingChannel.Internet, 100000L), "인터넷으로 이자와 원금 전부 지급 실패"); // 완료 전에 실행한 두 번의 금융 업무 확인
        var settlement = campaign.LastSettlement; // 완료 시각에 고정된 마지막 정산
        Require(campaign.IsComplete && campaign.TimeOfDay == TimeSpan.FromMinutes(560) && settlement.MarketChange == 0L && settlement.InterestPaid == 1500L && settlement.PrincipalPaid == 100000L && settlement.DailyChange == -101500L, "장중 완납 시각이나 이미 낸 이자 정산 누락"); // 완납 전 소비 시간과 실제 비용 분리 확인
    }

    private static void Require(bool condition, string message) // 검증 전제와 실제 결과 비교
    {
        if (!condition) // 기대와 실제 결과의 차이 확인
        {
            throw new InvalidOperationException(message); // 회귀 검증 실패 이유 전달
        }
    }
}
