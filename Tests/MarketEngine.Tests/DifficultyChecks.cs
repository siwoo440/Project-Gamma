using System; // 실패 위치와 가격 난수의 분리
using System.IO; // 기존 저장 파일의 난이도 헤더 확인
using System.Linq; // 같은 시장 시드의 가격 재현 비교
using ProjectGamma.Market; // 4단계 캠페인 모델

internal static class DifficultyChecks // 난이도별 경제·시장·저장 검증
{
    internal static void Run() // 실제 캠페인 모델의 각 난이도 검증
    {
        CheckProfile(CampaignDifficulty.Easy, 8000000L, 40000000L, 1.00m / 100m, 20000L, 0.8d); // 쉬움 난이도 기획 수치
        CheckProfile(CampaignDifficulty.Normal, 5000000L, 50000000L, 1.50m / 100m, 30000L, 1.0d); // 기존 보통 난이도 기획 수치
        CheckProfile(CampaignDifficulty.Hard, 3000000L, 60000000L, 2.00m / 100m, 40000L, 1.2d); // 어려움 난이도 기획 수치
        CheckProfile(CampaignDifficulty.Survival, 2000000L, 70000000L, 2.50m / 100m, 50000L, 1.4d); // 생존 난이도 기획 수치
        CheckNormalPrices(); // 기본 생성 경로와 선택 생성 경로의 완전 일치
        CheckDifficultySaveShape(CampaignDifficulty.Normal); // 버전 1의 기존 보통 난이도 저장 본문
        CheckDifficultySaveShape(CampaignDifficulty.Survival); // 다른 난이도의 명시된 저장 필드와 시세 재현
        Console.WriteLine("난이도 4종의 초기 자금·이자·생활비·시장 변동과 호환 저장 검증 통과"); // 실제 검증 결과
    }

    private static void CheckProfile(CampaignDifficulty difficulty, long cash, long debt, decimal rate, long cost, double sigma) // 초기 경제 조건과 실제 게임 반영 확인
    {
        var engine = new MarketEngine(new Random(42), difficulty: difficulty); // 뉴스 영향과 가격 난수 분리
        var day = new TradingCampaign(engine); // 시장과 같은 난이도를 적용한 시작 계좌
        Require(day.Difficulty == difficulty && day.Account.Cash == cash && day.DebtBalance == debt, $"{difficulty} 초기 자산 불일치"); // 선택한 난이도의 실제 원금과 현금
        Require(day.MonthlyInterest == (long)(debt * rate) && day.BaseLivingCost == cost && engine.DifficultySettings.VolatilityMultiplier == sigma, $"{difficulty} 기획 수치 불일치"); // 계좌 이자와 생활비 및 배율 비교
        Require(day.AddGroceries(1) && day.TryEatMeal() && day.AdvanceMinutes(MarketEngine.ClosingMinute - (int)day.TimeOfDay.TotalMinutes), $"{difficulty} 식사 또는 폐장 처리 실패"); // 기본 생활비에 실제 할인 적용
        Require(day.LastSettlement.LivingCostPaid == cost - TradingCampaign.MealSavings && day.Account.Cash == cash - (cost - TradingCampaign.MealSavings), $"{difficulty} 실제 차감 생활비 불일치"); // 정책 수치와 결제 금액의 일치
        var normal = new MarketEngine(new Random(42)); // 같은 시드의 기본 난이도 시장 실행
        normal.AdvanceGameMinutes(MarketEngine.MinutesPerTick); // 비교할 첫 가격 틱 진행
        if (difficulty != CampaignDifficulty.Normal) // 보통과 다른 난이도는 실제 가격 차이 검증
        {
            Require(normal.Quotes.Select(quote => quote.Price).Where((price, index) => price != engine.GetCandles(index)[0].Close).Any(), $"{difficulty} 실제 가격 변동에 배율이 반영되지 않음"); // 설정값 노출뿐 아니라 실제 시세 변경 확인
        }
    }

    private static void CheckNormalPrices() // 변경하지 않는 보통 난이도의 결산과 변동
    {
        var previousDefault = new TradingCampaign(42); // 기존 공개 기본 생성 경로
        var explicitNormal = new TradingCampaign(42, CampaignDifficulty.Normal); // 명시적으로 보통을 선택한 생성 경로
        Require(previousDefault.AdvanceMinutes(390) && explicitNormal.AdvanceMinutes(390), "보통 난이도의 거래일 진행"); // 한 거래일 재현
        Require(previousDefault.Engine.Quotes.Select(item => item.Price).SequenceEqual(explicitNormal.Engine.Quotes.Select(item => item.Price)) && previousDefault.Account.Cash == explicitNormal.Account.Cash, "보통 난이도의 원본 시세와 자산 유지"); // 새 설정 유무에 따라 다른 시장을 만들지 않도록 보호
    }

    private static void CheckDifficultySaveShape(CampaignDifficulty difficulty) // 저장 시 세부 설정과 이후 가격 복원 검증
    {
        var source = new TradingCampaign(141, difficulty); // 파일 데이터를 포함하여 복구 가능한 게임 생성
        Require(source.AdvanceMinutes(62), "저장 시각 진행"); // 정규 틱 사이의 중간 시각도 기록
        var payload = source.CaptureSave(); // 저장함 봉투와 무관한 실제 게임 진행 본문
        using var input = new MemoryStream(payload, writable: false); // 헤더와 시장 데이터 순서 읽기
        using var bin = new BinaryReader(input); // 기존 가이드의 저장 형식 해석
        Require(bin.ReadBytes(16).Length == 16, "기존 캠페인 구분 슬롯 보존"); // UUID 길이 유지
        var marker = bin.ReadInt32(); // 기존 보통의 마감일 또는 다른 난이도의 구분 필드
        Require(difficulty == CampaignDifficulty.Normal ? marker == TradingCampaign.TradingDayLimit : marker < 0, "보통 저장 또는 확장 난이도의 머리글 규칙"); // 양수 마감일은 이전 게임과 같은 방식으로 저장
        var restored = TradingCampaign.RestoreSave(payload); // 현재 복구 모델이 모든 형식을 처리
        Require(restored.Difficulty == difficulty && source.TimeOfDay == restored.TimeOfDay && source.MonthlyInterest == restored.MonthlyInterest, "선택 난이도와 시계의 저장 복원"); // 다른 경제 규칙을 기본으로 돌리지 않는지 확인
        Require(source.AdvanceMinutes(328) && restored.AdvanceMinutes(328) && source.Engine.Quotes.Select(item => item.Price).SequenceEqual(restored.Engine.Quotes.Select(item => item.Price)), "선택 난이도 저장 뒤 같은 가격 재현"); // 이미 진행한 틱과 이후 난수의 동일성
    }

    private static void Require(bool condition, string message) // 확정 규칙과 재현 검증의 공통 실패 상태
    {
        if (!condition) // 기대하는 코드 흐름과 다를 때 확인
        {
            throw new InvalidOperationException(message); // 해당 난이도와 실패 조건을 출력
        }
    }
}
