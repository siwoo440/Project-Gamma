using System; // 시간 비교와 이어하기 실패 예외
using System.IO; // 저장 위치 분리 및 원본 파일 확인
using System.Linq; // 저장과 시장의 동일 바이트 대조
using ProjectGamma.Market; // 실제 캠페인과 저장소 연결

internal static class DemoCampaignChecks // 데모 마감과 본편 인계 회귀 검사
{
    internal static void Run() // 데모 전용 경계를 기존 캠페인과 함께 검증
    {
        CheckCutoffAndContinuation(); // 마감까지의 진행·주문·다음 거래일 비교
        CheckSeparatedHandoff(); // 파일의 읽기 검증과 실제 원본 보존 확인
        CheckInterruptedOuting(); // 마감이 이동을 자른 상태의 정상 복구
        Console.WriteLine("데모 21거래일 마감·본편 인계·외출 경계 검증 3개 통과"); // 실제 검사한 데모 경로 요약
    }

    private static void CheckCutoffAndContinuation() // 같은 시장에서 데모 제한과 원래 본편 전환 대조
    {
        var demo = OpenFinalDay(demoMode: true); // 정상 자금과 쉬움 난이도의 데모 21일 개장
        var full = OpenFinalDay(demoMode: false); // 제한 없는 동일 난이도와 시드의 본편 21일 개장
        Require(!demo.IsDemoLimitReached && demo.Engine.IsOpen && demo.LastTradingDay == 252, "데모의 21일 개장 또는 원래 만기 변경"); // 21번째 거래일도 하루 전부 거래 가능
        full.AdvanceMinutes(390); // 일반 본편 거래일의 분 단위 마감
        demo.AdvanceMinutes(1000); // 자정을 넘길 대기에서 데모 거래 시간을 잘라 저장
        var reservation = demo.Account.PlaceReservedOrder(OrderSide.Buy, 0, 1, out var id); // 마감 파일에 남아 있는 대기 주문을 모사한 검증 자산
        var reference = full.PlaceReservedOrder(OrderSide.Buy, 0, 1, out _); // 같은 주문을 본편 대조군에도 기록
        Require(reservation.Error == MarketOrderError.None && reference.Error == MarketOrderError.None, "마감 인계용 예약 검증 자료 준비 실패"); // 저장 도중 주문이 제거되는지 재현할 실제 준비금 확인
        Require(demo.IsDemoLimitReached && !demo.IsComplete && demo.Result.Outcome == CampaignOutcome.InProgress, "데모 마감이 실제 캠페인 결말로 바뀜"); // 성공·파산·만기를 만들지 않는지 확인
        Require(demo.TradingDay == 21 && demo.LastSettlement.Day == 21 && demo.TimeOfDay == TimeSpan.FromMinutes(MarketEngine.ClosingMinute) && demo.Engine.TickCount == MarketEngine.TicksPerSession, "데모 최종 틱 또는 정산 시점 오류"); // 21일 15시 30분의 실제 정산 완료 확인
        Require(!demo.TrySleep() && !demo.AdvanceMinutes(900) && !demo.CancelReservedOrder(id) && !TryAddHandoffMutation(demo), "데모 마감 이후 진행 또는 상태 변경 허용"); // 수동 취침과 자동 취침 및 보관할 자산 보호
        Require(demo.PlaceReservedOrder(OrderSide.Buy, 0, 1, out _).Error == MarketOrderError.ReservationFinalDay, "데모 마감 이후 새 예약이 접수됨"); // 정상 입력 경로에서 마감 후 주문 차단 확인
        var payload = demo.CaptureSave(); // 데모 모드 표식 없이 기존 저장 형식으로 상태 기록
        var reopened = TradingCampaign.RestoreSave(payload, demoMode: true); // 데모를 종료하고 다시 연 경우의 제한 확인
        var imported = TradingCampaign.RestoreDemoHandoff(payload); // 본편에서 명시적으로 같은 상태 읽기
        Require(reopened.IsDemoLimitReached && !reopened.TrySleep() && !imported.IsDemoLimitReached && imported.Difficulty == CampaignDifficulty.Easy, "다시 연 데모나 본편의 모드 또는 난이도 오류"); // 실행 모드 및 Day 38 난이도 확장 해석 확인
        Require(payload.SequenceEqual(reopened.CaptureSave()) && payload.SequenceEqual(imported.CaptureSave()), "데모 또는 본편으로 불러온 초기 상태가 원본과 다름"); // 시드·원장·월초 ID를 포함한 전체 저장 일치
        Require(imported.LastSettlement.ClosingValue == full.LastSettlement.ClosingValue && imported.Account.Cash == full.Account.Cash && imported.Account.ReservedCash > 0, "인계 중 정산이나 가용 현금 또는 예약 변경"); // 21일 동일 시드의 본편 정산 및 준비금 대조
        Require(imported.TrySleep() && full.TrySleep() && imported.TradingDay == 22 && imported.Month == 2 && imported.Engine.IsOpen && imported.Engine.TickCount == 0, "이어하기에서 정상 월초 개장 실패"); // 본편 22일 09시의 정식 개장과 스냅샷 경계
        Require(imported.Account.ReservedCash == 0 && imported.Account.TradeHistory.Count == 1 && imported.Account.TradeHistory[0].Timestamp.Day == 22, "인계 뒤 예약 주문이 정확히 한 번 체결되지 않음"); // 준비금 반환과 주식 체결 확인
        RequireThrows(() => TradingCampaign.RestoreSave(imported.CaptureSave(), demoMode: true), "22일 본편 파일을 데모에서 불러옴"); // 본편 파일을 데모 슬롯에 둔 경우의 날짜 검증
        imported.AdvanceMinutes(30); // 본편 복원 후 다음 날 실제 추가 가격과 뉴스 진행
        full.AdvanceMinutes(30); // 제한 없는 동일 시드의 다음 시장 대조
        Require(imported.Engine.Quotes.Select(quote => quote.Price).SequenceEqual(full.Engine.Quotes.Select(quote => quote.Price)) && imported.Engine.NewsHistory.SequenceEqual(full.Engine.NewsHistory), "본편의 다음 시세 또는 발행 기사 진행이 달라짐"); // 인계도 원래 규칙과 같은 이후 시장을 생성
    }

    private static void CheckSeparatedHandoff() // 같은 제품 경로에서 인계 원본과 본편 저장 분리
    {
        var root = Path.Combine(AppContext.BaseDirectory, "gamma-demo-" + Guid.NewGuid().ToString("N")); // 현재 검증 출력 안에서만 격리 파일 사용
        var demoPath = GameSaveStore.CampaignDirectory(root, demoMode: true); // 실제 세션과 같은 데모 저장 폴더
        var fullPath = GameSaveStore.CampaignDirectory(root, demoMode: false); // 예전 본편을 유지하는 공통 저장 폴더
        Require(Path.GetFileName(demoPath) == "DemoCampaignSaves" && Path.GetFileName(fullPath) == "CampaignSaves" && demoPath != fullPath, "실제 저장 경로 분리 실패"); // 기존 Windows 프로필의 두 경로 대조
        var demo = new GameSaveStore(demoPath); // 마감 파일을 쓸 실제 데모 저장소
        var full = new GameSaveStore(fullPath); // 원본과 시설을 공유하지 않는 본편 저장소
        var slot = CampaignSaveSlot.DemoHandoff; // 인계용 슬롯의 정확한 파일 식별자
        var path = Path.Combine(demoPath, slot.FileName); // 보존해야 하는 원본 바이트 경로
        var ordinary = new TradingCampaign(42); // 기존 보통 난이도 저장의 초기 상태
        try // 검증 자료는 이번 실행의 고유 폴더에만 생성
        {
            full.Save(CampaignSaveSlot.Automatic, ordinary.CaptureSave()); // 이어하기 전의 실제 본편 자동 저장
            RequireThrows(() => TradingCampaign.RestoreDemoHandoff(ordinary.CaptureSave()), "1일차 파일을 마감 인계로 불러옴"); // 유효 세이브라도 마감 시점이 아니면 거절
            var ending = OpenFinalDay(demoMode: true); // 실제 데모 상태에서 마지막 마감 준비
            ending.AdvanceMinutes(390); // 정상 21거래일 마감
            demo.Save(slot, ending.CaptureSave()); // 기존 버전의 세이브 형식으로 원본 작성
            var before = File.ReadAllBytes(path); // 읽기 전 소스 내용 전체 기록
            var stamp = File.GetLastWriteTimeUtc(path); // 원본 파일의 수정 날짜 확인값
            var first = TradingCampaign.RestoreDemoHandoff(demo.Load(slot).Payload); // 인계 메뉴와 같은 읽기 전용 복원 경로
            Require(!full.Exists(slot) && full.Load(CampaignSaveSlot.Automatic).Payload.SequenceEqual(ordinary.CaptureSave()), "본편 슬롯이 읽기만으로 덮어써짐"); // 기존 본편 자동 저장의 내용 보존
            Require(first.TrySleep(), "인계 파일의 22거래일 시작 실패"); // 복원 후 정상 진행을 재개
            full.Save(CampaignSaveSlot.Manual(1), first.CaptureSave()); // 본편에서 다시 저장할 때만 본편 파일 쓰기
            var returned = TradingCampaign.RestoreDemoHandoff(demo.Load(slot).Payload); // 다시 인계하더라도 원래 마감으로 복귀
            Require(returned.TradingDay == 21 && before.SequenceEqual(File.ReadAllBytes(path)) && File.GetLastWriteTimeUtc(path) == stamp && !File.Exists(path + ".bak"), "데모 원본의 내용 또는 파일 상태 변경"); // 본편 실행과 재저장으로 데모 원본이 갱신되지 않는지 확인
            demo.Save(slot, ending.CaptureSave()); // 기존 저장소 기능으로 유효 백업 확보
            File.WriteAllText(path, "corrupt fixture"); // 각 테스트 폴더의 가상 손상만 생성
            var backup = demo.Load(slot); // 인계 원본 손상 시 기존 세이브 백업 검증
            Require(backup.Recovered && TradingCampaign.RestoreDemoHandoff(backup.Payload).TradingDay == 21 && File.ReadAllText(path) == "corrupt fixture", "백업 인계로 원본을 고치거나 인계에 실패함"); // 유효한 백업에서 읽고 손상된 원본은 보존
        }
        finally // 테스트가 생성한 알려진 파일만 정리
        {
            foreach (var file in new[] { path, path + ".bak", Path.Combine(fullPath, CampaignSaveSlot.Automatic.FileName), Path.Combine(fullPath, CampaignSaveSlot.Manual(1).FileName) }) // 명시적으로 쓴 검증 파일만 접근
            {
                File.Delete(file); // 각 생성 파일의 비재귀 정리
            }
            foreach (var directory in new[] { demoPath, fullPath, root }) // 안쪽 비어 있는 검증 폴더 뒤에 시험 루트 정리
            {
                if (Directory.Exists(directory)) // 실패로 폴더가 만들어지지 않은 경우도 처리
                {
                    Directory.Delete(directory); // 다른 파일이 있으면 멈추는 비재귀 제거
                }
            }
        }
    }

    private static void CheckInterruptedOuting() // 거래 마감으로 잘린 이동의 유효한 위치 보존
    {
        var demo = OpenFinalDay(demoMode: true); // 21일 정상 개장 상태 구성
        demo.AdvanceMinutes(310); // 서점 외출이 가능한 14시 10분
        Require(demo.TryStartOuting(OutingPlace.Bookstore) && demo.IsAwayFromRoom, "마감 직전 외출 준비 실패"); // 실제 도착한 서점에서 장을 마감할 준비
        Require(demo.TryReturnFromOuting() && demo.IsDemoLimitReached && demo.IsAwayFromRoom, "15시 30분에 끝나지 않은 귀가의 원래 장소를 잃음"); // 마감에서 더 흐르지 않고 이미 도착한 장소 보존
        var imported = TradingCampaign.RestoreDemoHandoff(demo.CaptureSave()); // 외출과 마감 시각을 저장 파일에서 함께 읽기
        Require(imported.CurrentOuting?.Place.Id == OutingPlace.Bookstore && !imported.TrySleep() && imported.TryReturnFromOuting() && imported.TrySleep() && imported.TradingDay == 22, "외출 중 인계 뒤 귀가와 취침이 이어지지 않음"); // 남아 있던 저녁 생활 경로를 본편에서 재개
    }

    private static TradingCampaign OpenFinalDay(bool demoMode) // 같은 가격·난이도를 기준으로 21일 개장
    {
        var campaign = new TradingCampaign(new MarketEngine(731, CampaignDifficulty.Easy), startingCash: 65000000L, startingRank: StockUnlockRank.C, demoMode: demoMode); // 충분한 보유 자산으로 실제 주문과 월초 전환 검증
        while (campaign.TradingDay < 21) // 데모 경계 이전의 모든 평일 진행
        {
            Require(campaign.AdvanceMinutes(390) && campaign.TrySleep(), "21일 이전에 제한이 작동함"); // 각 정상 마감과 다음 날 취침 검증
        }
        return campaign; // 마지막 체험일의 거래가 열린 상태
    }

    private static bool TryAddHandoffMutation(TradingCampaign campaign) => campaign.AddGroceries(1) || campaign.TryStartOuting(OutingPlace.Bookstore) || campaign.TryRepayDebt(100000L); // 마감 뒤 기간 외 생활·금융 상태 변경 시도

    private static void RequireThrows(Action action, string message) // 유효하지 않은 저장이 거절되는지 검증
    {
        try // 일반 사용자와 같은 복원 경로 실행
        {
            action(); // 문제 입력이 독립 도메인에서 실패하는지 확인
        }
        catch (InvalidDataException) // 정상적으로 거절한 저장 데이터 처리
        {
            return; // 검증한 거절이 실제로 일어남
        }
        throw new InvalidOperationException(message); // 검증 과정에서 문제 파일이 허용되면 실패
    }

    private static void Require(bool condition, string message) // 상태가 기대와 다르면 검사 중단
    {
        if (!condition) // 확인할 기대 조건 비교
        {
            throw new InvalidOperationException(message); // 재현 가능한 실패 위치 표시
        }
    }
}
