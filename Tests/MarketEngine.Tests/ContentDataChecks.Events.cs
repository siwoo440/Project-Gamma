using System; // 고유 ID 및 조건의 순서 비교
using System.IO; // 실제 시장의 데이터 원본 조회
using System.Linq; // 일반과 연속 이벤트 및 선택의 고유 개수 검사
using ProjectGamma.Market; // 시장 파서와 연속 이벤트 연결 규칙

internal static partial class ContentDataChecks // 이벤트 계열의 콘텐츠 원본 검사
{
    private static void CheckEventAuthoringRows() // 모든 작성 원본의 유일성과 연속 이벤트 참조 검증
    {
        var eventJson = File.ReadAllText(Path.Combine(DataDirectory, "events.json")); // 시장 엔진이 읽는 일반과 연속 뉴스 정의
        var chainJson = File.ReadAllText(Path.Combine(DataDirectory, "event_chains.json")); // 앞선 기사와 후속 발표의 관계 원본
        using var chainData = ReadData("event_chains.json"); // 원본의 분기별 ID 직접 참조
        var chains = chainData.RootElement.EnumerateArray().ToArray(); // 일반 시장 이벤트와 분리할 유효한 연속 규칙
        var linkedIds = chains.SelectMany(row => new[] { Text(row, "triggerId"), Text(row, "positiveId"), Text(row, "negativeId") }).ToHashSet(StringComparer.Ordinal); // 12종 체인의 기사를 중복 제거해 분리
        var warnings = 0; // 작성 데이터에서 파서가 제외한 행 수
        var market = MarketNewsData.Parse("[]", eventJson, _ => warnings++); // 게임이 활성 뉴스로 읽은 자료형과 대상 확인
        var chainRules = MarketNewsData.ParseChains(chainJson, market, _ => warnings++); // 실제 게임 날짜의 선행과 후속 검증
        Require(warnings == 0 && market.Count == 96 && chainRules.Count == 12 && linkedIds.Count == 36 && market.Count(item => !linkedIds.Contains(item.Id)) == 60, "일반 60건·연속 12종 데이터 수 또는 파서 오류"); // 예약 분기 36개를 중복 없이 분류
        Require(chains.All(row => row.GetProperty("delayDays").GetInt32() > 0) && linkedIds.All(id => market.Count(item => item.Id == id) == 1), "연속 이벤트 간격 또는 없는 참조 ID"); // 실제로 발행할 수 있는 대상과 날짜 확인
        using var life = ReadData("life_events.json"); // 입력한 생활 이벤트의 원본 카탈로그
        var lifeRows = life.RootElement.EnumerateArray().ToArray(); // 시간·장비 완화의 생활 입력 자료
        Require(lifeRows.Length == 4 && lifeRows.Select(row => Text(row, "id")).Distinct(StringComparer.Ordinal).Count() == 4 && lifeRows.All(row => !string.IsNullOrWhiteSpace(Text(row, "name"))), "생활 이벤트 4종의 ID 또는 명칭 오류"); // 등록한 생활 이벤트의 고유성 확인
        using var choice = ReadData("choice_events.json"); // 작성한 우편·메시지 선택형 카탈로그
        var choiceRows = choice.RootElement.EnumerateArray().ToArray(); // 서사와 경제 행동의 선택 문서 분류
        Require(choiceRows.Length == 9 && choiceRows.Select(row => Text(row, "id")).Distinct(StringComparer.Ordinal).Count() == 9 && choiceRows.All(row => Text(row, "endingBranch") == "none"), "선택형 이벤트 수·ID 또는 엔딩 분기 제한 오류"); // 기존 결말 분기를 유지하는 카탈로그의 값 확인
    }
}
