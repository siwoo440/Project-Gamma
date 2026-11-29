using System; // 알 수 없는 난이도의 입력 예외

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum CampaignDifficulty // 캠페인 시작에서 고정하는 네 난이도
    {
        Normal = 0, // 기존 씬과 저장의 기본값
        Easy = 1, // 낮은 부채와 변동성으로 시작
        Hard = 2, // 높은 부채와 변동성으로 시작
        Survival = 3 // 가장 높은 지출과 변동성
    }

    public readonly struct CampaignDifficultySettings // 시작과 거래일 정산에 사용하는 난이도 수치
    {
        public string Name { get; } // 게임과 집계에 표시하는 이름
        public long StartingCash { get; } // 처음 사용할 현금
        public long StartingDebt { get; } // 처음 갚아야 할 원금
        public decimal MonthlyInterestRate { get; } // 남은 부채에 적용할 월 이율
        public long DailyLivingCost { get; } // 비할인 일일 생활비
        public double VolatilityMultiplier { get; } // 종목별 기초 수익률 표준편차 배율

        private CampaignDifficultySettings(string name, long startingCash, long startingDebt, decimal monthlyInterestRate, long dailyLivingCost, double volatilityMultiplier) // 기획서의 한 난이도 수치 저장
        {
            Name = name; // 화면에서 쓰는 난이도명
            StartingCash = startingCash; // 시작 자금
            StartingDebt = startingDebt; // 시작 채무
            MonthlyInterestRate = monthlyInterestRate; // 월 이자율
            DailyLivingCost = dailyLivingCost; // 식사 차감 전 생활비
            VolatilityMultiplier = volatilityMultiplier; // 가격 난수 배율
        }

        public static CampaignDifficultySettings For(CampaignDifficulty difficulty) => difficulty switch // 기획서 3.5.9와 3.5.11의 수치
        {
            CampaignDifficulty.Easy => new CampaignDifficultySettings("쉬움", 8000000L, 40000000L, 0.01m, 20000L, 0.8d), // 800만원 현금과 4천만원 채무
            CampaignDifficulty.Normal => new CampaignDifficultySettings("보통", 5000000L, 50000000L, 0.015m, TradingCampaign.DailyLivingCost, 1.0d), // 기존 기본 초기값과 생활비
            CampaignDifficulty.Hard => new CampaignDifficultySettings("어려움", 3000000L, 60000000L, 0.02m, 40000L, 1.2d), // 300만원 현금과 6천만원 채무
            CampaignDifficulty.Survival => new CampaignDifficultySettings("생존", 2000000L, 70000000L, 0.025m, 50000L, 1.4d), // 200만원 현금과 7천만원 채무
            _ => throw new ArgumentOutOfRangeException(nameof(difficulty)) // 복구 또는 새 게임의 범위 검사
        };
    }
}
