using System; // 저장할 거래일 시간과 시험 구분자
using System.IO; // 실제 세이브 파일과 백업 대조
using System.Linq; // 복구한 뉴스·시세·보유 현황 비교
using ProjectGamma.Market; // 게임이 쓰는 저장 슬롯과 도메인 상태

internal static class GameSaveChecks // 저장·복원의 실제 파일 및 시장 상태 검증
{
    internal static void Run() // 저장 슬롯과 전체 상태 회귀 검증 실행
    {
        CheckItemAndMarketRoundTrip(); // 거래·시간·물품의 복원과 이후 동일 시장 검증
        CheckLimitOrdersRoundTrip(); // 대기 중인 지정가 준비금 보존
        CheckStoreSlotsAndBackup(); // 수동·자동·월초 저장과 파일 손상 복구
        Console.WriteLine("저장·불러오기·월초 슬롯 검증 3개 통과"); // 상태와 파일 동작 검증 수 표시
    }

    private static void CheckItemAndMarketRoundTrip() // 생활로 시장 틱을 이동한 뒤 시드와 자산 복원
    {
        var campaign = new TradingCampaign(42); // 씬에서 쓰는 실제 게임 시드와 원본 뉴스 사용
        Require(campaign.TryReadRoomMail(), "실제 우편 읽기 저장 준비 실패"); // 읽은 우편과 경과 시간을 복구할 자료 준비
        Require(campaign.Account.ExecuteMarketOrder(OrderSide.Buy, 0, 3, confirmed: true).Error == MarketOrderError.None, "거래 원장 저장 준비 실패"); // 평균단가와 보유량에 실제 주문 생성
        Require(campaign.TryStartOuting(OutingPlace.ConvenienceStore) && campaign.TryBuyItem(GameItem.Groceries) && campaign.TryReturnFromOuting(), "저장할 실제 아이템과 식료품 준비 실패"); // 장중 구매 지출과 소모품으로 세이브 준비
        Require(campaign.TryEatMeal() && campaign.TryReadNewspaper(), "저장할 식사·신문 상태 준비 실패"); // 당일 행동의 완료와 다음 기사 미리보기 설정
        campaign.AdvanceRealTime(0.6d); // 시장 틱 사이의 프레임 시각을 저장 상태에 포함
        var restored = TradingCampaign.RestoreSave(campaign.CaptureSave()); // 실제 전체 캠페인 데이터로 새 세션을 복구
        Require(campaign.SaveRunId == restored.SaveRunId && restored.TradingDay == campaign.TradingDay && restored.TimeOfDay == campaign.TimeOfDay && restored.Engine.TickCount == campaign.Engine.TickCount, "캠페인 ID·시장 틱·공통 시각 복원 불일치"); // 월초 스냅샷과 시계 재연결 확인
        Require(restored.Account.TotalValue == campaign.Account.TotalValue && restored.Account.Cash == campaign.Account.Cash && restored.Account.GetPosition(0).CostBasis == campaign.Account.GetPosition(0).CostBasis && restored.Account.TradeHistory.Count == 1, "실제 잔고와 보유 원가 또는 체결 내역 복원 실패"); // 거래를 재실행하지 않은 정확한 회계 복원 확인
        Require(restored.UnreadMailCount == 0 && restored.GroceryDays == 6 && restored.MealEaten && restored.NewspaperRead && restored.NewspaperPreview.Equals(campaign.NewspaperPreview), "우편·식사·신문의 실제 진행 상태 복원 실패"); // 이미 쓴 시간과 소모품의 중복 사용 방지 검증
        campaign.AdvanceRealTime(1.4d); // 앞서 저장한 0.6초에서 이어지는 실제 틱
        restored.AdvanceRealTime(1.4d); // 불러온 시장에서도 같은 다음 틱 진행
        Require(campaign.Engine.Quotes.Select(quote => quote.Price).SequenceEqual(restored.Engine.Quotes.Select(quote => quote.Price)) && campaign.Engine.NewsHistory.SequenceEqual(restored.Engine.NewsHistory), "불러온 뒤 같은 시드에서 다음 틱 또는 발행 기사 변경"); // 같은 시장의 시세와 전체 아카이브 대조
        campaign.AdvanceMinutes(390); // 저장하지 않고 진행한 게임의 실제 당일 마감
        restored.AdvanceMinutes(390); // 이전 시점부터 복원해 마감을 진행한 게임
        Require(restored.LastSettlement.ItemPurchases == 100000L && restored.LastSettlement.LivingCostPaid == 25000L && restored.LastSettlement.ClosingValue == campaign.LastSettlement.ClosingValue && restored.LastSettlement.DailyChange == campaign.LastSettlement.DailyChange, "장중 저장 후 생활비·구입비·정산 자산 불일치"); // 구매와 식사의 누락 및 이중 차감 방지
    }

    private static void CheckLimitOrdersRoundTrip() // 한 번 지급한 준비금을 두 번 차감하지 않는지 검증
    {
        var campaign = new TradingCampaign(new MarketEngine(42), startingCash: 800000000L); // 실제 공시 수익으로 D등급을 여는 검증용 계좌
        var account = campaign.Account; // 지정가와 보유 수량을 사용할 계좌
        Require(account.ExecuteMarketOrder(OrderSide.Buy, 0, 15000, confirmed: true).Error == MarketOrderError.None, "지정가 검증용 초기 매수 실패"); // 실제 거래에 필요한 보유량 확보
        campaign.AdvanceMinutes(40); // 첫 거래일의 공급 계약 공시 충격 반영
        Require(account.ExecuteMarketOrder(OrderSide.Sell, 0, 15000, confirmed: true).Error == MarketOrderError.None && account.CanPlaceLimitOrders, "검증 시장에서 실제 D등급 해금 실패"); // 지정가 접근 권한을 실제 수익으로 얻는지 확인
        var price = campaign.Engine.Quotes[0].Price - 100; // 접수 즉시 체결하지 않을 보유 지정가
        Require(campaign.PlaceLimitOrder(OrderSide.Buy, 0, 2, price, out var id).Error == MarketOrderError.None && account.LimitOrders.Count == 1, "저장할 지정가 대기 주문 접수 실패"); // 아직 가격에 닿지 않은 실제 주문 준비
        var restored = TradingCampaign.RestoreSave(campaign.CaptureSave()); // 진행과 미체결 주문의 실제 저장 후 복원
        Require(restored.Account.LimitOrders.Single().Id == id && restored.Account.LimitOrders.Single().LimitPrice == price && restored.Account.ReservedCash == account.ReservedCash && restored.Account.Cash == account.Cash, "지정가 주문의 가격·준비금·가용 잔고 복원 불일치"); // 같은 주문을 이중 접수하지 않는지 확인
        Require(restored.CancelReservedOrder(id) && restored.Account.ReservedCash == 0 && restored.Account.Cash == account.Cash + account.ReservedCash, "복구한 대기 주문 취소의 준비금 반환 불일치"); // 불러온 주문의 실제 취소 경로와 정확한 반환 검증
    }

    private static void CheckStoreSlotsAndBackup() // 기록한 파일의 버전과 복구 경로를 실제 파일에서 검사
    {
        var directory = Path.Combine(Path.GetTempPath(), $"gamma-saves-{Guid.NewGuid():N}"); // 이 검증만 사용하는 별도의 저장 폴더
        var store = new GameSaveStore(directory); // 실제 게임이 쓰는 원자적 저장 저장소
        var manual = CampaignSaveSlot.Manual(1); // 빠른 저장과 공유하는 첫 수동 슬롯
        var month = CampaignSaveSlot.MonthStart(1); // 같은 캠페인의 첫 월초 별도 슬롯
        try // 검증 후 테스트에서 만든 파일만 정리
        {
            var campaign = new TradingCampaign(42); // 출시 씬과 같은 새 캠페인 소스
            var first = campaign.CaptureSave(); // 첫 개장 시점의 정상 본문
            store.Save(manual, first); // 첫 수동 저장의 유효한 원본 작성
            store.Save(month, first, firstOnly: true); // 이후 돌아와도 유지할 최초 월초 파일 생성
            campaign.AdvanceMinutes(50); // 두 번째 수동 저장에서 바뀔 캠페인 시각
            var second = campaign.CaptureSave(); // 먼저 저장한 진행과 구별되는 상태
            store.Save(manual, second); // 새 파일로 교체하면서 첫 번째를 백업에 저장
            store.Save(month, second, firstOnly: true); // 월초 슬롯 중복 생성 시도
            store.Save(CampaignSaveSlot.Automatic, second); // 같은 프로젝트 설치의 자동 기록 저장
            Require(store.Load(manual).Payload.SequenceEqual(second) && store.Load(month).Payload.SequenceEqual(first) && !store.Exists(CampaignSaveSlot.Manual(2)), "수동·자동·월초 슬롯의 파일 또는 최초 보존 정책 오류"); // 각 이름과 최초 스냅샷 저장 확인
            File.WriteAllBytes(Path.Combine(directory, manual.FileName), new byte[] { 1, 2, 3 }); // 최신 저장이 파일 손상으로 잘린 상황 재현
            var recovered = store.Load(manual); // 실제 무결성 검사에서 이전 세이브로 복구
            Require(recovered.Recovered && recovered.Payload.SequenceEqual(first) && TradingCampaign.RestoreSave(recovered.Payload).TradingDay == 1, "손상된 최신 파일에서 별도 백업 복구 실패"); // 백업이 실제 캠페인까지 열리는지 확인
            Require(store.Load(CampaignSaveSlot.Automatic).Payload.SequenceEqual(second), "다른 무엇을 복구하며 자동 슬롯이 바뀜"); // 잘못된 수동 파일이 자동 파일에 영향을 주지 않는지 확인
        }
        finally // 이번 테스트가 만든 고유 폴더의 파일만 회수
        {
            foreach (var path in Directory.EnumerateFiles(directory)) // 저장 시험의 결과와 백업 파일 순회
            {
                File.Delete(path); // 현재 시험에 사용한 정확한 파일 제거
            }
            Directory.Delete(directory); // 쓰기가 끝난 빈 임시 저장 폴더 제거
        }
    }

    private static void Require(bool condition, string message) // 저장 기록과 복원의 정확한 차이를 실패로 전달
    {
        if (!condition) // 상태 또는 기존 동작의 변경 확인
        {
            throw new InvalidOperationException(message); // 틀린 저장 시나리오와 값 출력
        }
    }
}
