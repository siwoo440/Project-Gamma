using System; // 원본 데이터 검증 오류
using System.IO; // 게임과 함께 배포할 데이터 파일 읽기
using System.Linq; // 종목과 뉴스 원본의 개수·참조 비교
using System.Text.Json; // JSON의 자료형과 원본 키 확인
using ProjectGamma.Market; // 실제 종목 카탈로그와 뉴스 파서

internal static partial class ContentDataChecks // 기획서의 콘텐츠 수와 게임 실행 정의 검증
{
    private static readonly string DataDirectory = Path.Combine(AppContext.BaseDirectory, "Data"); // 게임 소스와 같은 테스트 배포 폴더

    internal static void Run() // 현재 단계에서 실제로 입력 완료된 콘텐츠 검사
    {
        CheckStockAuthoringRows(); // 여섯 종목 원본과 실제 가격 및 해금 규칙 검사
        CheckNewsAuthoringRows(); // 전체 뉴스·루머 내용과 실제 정정 참조 검사
        CheckEventAuthoringRows(); // 시장·연속·생활·선택 이벤트의 ID와 기본 조건 검사
        CheckShopAuthoringRows(); // 장소와 아이템 및 장비의 실제 구매 조건 검사
        Console.WriteLine("종목 6종·뉴스 258건·확인 원문 60건 검증 통과"); // 원문과 확인을 합친 318건의 확인 결과 표시
        Console.WriteLine("일반 이벤트 60건·연속 12종·생활 4종·선택 9건 검증 통과"); // 분류별 원본 행 수와 실행 가능 참조 확인
        Console.WriteLine("외출 장소 4곳·소모품 5종·장비 6종 검증 통과"); // 시트와 게임에 쓰이는 영업시간 및 상품 조건 일치 표시
    }

    private static void CheckStockAuthoringRows() // 시트에서 내보낸 실제 수치와 카탈로그 비교
    {
        using var data = ReadData("stocks.json"); // 여섯 종목의 작성용 JSON 파일 읽기
        var rows = data.RootElement.EnumerateArray().ToArray(); // 시트와 같은 순서로 실제 종목 목록 확보
        Require(rows.Length == StockCatalog.All.Count && rows.Length == 6, "종목 원본의 개수 불일치"); // 정확히 여섯 종목을 조회할 수 있는지 확인
        for (var index = 0; index < rows.Length; index++) // 보유·거래 데이터가 참조하는 고정 목록 순서 비교
        {
            var row = rows[index]; // 내보낸 원본의 종목 한 행
            var stock = StockCatalog.All[index]; // 실제 Unity 게임에 적용되는 고정 종목
            Require(Text(row, "id") == stock.OpeningQuote.Ticker && Text(row, "ticker") == stock.OpeningQuote.Ticker && Text(row, "name") == stock.OpeningQuote.Name && Text(row, "industry") == stock.Industry, "종목 ID·명칭·산업군 불일치"); // 참조에 사용되는 실제 필드 일치 확인
            Require(row.GetProperty("basePrice").GetInt32() == stock.OpeningQuote.Price && row.GetProperty("sigmaDaily").GetDouble() == stock.DailyVolatility && row.GetProperty("eventSensitivity").GetDouble() == stock.EventSensitivity && row.GetProperty("rumorSensitivity").GetDouble() == stock.RumorSensitivity && Text(row, "unlockRank") == stock.UnlockRank.ToString(), "종목 시트와 기준가·변동성·민감도·등급 불일치"); // 시트와 게임에서 동일한 거래 규칙 확인
        }
    }

    private static void CheckNewsAuthoringRows() // 작성 기사 전체와 60건의 확인 원고 연결 검증
    {
        var json = File.ReadAllText(Path.Combine(DataDirectory, "news.json")); // 출시 빌드와 같은 작성 콘텐츠 원본
        using var document = JsonDocument.Parse(json); // 실제 저장된 기사와 확인 제목의 자료형 확인
        var exported = document.RootElement.EnumerateArray().ToArray(); // 시트에서 넘어온 전체 일반 뉴스와 루머
        var warnings = 0; // 파서가 격리한 뉴스 행 개수의 확인값
        var playable = MarketNewsData.Parse(json, "[]", _ => warnings++); // 실제 게임이 받을 수 있는 기사와 대상 확인
        Require(warnings == 0 && playable.Count == 258 && exported.Select(row => Text(row, "id")).Distinct(StringComparer.Ordinal).Count() == 258, "작성 뉴스의 참조 오류 또는 중복 ID"); // 모든 행이 누락 없이 시장 파서에 연결되는지 확인
        var linked = exported.Where(row => row.TryGetProperty("confirmationHeadline", out var title) && title.ValueKind == JsonValueKind.String).ToArray(); // 시트에서 작성한 확인 기사 원문만 선별
        Require(linked.Length == 60 && linked.All(row => !string.IsNullOrWhiteSpace(Text(row, "confirmationBody"))) && linked.Select(row => Text(row, "confirmationHeadline")).Distinct(StringComparer.Ordinal).Count() == 60, "확인 뉴스 60건의 내용 또는 제목 불일치"); // 한 원래 기사에서 한 확인 기사 전체 본문이 제공되는지 확인
    }

    private static JsonDocument ReadData(string file) => JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDirectory, file))); // 배포 JSON 표의 공통 읽기

    private static string Text(JsonElement row, string property) => row.GetProperty(property).GetString(); // 데이터의 문자열 필드 값 추출

    private static void Require(bool condition, string detail) // 데이터 누락과 중복이 있는 테스트를 실패로 표시
    {
        if (!condition) // 작성 데이터와 게임 조회 값의 불일치 확인
        {
            throw new InvalidOperationException(detail); // 해당 콘텐츠 수와 필드의 실패 설명 전달
        }
    }
}
