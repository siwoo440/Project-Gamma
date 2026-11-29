using System.IO; // 방·외출·물품 상태 저장 스트림

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class TradingCampaign // 일상 행동과 소모품 및 장비의 저장
    {
        private void WriteRoomSave(BinaryWriter writer) // 방의 초기화 여부와 외출 중인 진행 상태 기록
        {
            writer.Write(readMailCount); // 누적해서 읽은 우편 건수
            writer.Write(roomMail.Count); // 수신 순서를 보존할 전체 우편 건수
            foreach (var message in roomMail) // 초기 서류와 나중에 도착한 문서 순회
            {
                writer.Write((int)message.Kind); // 알림·계약 및 고지서 분류 기록
                writer.Write(message.ArrivalDay); // 보관된 실제 수신 거래일
                writer.Write(message.DueDay); // 고지서에 적힌 납부 거래일
                writer.Write(message.Amount); // 발송 당시의 고정 이자 또는 원금 금액
            }
            writer.Write(GroceryDays); // 현재 냉장고에서 쓸 수 있는 남은 식사 수
            writer.Write(MealEaten); // 당일 식사 후 할인 적용 여부
            writer.Write(NewspaperRead); // 당일 일반 신문을 읽은 여부
            WriteNewsReference(writer, NewspaperPreview); // 미리 공개된 일반 신문의 기사 위치
            WriteMarketSummary(writer, closingMarketSummary); // 마감 후 다음 날에 공개할 시장 요약
            WriteMarketSummary(writer, PreviousMarketSummary); // 현재 신문에 표시되는 시장 요약
            writer.Write(CurrentOuting.HasValue); // 저장 시 플레이어의 외출 여부
            if (CurrentOuting is OutingPlan outing) // 진행 중인 외출 일정 확인
            {
                writer.Write((int)outing.Place.Id); // 현재 방문 중인 실제 장소
                writer.Write(outing.DepartureMinute); // 장소 영업 종료와 귀가 계산에 사용하는 출발 시각
            }
        }

        private void ReadRoomSave(BinaryReader reader) // 새 캠페인의 기본 문서를 기존 기록으로 교체
        {
            readMailCount = reader.ReadInt32(); // 읽은 우편과 미확인 건수의 기준 복구
            roomMail.Clear(); // 현재 룸이 처음 생성한 기본 문서의 중복 제거
            var mailCount = MarketAccount.ReadCount(reader); // 외출 이전까지 도착한 실제 우편 건수 확인
            if (readMailCount < 0 || readMailCount > mailCount) // 전체 문서보다 큰 열람 기록 확인
            {
                throw new InvalidDataException("저장된 우편 열람 기록이 맞지 않습니다."); // 실제 문서보다 많은 읽기 상태 적용 방지
            }
            for (var index = 0; index < mailCount; index++) // 실제로 받은 문서 발송순으로 복구
            {
                var kind = MarketAccount.ReadEnum<RoomMailKind>(reader); // 게임 버전에 있는 알림 종류 확인
                roomMail.Add(new RoomMail(kind, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt64())); // 기존 수신 일자와 기한 및 금액을 그대로 표시
            }
            GroceryDays = reader.ReadInt32(); // 같은 날의 재고를 초기화하지 않고 복구
            MealEaten = reader.ReadBoolean(); // 생활비 할인을 중복 적용하지 않는 상태 복구
            NewspaperRead = reader.ReadBoolean(); // 신문에 사용한 한 번의 행동 복구
            NewspaperPreview = ReadNewsReference(reader); // 처음 공개한 지정 기사로 돌아가기
            closingMarketSummary = ReadMarketSummary(reader); // 방에서 취침하면 다음 날 보여 줄 정보 복구
            PreviousMarketSummary = ReadMarketSummary(reader); // 현재 신문의 전날 마감 정보 그대로 표시
            if (reader.ReadBoolean()) // 해당 저장을 외출 중에 이용했는지 확인
            {
                var place = MarketAccount.ReadEnum<OutingPlace>(reader); // 현재 장소가 유효한지 확인
                var departure = reader.ReadInt32(); // 원래 외출을 시작한 하루의 시각 복구
                var outing = OutingCatalog.Preview(place, departure); // 왕복 이동과 체류 시간을 실제 규칙으로 재계산
                if (!outing.CanStart || CurrentMinute < outing.ArrivalMinute) // 도착하기 전 저장이나 잘못된 일정 확인
                {
                    throw new InvalidDataException("저장된 외출 장소 또는 일정이 맞지 않습니다."); // 복구할 수 없는 이동 시각 거절
                }
                CurrentOuting = outing; // 똑같은 장소와 남은 체류 시간으로 다시 시작
            }
        }

        private void WriteItemsSave(BinaryWriter writer) // 구매한 물품과 오늘 적용한 효과 항목 기록
        {
            writer.Write(itemAmounts.Length); // 저장 당시 게임의 아이템 카탈로그 수
            foreach (var quantity in itemAmounts) // 장비 배송일·영구 설치·재고 수 순회
            {
                writer.Write(quantity); // 실제 물품 종류에 따른 개수 또는 설치 상태 저장
            }
            writer.Write(checkedNews.Count); // 이미 확인 서비스를 사용한 공개 기사 건수
            foreach (var entry in checkedNews) // 현재 캠페인에서 사실 확인한 기사 순회
            {
                writer.Write(entry.Id); // 확인한 뉴스의 고유한 ID
                writer.Write(entry.Day); // 같은 기사 공개가 반복되지 않게 조회 거래일 포함
                writer.Write(entry.Tick); // 같은 날짜 안에서 구분할 정확한 기사 공개 틱
            }
            writer.Write(researchForecasts.Count); // 아직 기록 중인 각 종목의 전망 수
            foreach (var entry in researchForecasts) // 구매한 전망을 조회할 종목 목록
            {
                writer.Write(entry.Key); // 전망을 선택한 실제 종목 번호 저장
                writer.Write(entry.Value.FirstDay); // 이용할 수 있는 첫 거래일 저장
                writer.Write(entry.Value.LastDay); // 전망과 효과가 끝나는 거래일 저장
                writer.Write(entry.Value.Direction); // 선택한 종목의 상승·보합·하락 방향
            }
            writer.Write(itemPurchasesDuringTrading); // 아직 당일 정산에 잡히기 전의 물품 구입 비용
            writer.Write(deferredInterestNextMonth); // 다음 달까지 유예한 금액
            writer.Write(CoffeePrepared); // 생활 행동에 적용할 커피의 준비 상태
            writer.Write(CoffeeUsedToday); // 당일 하루 한 번 준비 조건에 사용할 기록
            WriteNewsReference(writer, TomorrowPaperHeadline); // 플레이어가 내일을 위해 미리 열람한 기사
            writer.Write(TomorrowTvDirection.HasValue); // TV를 사용해 획득한 시장 단서의 존재 여부
            if (TomorrowTvDirection.HasValue) // 시장 브리핑을 이미 확인한 경우
            {
                writer.Write(TomorrowTvDirection.Value); // 실제로 조회한 시장의 방향 값
            }
            writer.Write(CarriedDeferredInterest); // 이 달 원래 이자에 더해진 전월 금액
        }

        private void ReadItemsSave(BinaryReader reader) // 같은 구매 및 물품 효과를 이전 값으로 교체
        {
            if (reader.ReadInt32() != itemAmounts.Length) // 게임이 사용하는 물품 표가 같은 순서인지 확인
            {
                throw new InvalidDataException("저장 파일의 아이템 수가 맞지 않습니다."); // 아이템 종류가 어긋나는 세이브 거절
            }
            for (var index = 0; index < itemAmounts.Length; index++) // 종류별 소모품과 영구 장비 상태 복구
            {
                itemAmounts[index] = reader.ReadInt32(); // 구매한 재고와 설치 상태를 맞는 위치에 복구
            }
            var checkCount = MarketAccount.ReadCount(reader); // 이전에 서비스를 쓴 기사 수 확인
            for (var index = 0; index < checkCount; index++) // 서비스 사용 기록을 실제 기사 키로 복구
            {
                checkedNews.Add((reader.ReadString(), reader.ReadInt32(), reader.ReadInt32())); // 같은 기사의 서비스 중복 사용 차단
            }
            var researchCount = MarketAccount.ReadCount(reader); // 현재 저장된 종목별 리서치 재고 조회
            for (var index = 0; index < researchCount; index++) // 종목마다 남아 있는 전망 기록 복구
            {
                var stock = reader.ReadInt32(); // 원래 전망 대상의 종목 번호
                researchForecasts.Add(stock, new ItemResearchForecast(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32())); // 유효 날짜와 방향 복원
            }
            itemPurchasesDuringTrading = reader.ReadInt64(); // 폐장 시 다시 계산할 장중 물품 지출 복구
            deferredInterestNextMonth = reader.ReadInt64(); // 아직 납부하지 않은 이월 이자 복구
            CoffeePrepared = reader.ReadBoolean(); // 다음 유효 행동에 사용할 30분 할인 유지
            CoffeeUsedToday = reader.ReadBoolean(); // 같은 날짜에 커피를 다시 준비하는 조작 방지
            TomorrowPaperHeadline = ReadNewsReference(reader); // 고정한 시장의 다음 날 발행 일정에서 기사 조회
            TomorrowTvDirection = reader.ReadBoolean() ? reader.ReadInt32() : (int?)null; // 원래 TV를 시청한 경우에만 방향 복구
            CarriedDeferredInterest = reader.ReadInt64(); // 당월 추가 납부할 남은 월 이자 복구
        }

        private static void WriteNewsReference(BinaryWriter writer, MarketNews? news) // 신문에 공개된 기사 제목의 저장 위치 기록
        {
            writer.Write(news.HasValue); // 이미 읽은 사전 정보가 존재하는지 기록
            if (news is MarketNews item) // 같은 원본을 다시 찾을 수 있는 식별 정보 준비
            {
                writer.Write(item.TradingDay); // 실제 발행될 거래일 저장
                writer.Write(item.Id ?? string.Empty); // 작성 데이터의 기사 ID 저장
                writer.Write(item.PublishedTick); // 실제 발행 시간의 틱 저장
            }
        }

        private MarketNews? ReadNewsReference(BinaryReader reader) => reader.ReadBoolean() ? Engine.FindSavedPreview(reader.ReadInt32(), reader.ReadString(), reader.ReadInt32()) : null; // 현재 또는 다음 날의 같은 예정 기사를 복구

        private static void WriteMarketSummary(BinaryWriter writer, MarketDaySummary summary) // 투자 신문에 표시되는 당시의 종목 합계 저장
        {
            writer.Write(summary.Day); // 시장 요약에 표시한 정산 거래일
            writer.Write(summary.AdvancingStocks); // 시가보다 오른 종목 수
            writer.Write(summary.DecliningStocks); // 시가보다 내린 종목 수
            writer.Write(summary.AverageReturn); // 전일 평균 등락률의 정확한 소수 값
        }

        private static MarketDaySummary ReadMarketSummary(BinaryReader reader) => new MarketDaySummary(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadDecimal()); // 신문에 저장된 시가 대비 시장 등락 복구
    }
}
