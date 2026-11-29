using System; // 수치 검증과 집계 수식
using System.Collections.Generic; // 입력 데이터와 실행 순서
using System.IO; // 원본 결과와 요약 경로
using System.Linq; // 실행 결과 분류와 분위수
using System.Runtime.InteropServices; // 재현에 쓸 실행 환경 이름
using System.Security.Cryptography; // 실제 CSV 원본의 확인값
using System.Text; // 표준 CSV와 결과표 기록
using System.Threading; // 완료한 시드 묶음의 진행 출력
using System.Threading.Tasks; // 시드별 독립 캠페인 병렬 실행
using ProjectGamma.Market; // 실제 게임과 같은 난이도와 결산

internal static class DifficultySimulation // 네 난이도의 선택 실행과 실제 결과 집계
{
    private static readonly CampaignDifficulty[] Difficulties = { CampaignDifficulty.Easy, CampaignDifficulty.Normal, CampaignDifficulty.Hard, CampaignDifficulty.Survival }; // 기획서 난이도 표의 순서

    internal static void Run(string directory, BotKind[] kinds, int runCount, int firstSeed, IReadOnlyList<MarketNewsDefinition> definitions, IReadOnlyDictionary<string, MarketEventChain> chains, string newsHash, string eventsHash, string chainsHash) // 같은 시드와 실제 게임으로 난이도 효과 측정
    {
        var results = new SimulationResult[Difficulties.Length, kinds.Length, runCount]; // 난이도·전략·시드의 고정 출력 순서
        var completed = 0; // 처음부터 끝낸 공통 시드 묶음 개수
        Parallel.For(0, runCount, index => // 동일 시드에서 생기는 뉴스 사용 상태를 한 실행 흐름에 제한
        {
            var seed = firstSeed + index; // 모든 난이도와 전략에 같은 시장 시드
            var timeline = new MarketNewsTimeline(seed, definitions, chains); // 가격과 분리한 읽기 전용 날짜별 예정 뉴스 재사용
            for (var mode = 0; mode < Difficulties.Length; mode++) // 같은 시드를 네 난이도로 실제 진행
            {
                for (var strategy = 0; strategy < kinds.Length; strategy++) // 여섯 전략의 독립 가격 난수와 계좌 생성
                {
                    results[mode, strategy, index] = MarketSimulation.Run(kinds[strategy], seed, definitions, chains, Difficulties[mode], timeline); // 현재 룰의 실제 상환·파산·만기 결과
                }
            }
            var count = Interlocked.Increment(ref completed); // 결과를 모두 얻은 시드만 진행에 포함
            if (count % 100 == 0 || count == runCount) // 대규모 실험 동안 시드 완료 진행 표시
            {
                Console.WriteLine($"공통 시드 {count:N0}/{runCount:N0}개 완료"); // 해당 시드의 24개 결과가 끝난 개수
            }
        });
        Directory.CreateDirectory(directory); // 실험 원본과 요약의 별도 출력 위치 준비
        var raw = Path.Combine(directory, "difficulty-runs.csv"); // 모든 실제 시행을 확인할 경로
        WriteRuns(raw, kinds, results); // 순서를 고정한 실행 원본 출력
        var rawHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(raw))); // 요약의 출처를 시험 기록 해시로 연결
        WriteSummary(directory, kinds, results, firstSeed, newsHash, eventsHash, chainsHash, rawHash); // 난이도와 전략의 실측 분포 집계
        Console.WriteLine($"{Difficulties.Length}단계 × {kinds.Length}개 전략 × {runCount:N0}개 시드, 총 {results.Length:N0}회 완료. 결과 폴더 {directory}"); // 진행 규모와 산출물 경로
    }

    private static void WriteRuns(string path, BotKind[] kinds, SimulationResult[,,] results) // 게임의 각 실행 결과를 수정 없이 기록
    {
        using var csv = new StreamWriter(path, append: false, new UTF8Encoding(false)); // 정수와 결과 유형을 그대로 전달하는 표준 CSV
        csv.NewLine = "\n"; // 환경에 따른 개행 차이 제거
        csv.WriteLine("difficulty,strategy,seed,cleared,outcome,reason,ending_day,net_assets_won,gross_assets_won,debt_won,interest_paid_won,trades,trace"); // 각 결과의 시드·난이도·종료와 원화 열
        for (var mode = 0; mode < Difficulties.Length; mode++) // 기획서 순서대로 난이도 표시
        {
            for (var strategy = 0; strategy < kinds.Length; strategy++) // 기존 봇 구분을 유지하여 같은 시드 반복
            {
                foreach (var row in Runs(results, mode, strategy)) // 모두 종료한 난이도·전략의 시드 목록
                {
                    csv.WriteLine(FormattableString.Invariant($"{Difficulties[mode]},{row.Kind},{row.Seed},{(Cleared(row) ? 1 : 0)},{row.Outcome},{row.Reason},{row.Day},{row.NetAssets},{Gross(row)},{row.DebtBalance},{row.InterestPaid},{row.TradeCount},{row.Trace:X16}")); // 실제 결산과 재현 확인값을 한 줄로 기록
                }
            }
        }
    }

    private static void WriteSummary(string directory, BotKind[] kinds, SimulationResult[,,] results, int firstSeed, string newsHash, string eventsHash, string chainsHash, string rawHash) // 난이도별 결과와 세부 전략을 서로 같은 방식으로 집계
    {
        using var csv = new StreamWriter(Path.Combine(directory, "difficulty-summary.csv"), append: false, new UTF8Encoding(false)); // 난이도×전략으로 분석할 수치 표
        csv.NewLine = "\n"; // 원본 결과와 동일한 개행 규칙
        csv.WriteLine("difficulty,strategy,runs,clears,clear_rate,bankruptcy,maturity,average_ending_day,average_clear_day,min_net,p05_net,p25_net,median_net,p75_net,p95_net,max_net,mean_net,min_gross,p05_gross,p25_gross,median_gross,p75_gross,p95_gross,max_gross,mean_gross"); // 결산 상태와 자산 분위수 열
        var report = new StringBuilder(); // 난이도별 목표와 관측값을 읽기 쉬운 표로 기록
        var runCount = results.GetLength(2); // 난이도와 전략마다 끝낸 시드 수
        report.AppendLine("---\n# 37일차 난이도별 자동 시뮬레이션\n"); // 보고서 제목
        report.AppendLine(FormattableString.Invariant($"난이도 4종에서 같은 전략 {kinds.Length}종을 실행했습니다. 각 전략은 시드 {firstSeed}~{(long)firstSeed + runCount - 1}를 공통으로 썼고 전체 {results.Length:N0}회가 종료했습니다. 실행 환경은 {RuntimeInformation.FrameworkDescription}입니다.\n")); // 측정 규모와 재현 조건
        report.AppendLine("기존 시장·뉴스 규칙을 유지하고 시작 현금·채무, 월 이율, 일일 생활비와 종목 변동성 배율을 적용했습니다. 전체 클리어율은 여섯 봇 전략을 같은 비중으로 합산한 값입니다. 기획서 13.8의 목표는 별도 열에 표시했습니다.\n"); // 혼합 집계 조건과 관측 범위 설명
        report.AppendLine("| 난이도 | 시작 현금 | 채무 | 월 이율 | 일일 생활비 | 변동성 배율 | 클리어 | 파산 | 만기 | 13.8 목표 |\n| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"); // 설정과 실제 종료 조건의 표
        var perMode = new List<(string Name, SimulationResult[] Rows)>(); // 본문의 자산 표와 세부 전략 표에 쓸 난이도 묶음
        for (var mode = 0; mode < Difficulties.Length; mode++) // 모든 난이도에 동일한 분석 지표 적용
        {
            var difficulty = Difficulties[mode]; // 난이도 설정과 현재 결과 열
            var settings = CampaignDifficultySettings.For(difficulty); // 보통을 포함한 실제 시장·경제 설정
            var all = Enumerable.Range(0, kinds.Length).SelectMany(strategy => Runs(results, mode, strategy)).ToArray(); // 전략 균등 비중의 해당 난이도 실행 전체
            var cleared = all.Count(Cleared); // 실제 채무 상환으로 끝난 캠페인 횟수
            report.AppendLine(FormattableString.Invariant($"| {settings.Name} | {settings.StartingCash:N0} | {settings.StartingDebt:N0} | {settings.MonthlyInterestRate * 100m:0.0}% | {settings.DailyLivingCost:N0} | {settings.VolatilityMultiplier:0.0}× | {cleared:N0}/{all.Length:N0} ({100d * cleared / all.Length:0.0}%) | {all.Count(row => row.Outcome == CampaignOutcome.Bankruptcy):N0} | {all.Count(row => row.Outcome == CampaignOutcome.Maturity):N0} | {Goal(difficulty)} |")); // 설정과 결과를 함께 기록하여 구분
            perMode.Add((settings.Name, all)); // 다음 자산 표에서 같은 난이도와 결산를 재사용
            WriteSummaryRow(csv, difficulty, "All", all); // 난이도 전체 전략의 합산 수치 출력
            for (var strategy = 0; strategy < kinds.Length; strategy++) // 전략별 편차를 판단할 세부 결과 추가
            {
                WriteSummaryRow(csv, difficulty, kinds[strategy].ToString(), Runs(results, mode, strategy).ToArray()); // 같은 시드 범위의 난이도와 전략 조합
            }
        }
        report.AppendLine("\n---\n## 최종 자산 분포\n"); // 시장과 경제의 난이도별 실측 자산 범위 제목
        report.AppendLine("단위는 원입니다. 총자산은 현금과 보유 주식 평가액의 합이며 순자산은 총자산에서 남은 채무를 뺀 금액입니다. 분위수는 오름차순에서 올림한 관측 순위를 사용했습니다.\n"); // 최종 결산 숫자를 재현할 집계 방식
        report.AppendLine("| 난이도 | 자산 | 최솟값 | P5 | P25 | 중앙값 | P75 | P95 | 최댓값 | 평균 |\n| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"); // 분포 요약 숫자의 순서
        foreach (var (name, rows) in perMode) // 각 난이도에서 채무 전후의 재무 분포 표시
        {
            AppendDistribution(report, name, "순자산", rows.Select(row => row.NetAssets)); // 남은 채무를 포함한 결산 관측값
            AppendDistribution(report, name, "총자산", rows.Select(Gross)); // 경제 자산 자체의 규모 관측값
        }
        report.AppendLine("\n---\n## 재현 자료\n"); // 여러 측정이 같은 입력을 썼는지 확인할 결과의 파일 설명
        report.AppendLine("- `difficulty-summary.csv`에 난이도별 합계와 24개 난이도·전략 조합의 결과를 기록했습니다."); // 전략별 분포의 원화 및 종료 통계를 가리킬 자료
        report.AppendLine($"- `difficulty-runs.csv` SHA-256 `{rawHash}`"); // 실제 원본과 결과 집계의 관계
        report.AppendLine($"- `news.json` SHA-256 `{newsHash}`"); // 실험에서 고정한 뉴스 입력
        report.AppendLine($"- `events.json` SHA-256 `{eventsHash}`"); // 실험에서 고정한 이벤트 입력
        report.AppendLine($"- `event_chains.json` SHA-256 `{chainsHash}`"); // 후속 이벤트 일정의 고정 입력
        File.WriteAllText(Path.Combine(directory, "difficulty-summary.md"), report.ToString(), new UTF8Encoding(false)); // 표와 방법의 읽기용 보고서 저장
    }

    private static void WriteSummaryRow(StreamWriter csv, CampaignDifficulty difficulty, string strategy, SimulationResult[] rows) // 요약 표에 실제 캠페인 결과의 통계 출력
    {
        var wins = rows.Where(Cleared).ToArray(); // 실제로 목표를 달성한 시행의 종료일 목록
        var clearedDay = wins.Length == 0 ? string.Empty : FormattableString.Invariant($"{wins.Average(row => row.Day):0.000}"); // 성공하지 않은 시행에 가상의 클리어 일수를 만들지 않음
        var net = DistributionColumns(rows.Select(row => row.NetAssets)); // 채무 포함 자산 집계
        var gross = DistributionColumns(rows.Select(Gross)); // 이자·생활비 차감 뒤 총자산 집계
        csv.WriteLine(FormattableString.Invariant($"{difficulty},{strategy},{rows.Length},{wins.Length},{100d * wins.Length / rows.Length:0.000},{rows.Count(row => row.Outcome == CampaignOutcome.Bankruptcy)},{rows.Count(row => row.Outcome == CampaignOutcome.Maturity)},{rows.Average(row => row.Day):0.000},{clearedDay},{net},{gross}")); // 가격과 같은 실제 승패 및 분위수 기록
    }

    private static IEnumerable<SimulationResult> Runs(SimulationResult[,,] results, int mode, int strategy) // 특정 난이도와 전략의 공통 시드 결과 순회
    {
        for (var index = 0; index < results.GetLength(2); index++) // 항상 동일한 시드 번호 순으로 읽기
        {
            yield return results[mode, strategy, index]; // 실제 해당 세션의 결과만 반환
        }
    }

    private static string DistributionColumns(IEnumerable<long> assets) // CSV의 최근접 순위 분위수 수치
    {
        var sorted = assets.OrderBy(value => value).ToArray(); // 실제 원화 결과의 오름차순 정렬
        return FormattableString.Invariant($"{sorted[0]},{Quantile(sorted, 0.05m)},{Quantile(sorted, 0.25m)},{Quantile(sorted, 0.50m)},{Quantile(sorted, 0.75m)},{Quantile(sorted, 0.95m)},{sorted[^1]},{sorted.Average():0.00}"); // 0.05부터 0.95까지의 관측값과 평균
    }

    private static void AppendDistribution(StringBuilder report, string name, string type, IEnumerable<long> assets) // 보고서의 한 표 행에 재무 분포 추가
    {
        var sorted = assets.OrderBy(value => value).ToArray(); // 실제 원화 결과의 오름차순 정렬
        report.AppendLine(FormattableString.Invariant($"| {name} | {type} | {sorted[0]:N0} | {Quantile(sorted, 0.05m):N0} | {Quantile(sorted, 0.25m):N0} | {Quantile(sorted, 0.50m):N0} | {Quantile(sorted, 0.75m):N0} | {Quantile(sorted, 0.95m):N0} | {sorted[^1]:N0} | {sorted.Average():N0} |")); // 시드별 자산을 단계별 분위수 단위로 표시
    }

    private static long Quantile(long[] values, decimal level) => values[(int)Math.Ceiling(values.Length * level) - 1]; // 보간 없이 선택한 실제 관측 순위

    private static long Gross(SimulationResult row) => row.NetAssets + row.DebtBalance; // 음수 순자산에서 채무 차감 전 평가액 복구

    private static bool Cleared(SimulationResult row) => row.Outcome is CampaignOutcome.Repaid or CampaignOutcome.RepaidEarly or CampaignOutcome.TopInvestor; // 게임의 실제 상환 결말만 성공 집계

    private static string Goal(CampaignDifficulty difficulty) => difficulty switch // 기획서 13.8의 난이도별 사용자 목표
    {
        CampaignDifficulty.Easy => "80~90%", // 쉬움의 목표 구간
        CampaignDifficulty.Normal => "40~50%", // 기존 보통의 목표 구간
        CampaignDifficulty.Hard => "15~25%", // 어려움의 목표 구간
        CampaignDifficulty.Survival => "5% 미만", // 생존의 목표 상한
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)) // 정의되지 않은 난이도 검사
    };
}
