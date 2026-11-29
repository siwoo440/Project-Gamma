using System; // 콘솔 출력과 실행 결과 코드
using System.Globalization; // 지역 설정과 무관한 정수 입력
using System.IO; // 배포 뉴스 데이터 읽기와 보고서 경로
using System.Security.Cryptography; // 결과 재현에 필요한 데이터 SHA-256
using System.Threading.Tasks; // 시드별 캠페인 병렬 처리
using ProjectGamma.Market; // 실제 게임의 뉴스 데이터 해석

internal static class Program // 헤드리스 실행기 진입점
{
    private static int Main(string[] args) // 재현 검증 또는 전략별 시뮬레이션 실행
    {
        try // 입력과 캠페인 실행 오류의 종료 상태 전달
        {
            return Run(args); // 명령행 입력을 결과 코드로 변환
        }
        catch (Exception error) // 집계 파일의 기초가 되는 실행 실패 확인
        {
            Console.Error.WriteLine(error); // 디버깅에 필요한 구체적인 실패 위치 표시
            return 1; // 일반 실행 실패 종료 코드
        }
    }

    private static int Run(string[] args) // 파일 입력과 전략별 반복 캠페인 시작
    {
        var verify = args.Length == 1 && args[0] == "--verify"; // 자동 재현 검사를 실행할 옵션
        var compareDifficulties = args.Length > 0 && args[0] == "--difficulties"; // 네 난이도에서 같은 전략과 시드 사용
        var auditMarket = args.Length > 0 && args[0] == "--audit-market"; // 캠페인 종료와 독립된 전체 시장 검증 옵션
        var offset = compareDifficulties || auditMarket ? 1 : 0; // 기존 전략 실행 인자 순서 유지
        var runCount = 0; // 전략마다 시행할 횟수
        var firstSeed = 0; // 모든 전략이 공유할 첫 시장 시드
        if (!verify && (args.Length != offset + 3 // 검증 옵션 또는 시행 인자 세 개 확인
            || !int.TryParse(args[offset], NumberStyles.Integer, CultureInfo.InvariantCulture, out runCount) || runCount < 1 // 양수 반복 횟수 검증
            || !int.TryParse(args[offset + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out firstSeed) // 정수형 최초 시장 시드 검증
            || (long)firstSeed + runCount - 1 > int.MaxValue)) // 마지막 시드에서 정수 범위 초과 검사
        {
            Console.Error.WriteLine("사용법  GammaSimulation --verify  또는  GammaSimulation [--difficulties | --audit-market] <횟수> <첫 시드> <출력 폴더>"); // 올바른 명령 형식 안내
            return 2; // 명령 인자 오류 종료 코드
        }

        var dataDirectory = Path.Combine(AppContext.BaseDirectory, "Data"); // 빌드 출력의 실제 게임 데이터 사본
        var newsPath = Path.Combine(dataDirectory, "news.json"); // 뉴스 정의 파일 위치
        var eventsPath = Path.Combine(dataDirectory, "events.json"); // 이벤트 정의 파일 위치
        var chainsPath = Path.Combine(dataDirectory, "event_chains.json"); // 배포 선택 항목인 연속 이벤트 파일 위치
        var news = ReadInput(newsPath); // 집계에 사용할 뉴스 내용과 확인값 확보
        var events = ReadInput(eventsPath); // 집계에 사용할 이벤트 내용과 확인값 확보
        var chainData = File.Exists(chainsPath) ? ReadInput(chainsPath) : (Content: null, Hash: "미포함"); // 설치된 연속 이벤트 내용과 확인값 확보
        var definitions = MarketNewsData.Parse(news.Content, events.Content, RejectWarnings); // 같은 게임 파서로 두 파일을 한 번만 읽기
        var chains = chainData.Content == null ? null : MarketNewsData.ParseChains(chainData.Content, definitions, RejectWarnings); // 같은 게임 파서로 연속 이벤트 데이터 해석
        if (verify) // 검증 전용 실행 확인
        {
            SimulationChecks.Run(definitions, chains); // 여섯 전략의 같은 시드 재현 및 필터 검증
            return 0; // 검증 성공 종료 코드
        }

        var directory = Path.GetFullPath(args[offset + 2]); // 결과 폴더의 명시적인 절대 경로
        if (auditMarket) // 시세만 끝까지 직접 실행할 독립 진입점 확인
        {
            MarketAudit.Run(directory, runCount, firstSeed, definitions, chains, news.Hash, events.Hash, chainData.Hash); // 실제 시세, 공개 비율과 일정 검증 자료 저장
            return 0; // 시장 검증 자료 작성 성공
        }
        var kinds = Enum.GetValues<BotKind>(); // 보고서에 사용할 기획서 순서
        if (compareDifficulties) // 기존 실험은 같은 출력 규칙을 유지
        {
            DifficultySimulation.Run(directory, kinds, runCount, firstSeed, definitions, chains, news.Hash, events.Hash, chainData.Hash); // 네 난이도의 별도 결산 결과 생성
            return 0; // 비교 실행 결과 코드
        }
        var results = new SimulationResult[kinds.Length, runCount]; // 전략과 시드 순서를 유지하는 결과 슬롯
        Parallel.For(0, runCount, index => // 서로 독립인 시장 시드별로 실행
        {
            var seed = firstSeed + index; // 해당 시행의 공통 시장 시드
            for (var strategy = 0; strategy < kinds.Length; strategy++) // 각 전략을 동일한 시장 시드로 실행
            {
                results[strategy, index] = MarketSimulation.Run(kinds[strategy], seed, definitions, chains); // 서로 독립적인 캠페인 결산 기록
            }
        });
        SimulationReport.Write(directory, kinds, results, news.Hash, events.Hash, chainData.Hash); // 시행별 원본과 전략별 집계 저장
        Console.WriteLine($"봇 {kinds.Length}종 × {runCount:N0}회 완료. 결과 폴더 {directory}"); // 기록한 시행 규모와 저장 위치 표시
        return 0; // 집계 성공 종료 코드
    }

    private static void RejectWarnings(string message) => throw new InvalidDataException(message); // 일부 게임 데이터가 빠진 상태로 집계 방지

    private static (string Content, string Hash) ReadInput(string path) // 실제 사용한 게임 데이터와 SHA-256 확보
    {
        var bytes = File.ReadAllBytes(path); // 실행 전에 고정할 입력 파일 전체 내용
        using var stream = new MemoryStream(bytes); // 파일을 한 번만 읽어 내용과 해시의 일치 유지
        using var reader = new StreamReader(stream); // 게임 파일과 같은 문자 인코딩 인식
        return (reader.ReadToEnd(), Convert.ToHexString(SHA256.HashData(bytes))); // 읽은 내용과 같은 바이트의 확인값 반환
    }
}
