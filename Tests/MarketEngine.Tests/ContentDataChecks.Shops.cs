using System; // 장소와 아이템 ID의 표준 비교
using System.Linq; // 원본 행과 실제 게임 카탈로그 대조
using ProjectGamma.Market; // 영업시간과 구매 조건

internal static partial class ContentDataChecks // 장소·아이템·장비 데이터 검사
{
    private static void CheckShopAuthoringRows() // 시트 입력 데이터와 실제 게임 값 검증
    {
        using var locations = ReadData("places.json"); // 실제 영업시간과 행동 내보내기 읽기
        var places = locations.RootElement.EnumerateArray().ToArray(); // 외출 UI에 사용하는 장소 목록
        Require(places.Length == 4 && places.Length == OutingCatalog.Places.Count, "외출 장소 수 불일치"); // 장소가 중복 추가되거나 빠졌는지 확인
        for (var index = 0; index < places.Length; index++) // 작성 순서대로 실제 장소 설정 확인
        {
            var row = places[index]; // 시트의 현재 장소 한 행
            var game = OutingCatalog.Places[index]; // 플레이어가 도착하는 실제 장소
            Require(ComparableCode(Text(row, "id")) == ComparableCode(game.Id.ToString()) && Text(row, "name") == game.Name, "외출 장소 ID 또는 표시 이름 불일치"); // 장소 식별자와 표시 이름 비교
            Require(row.GetProperty("openHour").GetInt32() * 60 == game.OpeningMinute && row.GetProperty("closeHour").GetInt32() * 60 == game.ClosingMinute && row.GetProperty("travelLegMinutes").GetInt32() == OutingCatalog.TravelMinutes && row.GetProperty("stayMinutes").GetInt32() == game.StayMinutes && row.GetProperty("plannedMinutes").GetInt32() == game.PlannedMinutes, "외출 장소 영업시간·체류·왕복 시간 불일치"); // 원본과 실제 일정에 걸리는 시간 일치 확인
        }

        using var items = ReadData("items.json"); // 시트의 소비품과 영구 장비 정의 읽기
        var rows = items.RootElement.EnumerateArray().ToArray(); // 게임 카탈로그에서 실제 구매할 선택 순서
        Require(rows.Length == 11 && rows.Length == ItemCatalog.Items.Count && rows.Count(row => Text(row, "kind") == "EQUIPMENT") == 6, "장비 또는 소모품 데이터 수 불일치"); // 총 11종의 분류별 수량 확인
        for (var index = 0; index < rows.Length; index++) // 상품별 가격·해금·효과·판매 위치 비교
        {
            var row = rows[index]; // Google Sheets에서 출력한 실제 상품 한 행
            var game = ItemCatalog.Items[index]; // 게임의 가격과 판매 장소가 정의된 상품
            var expectedRank = game.Id == GameItem.FactCheck ? "D" : "E"; // 휴대폰의 정보 확인 서비스만 등급 제한 적용
            Require(ComparableCode(Text(row, "id")) == ComparableCode(game.Id.ToString()) && Text(row, "name") == game.Name && row.GetProperty("price").GetInt64() == game.Price && Text(row, "unlockRank") == expectedRank && (Text(row, "kind") == "EQUIPMENT") == game.IsEquipment, "상품 ID·가격·등급·장비 여부 불일치"); // 내보낸 행이 실제 구매하는 상품과 맞는지 확인
            var shops = row.GetProperty("shops").EnumerateArray().Select(shop => ComparableCode(shop.GetString())).ToHashSet(StringComparer.Ordinal); // 시트에 등록한 실제 판매처
            var gameShops = game.Shops.ToString().Split(',').Select(shop => ComparableCode(shop.Trim())); // 게임에서 적용하는 플래그 판매처
            Require(shops.SetEquals(gameShops) && Text(row, "effect") == game.Effect && row.GetProperty("deliveryDelayTradingDays").GetInt32() == (game.IsEquipment ? 1 : 0), "상품 판매처·효과·배송 조건 불일치"); // 실제 판매 동선과 일회용·영구 효과 구분 확인
        }
    }

    private static string ComparableCode(string value) => value.Replace("_", string.Empty, StringComparison.Ordinal).ToUpperInvariant(); // 시트의 영문 대문자 구분 코드와 게임 열거 이름 비교
}
