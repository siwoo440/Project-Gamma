using System; // 분위수 순위와 문자열 숫자 형식
using System.IO; // 집계 및 CSV 기록
using System.Linq; // 전략별 종료 분류와 자산 정렬
using System.Runtime.InteropServices; // 재현에 사용한 .NET 버전
using System.Security.Cryptography; // 실제 시행 파일의 SHA-256
using System.Text; // 보고서 출력과 원본 인코딩
using ProjectGamma.Market; // 캠페인의 실제 성공·파산 구분

internal static class SimulationReport // 시행 기록과 전략별 통계 작성
{
    internal static void Write(string directory, BotKind[] kinds, SimulationResult[,] results, string newsHash, string eventsHash, string chainsHash) // 원본과 집계 파일 함께 저장
    {
        Directory.CreateDirectory(directory); // 결과를 저장할 폴더 확보
        var csv = Path.Combine(directory, "runs.csv"); // 개별 거래 시행의 원본 파일 경로
        WriteCsv(csv, results); // 순서가 고정된 시행별 기록 저장
        var csvHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(csv))); // 집계가 참조하는 원본 파일 확인값
        File.WriteAllText(Path.Combine(directory, "summary.md"), BuildSummary(kinds, results, newsHash, eventsHash, chainsHash, csvHash), Encoding.UTF8); // 전략 통계와 재현 환경을 기록
    }

    private static void WriteCsv(string path, SimulationResult[,] results) // 캠페인마다 결산 한 줄 작성
    {
        using var file = new StreamWriter(path, append: false, new UTF8Encoding(false)); // 날짜와 숫자를 포함한 표준 CSV 인코딩
        file.NewLine = "\n"; // 운영체제가 달라도 원본의 줄바꿈 고정
        file.WriteLine("strategy,seed,cleared,outcome,reason,ending_day,net_assets_won,gross_assets_won,debt_won,interest_paid_won,trades,trace"); // 시행 원본 열 이름
        foreach (var item in results) // 정해진 전략 순서와 오름차순 시드로 순회
        {
            file.WriteLine(FormattableString.Invariant($"{item.Kind},{item.Seed},{(Cleared(item) ? 1 : 0)},{item.Outcome},{item.Reason},{item.Day},{item.NetAssets},{GrossAssets(item)},{item.DebtBalance},{item.InterestPaid},{item.TradeCount},{item.Trace:X16}")); // 실제 결과와 가격·계좌 추적값 기록
        }
    }

    private static string BuildSummary(BotKind[] kinds, SimulationResult[,] results, string newsHash, string eventsHash, string chainsHash, string csvHash) // 전략 통계와 지표 차이 계산
    {
        var runCount = results.GetLength(1); // 전략별 실제 캠페인 수
        var firstSeed = results[0, 0].Seed; // 시행에 사용한 첫 시장 시드
        var lastSeed = results[0, runCount - 1].Seed; // 시행에 사용한 마지막 시장 시드
        var runsByStrategy = Enumerable.Range(0, kinds.Length).Select(strategy => GetRuns(results, strategy)).ToArray(); // 전략별로 모은 실제 결산 목록
        var clearCounts = runsByStrategy.Select(runs => runs.Count(Cleared)).ToArray(); // 고신뢰 전략과 모든 뉴스 전략 비교용 횟수
        var gap = 100d * (clearCounts[Array.IndexOf(kinds, BotKind.Reliability)] - clearCounts[Array.IndexOf(kinds, BotKind.NewsFollower)]) / runCount; // 신뢰도에서 뉴스추종을 뺀 클리어율 격차
        var summary = new StringBuilder(); // 캠페인 요약과 자산 분포 문서
        summary.AppendLine("---\n# Day 22 전략별 시뮬레이션 결과\n"); // 집계 문서 제목
        summary.AppendLine(FormattableString.Invariant($"6종 × {runCount:N0}회, 총 {results.Length:N0}회. 공통 시장 시드 `{firstSeed}`부터 `{lastSeed}`까지. 실행 환경 `{RuntimeInformation.FrameworkDescription}`.\n")); // 실제 시행 횟수와 환경
        summary.AppendLine(FormattableString.Invariant($"**신뢰도 봇과 뉴스추종 봇의 클리어율 격차는 {gap:F1}%p입니다.** Day 23 기준인 20%p 이상 {(gap >= 20d ? "충족" : "미달")}입니다.\n")); // 실제 격차와 기획서 기준 먼저 표시
        summary.AppendLine("클리어는 게임의 청산·조기 청산·최고의 투자자 엔딩으로 집계했습니다. 평균 종료일은 전체 시드의 평균이며 평균 클리어 소요일은 성공한 시드만 사용했습니다.\n"); // 결과 구분과 기간 계산 방식
        summary.AppendLine("---\n## 클리어율과 종료일\n"); // 클리어와 실패 분포 제목
        summary.AppendLine("| 전략 | 클리어 | 클리어율 | 파산 | 만기 | 평균 종료일 | 평균 클리어 소요일 | 평균 체결 |\n| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"); // 기간과 결과 비교표의 머리글
        for (var strategy = 0; strategy < kinds.Length; strategy++) // 여섯 전략의 클리어와 실패 통계 계산
        {
            var runs = runsByStrategy[strategy]; // 이 전략에 해당하는 모든 시드 확인
            var clears = runs.Where(Cleared).ToArray(); // 실제 청산에 도달한 시행 목록
            var bankruptcy = runs.Count(item => item.Outcome == CampaignOutcome.Bankruptcy); // 실제 파산 엔딩 횟수
            var maturity = runs.Count(item => item.Outcome == CampaignOutcome.Maturity); // 실제 미상환 만기 횟수
            var clearDays = clears.Length > 0 ? FormattableString.Invariant($"{clears.Average(item => item.Day):F1}일") : "—"; // 성공 표본이 있을 때만 평균 계산
            summary.AppendLine(FormattableString.Invariant($"| {Name(kinds[strategy])} | {clears.Length:N0} | {100d * clears.Length / runCount:F1}% | {bankruptcy:N0} | {maturity:N0} | {runs.Average(item => item.Day):F1}일 | {clearDays} | {runs.Average(item => item.TradeCount):F1} |")); // 전략별 클리어와 평균 기간 출력
        }

        summary.AppendLine("\n---\n## 최종 자산 분포\n"); // 종료 자산의 전략별 분포 제목
        summary.AppendLine("단위는 원입니다. 총자산은 결산 시 보유한 현금과 주식 평가액의 합이며 순자산은 총자산에서 남은 채무를 뺀 금액입니다. 클리어한 시행의 최종 자산은 원금 상환 후 남은 금액입니다. 분위수는 오름차순에서 `ceil(표본 수 × 분위수)`번째 관측값입니다.\n"); // 자산 평가 시점과 분위수 계산 방식
        summary.AppendLine("| 전략 | 자산 | 최솟값 | P5 | P25 | 중앙값(P50) | P75 | P95 | 최댓값 | 평균 |\n| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"); // 자산 분포 비교표 머리글
        for (var strategy = 0; strategy < kinds.Length; strategy++) // 모든 전략의 자산 종류별 분포 기록
        {
            var runs = runsByStrategy[strategy]; // 각 시드의 확정 결산 조회
            AppendDistribution(summary, kinds[strategy], "순자산", runs.Select(item => item.NetAssets)); // 채무를 뺀 자산 분포 출력
            AppendDistribution(summary, kinds[strategy], "총자산", runs.Select(GrossAssets)); // 채무 차감 전 자산 분포 출력
        }

        var allRuns = results.Cast<SimulationResult>().ToArray(); // 원인별 결과에서 모든 전략의 시행 조회
        summary.AppendLine("\n---\n## 파산 원인과 검증 파일\n"); // 파산 원인과 재현 자료 제목
        foreach (var reason in Enum.GetValues<BankruptcyReason>().Where(item => item != BankruptcyReason.None)) // 실제 게임이 정의한 파산 조건 집계
        {
            summary.AppendLine(FormattableString.Invariant($"- {ReasonName(reason)} {allRuns.Count(item => item.Reason == reason):N0}회")); // 각 파산 원인으로 끝난 시행 수 출력
        }
        var bankruptciesByDay = allRuns.Where(item => item.Outcome == CampaignOutcome.Bankruptcy).GroupBy(item => item.Day).OrderBy(group => group.Key).ToArray(); // 실제 파산이 발생한 거래일별 시행 수
        if (bankruptciesByDay.Length > 0) // 파산에 도달한 시행이 있는 경우 기간 비교
        {
            var earliest = bankruptciesByDay[0]; // 실제 파산이 처음 발생한 거래일
            summary.AppendLine(FormattableString.Invariant($"\n파산 {bankruptciesByDay.Sum(group => group.Count()):N0}회 중 {earliest.Count():N0}회가 첫 파산 발생일인 {earliest.Key}거래일에 종료했습니다.")); // 첫 파산 발생일의 집중도 표시
        }
        summary.AppendLine("\n기획서 기준은 [13.9 자동 시뮬레이션 테스트](https://docs.google.com/document/d/1c9o4LCjgKsvbeKf-nKNLps1Z7zcsbfQoEf2LajsvrcY/edit?tab=t.6jtzgn7njvjm)와 [17 개발 로드맵](https://docs.google.com/document/d/1c9o4LCjgKsvbeKf-nKNLps1Z7zcsbfQoEf2LajsvrcY/edit?tab=t.tslgno9yv5mo)을 사용했습니다.\n"); // 실험 지표의 기획서 출처
        summary.AppendLine($"- 개별 시행 결과 `runs.csv` SHA-256 `{csvHash}`"); // 집계 수치가 참조한 실제 CSV 파일
        summary.AppendLine($"- 게임 데이터 `news.json` SHA-256 `{newsHash}`"); // 뉴스 입력 데이터 식별값
        summary.AppendLine($"- 게임 데이터 `events.json` SHA-256 `{eventsHash}`"); // 이벤트 입력 데이터 식별값
        summary.AppendLine($"- 게임 데이터 `event_chains.json` SHA-256 `{chainsHash}`"); // 연속 이벤트 입력 데이터 식별값
        return summary.ToString(); // 최종 집계 문서 반환
    }

    private static SimulationResult[] GetRuns(SimulationResult[,] results, int strategy) => Enumerable.Range(0, results.GetLength(1)).Select(index => results[strategy, index]).ToArray(); // 특정 전략에 속한 모든 시드 결과 추출

    private static void AppendDistribution(StringBuilder summary, BotKind kind, string label, System.Collections.Generic.IEnumerable<long> assets) // 한 전략의 자산 분위수와 평균 출력
    {
        var ordered = assets.OrderBy(amount => amount).ToArray(); // 최솟값과 분위수 조회를 위한 오름차순 정렬
        summary.AppendLine(FormattableString.Invariant($"| {Name(kind)} | {label} | {ordered[0]:N0} | {Quantile(ordered, 0.05m):N0} | {Quantile(ordered, 0.25m):N0} | {Quantile(ordered, 0.50m):N0} | {Quantile(ordered, 0.75m):N0} | {Quantile(ordered, 0.95m):N0} | {ordered[^1]:N0} | {ordered.Average():N0} |")); // 분포의 실제 순위별 자산과 산술 평균
    }

    private static long Quantile(long[] ordered, decimal fraction) => ordered[(int)Math.Ceiling(ordered.Length * fraction) - 1]; // 분위 비율에 해당하는 실제 관측값

    private static long GrossAssets(SimulationResult result) => result.NetAssets + result.DebtBalance; // 캠페인 최종 순자산과 채무로 총자산 복원

    private static bool Cleared(SimulationResult result) => result.Outcome is CampaignOutcome.Repaid or CampaignOutcome.RepaidEarly or CampaignOutcome.TopInvestor; // 실제 원금 전액 상환 엔딩 여부

    private static string Name(BotKind kind) => kind switch // 기획서에 표시한 전략 이름
    {
        BotKind.Idle => "무행동", // 시장가 매매 없음
        BotKind.Random => "무작위", // 개장마다 확률로 주문
        BotKind.BuyAndHold => "매수보유", // 초기 분산 후 보유
        BotKind.NewsFollower => "뉴스추종", // 공개 뉴스에 모두 반응
        BotKind.Reliability => "신뢰도", // 높은 신뢰 출처에만 반응
        BotKind.PerfectInformation => "완전정보", // 발행한 모든 뉴스의 진위 확인
        _ => throw new ArgumentOutOfRangeException(nameof(kind)) // 기획서에 없는 전략 오류
    };

    private static string ReasonName(BankruptcyReason reason) => reason switch // 결과표의 실제 파산 원인 이름
    {
        BankruptcyReason.UnpaidInterest => "이자 연속 미납", // 월 이자 납부 실패 누계
        BankruptcyReason.UnpaidLivingCosts => "생활비 연속 미납", // 매일 생활비 차감 실패 누계
        BankruptcyReason.NegativeNetAssets => "순자산 하한 연속 하회", // 마감 기준 순자산 위험 구간 지속
        _ => throw new ArgumentOutOfRangeException(nameof(reason)) // 파산 원인이 아닌 경우 검증 오류
    };
}
