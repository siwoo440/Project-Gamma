using System; // 결과의 최대 수익과 손실 계산
using System.Collections.Generic; // 결산에 사용하는 실제 체결 원장

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum CampaignOutcome // 상환과 실패를 포함한 캠페인 종료 유형
    {
        InProgress, // 게임 플레이 진행 중
        Repaid, // 만기 안에 원금 전액 상환
        RepaidEarly, // 126거래일 안에 원금 전액 상환
        TopInvestor, // 원금 상환 후 순자산 10억 원 이상
        Bankruptcy, // 유예 기간 뒤 파산 조건 충족
        Maturity // 만기 정산에 원금이 남은 엔딩
    }

    public enum BankruptcyReason // 캠페인을 종료시킨 파산 조건
    {
        None, // 파산 조건 없음
        UnpaidInterest, // 이자 3개월 연속 미납
        UnpaidLivingCosts, // 생활비 3거래일 연속 미납
        NegativeNetAssets // 순자산 기준 이하로 3거래일 지속
    }

    public readonly struct CampaignResult // 이후 시세가 바뀌어도 보존되는 최종 결산
    {
        public CampaignOutcome Outcome { get; } // 성공 또는 실패 엔딩 유형
        public BankruptcyReason Reason { get; } // 파산 엔딩의 직접 원인
        public int Day { get; } // 마지막 거래일 또는 상환 소요일
        public long NetAssets { get; } // 원금을 반영한 최종 순자산
        public long DebtBalance { get; } // 결산 시 남아 있는 채무 원금
        public int TradeCount { get; } // 실제 체결 건수
        public long MaximumProfit { get; } // 단일 매도로 실현한 최대 이익
        public long MaximumLoss { get; } // 단일 매도로 실현한 최대 손실

        internal CampaignResult(CampaignOutcome outcome, BankruptcyReason reason, int day, long netAssets, long debtBalance, IReadOnlyList<MarketTrade> trades) // 종료 시점의 계좌 통계 저장
        {
            Outcome = outcome; // 결정된 엔딩 분류 저장
            Reason = reason; // 해당하는 파산 원인 기록
            Day = day; // 종료된 거래일 저장
            NetAssets = netAssets; // 마지막 평가에 사용한 순자산 저장
            DebtBalance = debtBalance; // 상환 뒤 남은 채무 원금 저장
            TradeCount = trades.Count; // 거절·취소를 제외한 실제 체결 수
            var maximumProfit = 0L; // 이익 거래가 없을 때의 기본값
            var maximumLoss = 0L; // 손실 거래가 없을 때의 기본값
            foreach (var trade in trades) // 계좌가 확정한 모든 거래 확인
            {
                maximumProfit = Math.Max(maximumProfit, trade.RealizedProfit); // 최대 양수 실현 이익 조회
                maximumLoss = Math.Min(maximumLoss, trade.RealizedProfit); // 최대 음수 실현 손실 조회
            }
            MaximumProfit = maximumProfit; // 결산에서 고정된 최대 실현 이익
            MaximumLoss = maximumLoss; // 결산에서 고정된 최대 실현 손실
        }
    }
}
