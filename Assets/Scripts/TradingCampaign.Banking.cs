using System; // 금융 거래 콜백과 금액 처리

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum BankingChannel // 플레이어가 직접 이용할 수 있는 금융 경로
    {
        Bank, // 외출로 방문하는 실제 은행 창구
        Internet // D등급부터 방에서 쓰는 인터넷뱅킹
    }

    public sealed partial class TradingCampaign // 이자 납부와 원금 상환 경로
    {
        public const int InternetBankingMinutes = 10; // 인터넷뱅킹 업무 한 건의 소요 시간
        private bool processingBanking; // 금융 시간과 계좌 반영 사이의 중복 처리 제한
        private long interestDuringTrading; // 장 마감 전 실제 수납한 이자
        private long forcedSaleLossDuringTrading; // 장 마감 전 강제 매도의 평가액 감소

        public bool InternetBankingUnlocked => Account.Rank >= StockUnlockRank.D; // 인터넷뱅킹 등급 해금 여부
        public bool AutoTransferUnlocked => Account.Rank >= StockUnlockRank.C; // 월초 자동이체 등급 해금 여부
        public bool AutoTransferFailedThisMonth { get; private set; } // 이번 달 자동이체의 현금 부족 여부

        public bool CanUseBanking(BankingChannel channel) => !PlayActionsClosed && (channel switch // 선택한 금융 경로의 위치와 시간 확인
        {
            BankingChannel.Bank => !changingOuting && CurrentOuting is OutingPlan visit && visit.Place.Id == OutingPlace.Bank && visit.Place.IsOpenAt(CurrentMinute), // 은행에 도착한 영업시간 안의 창구 사용
            BankingChannel.Internet => InternetBankingUnlocked && !IsAwayFromRoom && InternetBankingMinutes < MinutesUntilMidnight, // 방에서 자정 전에 끝나는 온라인 업무
            _ => false // 알 수 없는 금융 경로 거절
        });

        public bool CanPayInterest(BankingChannel channel) => CanUseBanking(channel) && InterestPaymentAvailable; // 실제 이용 경로와 당월 납부 조건 결합

        public bool CanRepayDebt(BankingChannel channel, long amount) => CanUseBanking(channel) && CanRepayDebt(amount); // 실제 이용 경로와 원금 금액 조건 결합

        public bool TryPayInterest(BankingChannel channel) => CanPayInterest(channel) && RunBankingTransaction(channel, CollectInterestManually); // 선택한 경로로 이번 달 이자 수납

        public bool TryRepayDebt(BankingChannel channel, long amount) => CanRepayDebt(channel, amount) && RunBankingTransaction(channel, () => TryRepayDebt(amount)); // 선택한 경로로 원금 일부 또는 전액 지급

        private bool RunBankingTransaction(BankingChannel channel, Func<bool> transaction) // 금융 업무 시간과 최종 계좌 처리의 순서 적용
        {
            if (Engine.IsUpdating || processingBanking) // 시장 알림이나 다른 금융 업무 중인지 확인
            {
                return false; // 중복 수납이나 이미 처리 중인 업무 거절
            }
            processingBanking = true; // 시간 경과 중 다시 실행될 금융 업무 제한
            try // 선택한 경로에 필요한 시간과 거래 처리
            {
                if (channel == BankingChannel.Internet) // 방의 인터넷뱅킹에서만 별도 업무 시간 적용
                {
                    var day = TradingDay; // 해당 날짜의 고지서와 잔고 기준 저장
                    if (!AdvanceMinutes(InternetBankingMinutes) || TradingDay != day || IsAwayFromRoom) // 업무 시간 경과와 시작한 날짜 및 위치 확인
                    {
                        return false; // 시간이나 장소가 바뀐 요청 거절
                    }
                }
                return transaction(); // 최종 시각의 계좌와 고지서로 실제 처리
            }
            finally // 경로와 처리 결과에 관계없는 업무 잠금 해제
            {
                processingBanking = false; // 다음 금융 업무 접수 허용
            }
        }

        private void TryAutoTransferMonthlyInterest() // 첫날과 매월 개장 시점의 자동 이자 수납
        {
            AutoTransferFailedThisMonth = false; // 새 달의 현금 부족 여부 초기화
            if (!AutoTransferUnlocked || !InterestPaymentAvailable) // 자동이체 등급과 납부할 당월 이자 확인
            {
                return; // 아직 자동이체를 쓰지 않는 날짜 처리
            }
            var interest = MonthlyInterest; // 이번 달의 자동 납부 금액
            if (Account.TryDebit(interest)) // 보유 현금만으로 전액을 낼 수 있는지 확인
            {
                MarkInterestPaid(interest); // 자동 수납 성공과 같은 날의 지급 기록
                RecordInterestCosts(interest, 0L); // 자동 이자를 거래일 정산에 포함
                return; // 출금이 끝난 고지서의 처리 종료
            }
            AutoTransferFailedThisMonth = true; // 수동 납부 가능한 현금 부족 상태 보존
            roomMail.Add(new RoomMail(RoomMailKind.AutoTransferFailed, TradingDay, InterestDueTradingDay, interest)); // 같은 달에 한 번 배달되는 부족 금액 안내
        }

        private void MarkInterestPaid(long interest) // 수납한 당월 이자의 공통 상태 반영
        {
            InterestPaid = true; // 같은 고지서의 반복 결제 방지
            ConsecutiveOverdue = 0; // 납부 성공으로 연속 연체 횟수 초기화
            TotalInterestPaid += interest; // 캠페인에서 실제로 낸 이자 누계
        }

        private void RecordInterestCosts(long interest, long forcedSaleLoss) // 실제 수납과 강제 매도를 정산에 별도 기록
        {
            if (LastSettlement.Day != TradingDay) // 장 마감 전의 금융 업무 확인
            {
                interestDuringTrading += interest; // 정산 때 차감할 장중 이자 비용 저장
                forcedSaleLossDuringTrading += forcedSaleLoss; // 정산 때 차감할 장중 강제 매도 손실 저장
                return; // 장 마감 전에는 이전 날짜 기록 유지
            }
            var settlement = LastSettlement; // 오늘의 기존 시장 변동과 원금 상환 정보
            previousClosingValue = Account.TotalValue; // 지급 및 강제 체결 이후의 실제 자산
            LastSettlement = new DailySettlement(TradingDay, settlement.MarketChange, settlement.LivingCostPaid, settlement.InterestPaid + interest, previousClosingValue, settlement.ForcedSaleLoss + forcedSaleLoss, settlement.PrincipalPaid, settlement.ItemPurchases, settlement.RescueGrant); // 기존 내역과 오늘의 이자·강제 매도 비용 합산
        }

        private void SettleCurrentTradingDay(long livingCost) // 장 마감 또는 장중 완납 시의 당일 정산 확정
        {
            var value = Account.TotalValue; // 시장과 모든 지출을 반영한 최종 자산
            var marketChange = value - previousClosingValue + principalDuringTrading + interestDuringTrading + forcedSaleLossDuringTrading + livingCost + itemPurchasesDuringTrading; // 비시장 지출을 되돌려 계산한 순수 시장 손익
            LastSettlement = new DailySettlement(TradingDay, marketChange, livingCost, interestDuringTrading, value, forcedSaleLossDuringTrading, principalDuringTrading, itemPurchasesDuringTrading); // 이자·생활비·원금을 분리한 현재 날짜 정산
            itemPurchasesDuringTrading = 0L; // 다음 거래일의 구매 지출 누계 시작
            previousClosingValue = value; // 다음 거래일의 비교 기준
            principalDuringTrading = 0L; // 다음 거래일의 장중 원금 기록 초기화
            interestDuringTrading = 0L; // 다음 거래일의 장중 이자 기록 초기화
            forcedSaleLossDuringTrading = 0L; // 다음 거래일의 강제 매도 손실 기록 초기화
        }
    }
}
