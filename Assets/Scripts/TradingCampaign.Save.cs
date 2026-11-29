using System; // 캠페인 구분자와 복원 범위 검증
using System.IO; // 상태를 한 번에 저장하는 이진 스트림

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class TradingCampaign // 거래일과 모든 생활 진행의 저장·복원
    {
        private const int DifficultyPayloadMarker = -1; // 기본 저장에서 양수인 거래일 영역의 확장 식별자
        private const int EasyRescuePayloadMarker = -2; // 선택적 쉬움 구제금의 저장 끝 확장 식별자

        public Guid SaveRunId { get; private set; } = Guid.NewGuid(); // 새 캠페인마다 분리한 월초 스냅샷 폴더 ID
        public event Action MonthStarted; // 정규 시가와 예약 체결 이후의 월초 스냅샷 알림

        public byte[] CaptureSave() // 자산과 시장 및 생활 상태를 같은 시점에서 기록
        {
            if (Engine.IsUpdating) // 가격 틱의 중간 상태가 들었는지 확인
            {
                throw new InvalidOperationException("시장 반영이 끝난 프레임에서 저장할 수 있습니다."); // 반영 중인 시세와 정산의 혼합 방지
            }
            using var output = new MemoryStream(); // 계산이 완료된 상태의 독립 사본
            using var writer = new BinaryWriter(output); // 필드 순서와 숫자 형식의 고정 기록
            writer.Write(SaveRunId.ToByteArray()); // 수동 저장을 불러와도 같은 월초 스냅샷 ID 사용
            if (Difficulty != CampaignDifficulty.Normal) // 기존 보통 저장의 바이트 배치 유지
            {
                writer.Write(DifficultyPayloadMarker); // 양수 거래일과 구분할 음수 확장 표시
                writer.Write((int)Difficulty); // 복구할 시세 난이도를 시장 데이터보다 앞에 저장
            }
            writer.Write(tradingDayLimit); // 캠페인에서 확정한 마지막 거래일
            Engine.WriteMarketSave(writer); // 처음 시드와 현재까지의 시장 및 데이터 상태 기록
            Account.WriteAccountSave(writer); // 체결 내역과 잔고 및 준비금·보유 수량 기록
            writer.Write(livingMinute); // 장중이 아닌 경우의 행동 시각
            writer.Write(previousClosingValue); // 다음 일일 정산의 평가액 기준
            writer.Write(principalDuringTrading); // 장중에 먼저 납부한 원금
            writer.Write(interestDuringTrading); // 장중에 납부한 현재 달의 이자
            writer.Write(forcedSaleLossDuringTrading); // 장중 강제 매도의 손실 누적
            writer.Write(lowNetAssetsStreak); // 파산 조건을 위해 집계한 연속 저자산 날짜 수
            writer.Write(DebtBalance); // 현재 미상환 원금
            writer.Write(ConsecutiveOverdue); // 연속 이자 미납 횟수
            writer.Write(LivingCostMissedStreak); // 연속 생활비 미납 횟수
            writer.Write(TotalInterestPaid); // 처음부터 납부한 누적 이자
            writer.Write(InterestSurchargeCount); // 당월 납부 금액에 붙는 연체 가산 횟수
            writer.Write(InterestPaid); // 현재 달의 고지서 처리 여부
            writer.Write(interestMissed); // 현재 달의 연체를 한번 기록했는지 상태 보존
            writer.Write(AutoTransferFailedThisMonth); // 앱을 다시 열어도 남는 자동이체 부족 기록
            writer.Write(LateWake); // 강제 기상으로 지연한 시장 시각 안내
            writer.Write((int)Result.Outcome); // 진행 또는 확정한 캠페인 결말
            writer.Write((int)Result.Reason); // 해당 결말의 파산 원인
            WriteSettlement(writer, LastSettlement); // 당일 금액 조정이 반영된 마지막 정산 저장
            WriteRoomSave(writer); // 월초 우편·신문·식사와 현재 외출 기록
            WriteItemsSave(writer); // 장비와 소모품의 재고 및 사용 상태 보존
            if (easyRescueDay != 0) // 구제금 지급 이력이 있는 쉬움 저장에만 기존 버전 확장
            {
                writer.Write(EasyRescuePayloadMarker); // 구제금 지급일 영역의 명시적 구분자
                writer.Write(easyRescueDay); // 중복 입금 방지와 지급일 정산 복원에 필요한 거래일
            }
            writer.Flush(); // 디스크에 전달할 단일 상태 사본의 쓰기 완료
            return output.ToArray(); // 라이브 객체와 분리한 현재 진행 상태 전달
        }

        public static TradingCampaign RestoreSave(byte[] payload) => RestoreSave(payload, demoMode: false); // 본편과 기존 도구의 저장 불러오기 경로

        internal static TradingCampaign RestoreDemoHandoff(byte[] payload) // 데모 마감 파일을 본편 세션으로 검증
        {
            var campaign = RestoreSave(payload); // 같은 페이로드를 본편 규칙의 캠페인으로 복원
            if (!campaign.AtDemoClosing || campaign.IsComplete || campaign.LastTradingDay != TradingDayLimit) // 진행 가능한 데모 마감과 캠페인 만기 확인
            {
                throw new InvalidDataException("본편에서 이어 할 수 있는 21거래일 데모 마감 저장이 아닙니다."); // 종료나 다른 거래일 파일 적용 방지
            }
            return campaign; // 기존 파일을 교체하지 않는 독립 본편 상태
        }

        internal static TradingCampaign RestoreSave(byte[] payload, bool demoMode) // 저장한 데이터를 현재 실행 모드의 캠페인에 읽고 검증
        {
            using var input = new MemoryStream(payload, writable: false); // 기존 라이브 상태를 건드리지 않는 읽기 범위
            using var reader = new BinaryReader(input); // 저장 당시 순서에 맞춘 필드 해석
            var runId = new Guid(reader.ReadBytes(16)); // 이 저장 진행의 월별 스냅샷 구분자
            var firstValue = reader.ReadInt32(); // 기존 거래일 한도 또는 난이도 확장 표시
            var expanded = firstValue == DifficultyPayloadMarker; // 이전 버전과 새 비보통 저장 형식 구분
            var difficulty = expanded ? MarketAccount.ReadEnum<CampaignDifficulty>(reader) : CampaignDifficulty.Normal; // 기존 세이브는 보통으로 복구
            var dayLimit = expanded ? reader.ReadInt32() : firstValue; // 난이도 이후 실제 한도 또는 기존의 같은 슬롯
            var engine = MarketEngine.ReadMarketSave(reader, difficulty); // 원래 시드와 데이터로 가격 및 뉴스 복구
            if (dayLimit < engine.TradingDay || dayLimit > TradingDayLimit || demoMode && engine.TradingDay > DemoTradingDays) // 만기 및 현재 실행 모드의 날짜 범위 확인
            {
                throw new InvalidDataException("저장된 캠페인 만기일이 맞지 않습니다."); // 게임이 지원하지 않는 기간을 가진 저장 파일 거절
            }
            var campaign = new TradingCampaign(engine, dayLimit, demoMode: demoMode); // 복구한 시장에 원래 만기와 현재 실행 모드 연결
            campaign.SaveRunId = runId; // 최초 게임과 같은 월초 스냅샷 열기
            campaign.Account.ReadAccountSave(reader); // 시장 시각에 맞는 이전 거래 원장과 자산 복구
            campaign.ReadCampaignSave(reader); // 경제·생활·종료 상태의 나머지 부분 복구
            if (difficulty == CampaignDifficulty.Easy && input.Length - input.Position == 2 * sizeof(int) && reader.ReadInt32() == EasyRescuePayloadMarker) // 쉬움 저장의 정확한 확장 길이와 구분자 확인
            {
                campaign.ReadEasyRescueDay(reader); // 현재 계좌에 다시 입금하지 않고 지급 이력과 정산 복원
            }
            if (input.Position != input.Length) // 현재 구조에서 해석되지 않은 데이터의 존재 확인
            {
                throw new InvalidDataException("저장 파일 형식에 알 수 없는 진행 정보가 있습니다."); // 다른 버전의 데이터를 무시하고 불러오는 상황 방지
            }
            return campaign; // 모든 검증을 마친 뒤 UI에서 교체할 캠페인 전달
        }

        private void ReadEasyRescueDay(BinaryReader reader) // 쉬움 저장의 1회 구제 지급일 복원
        {
            var day = reader.ReadInt32(); // 장 마감 당시의 구제금 지급 거래일
            if (day <= BankruptcyGraceDays || day > LastSettlement.Day || day >= tradingDayLimit) // 유예 기간 종료와 실제 정산 여부 대조
            {
                throw new InvalidDataException("저장된 구제금 지급일이 맞지 않습니다."); // 잘못된 구제 기록이 들어 있는 저장 거절
            }

            easyRescueDay = day; // 같은 캠페인의 이후 지급 차단
            var closing = LastSettlement; // 저장에 보존한 최근 정산 읽기
            if (closing.Day == day) // 최근 정산이 구제금 지급일인지 확인
            {
                LastSettlement = new DailySettlement(closing.Day, closing.MarketChange, closing.LivingCostPaid, closing.InterestPaid, closing.ClosingValue, closing.ForcedSaleLoss, closing.PrincipalPaid, closing.ItemPurchases, EasyRescueGrant); // 기존 금액을 유지한 채 지급일 내역 표시
            }
        }

        private void ReadCampaignSave(BinaryReader reader) // 남은 시간과 경제 및 결말 상태 복구
        {
            livingMinute = reader.ReadInt32(); // 방과 외출 중에 사용한 마지막 생활 시각 복구
            if (livingMinute < MarketEngine.OpeningMinute || livingMinute >= MidnightMinute) // 표시한 생활 시각이 있는 날짜의 시간 범위 확인
            {
                throw new InvalidDataException("저장된 생활 시각이 맞지 않습니다."); // 잘못된 생활 진행 상태 거절
            }
            previousClosingValue = reader.ReadInt64(); // 다음 정산을 계산할 전일 자산 복구
            principalDuringTrading = reader.ReadInt64(); // 이미 납부하여 당일에 포함할 원금 복구
            interestDuringTrading = reader.ReadInt64(); // 이전에 당일 납부한 이자 복구
            forcedSaleLossDuringTrading = reader.ReadInt64(); // 마감 전 강제 매도 손실 기록 복구
            lowNetAssetsStreak = reader.ReadInt32(); // 연속 순자산 실패 조건의 진행도 복구
            DebtBalance = reader.ReadInt64(); // 실제 남은 채무 원금 복구
            ConsecutiveOverdue = reader.ReadInt32(); // 이미 연체한 월 수 복구
            LivingCostMissedStreak = reader.ReadInt32(); // 생활비를 내지 못한 연속 날짜 복구
            TotalInterestPaid = reader.ReadInt64(); // 게임 시작부터 실제로 납부한 이자 복구
            InterestSurchargeCount = reader.ReadInt32(); // 이번 달에 적용한 연체 가산 횟수 복구
            InterestPaid = reader.ReadBoolean(); // 같은 이자의 재지급을 막는 기존 완납 상태
            interestMissed = reader.ReadBoolean(); // 같은 이자 연체 기록 중복 방지
            AutoTransferFailedThisMonth = reader.ReadBoolean(); // 자동 납부 뒤 발행된 현금 부족 상태
            LateWake = reader.ReadBoolean(); // 현재 거래일의 늦잠 여부 복구
            var outcome = MarketAccount.ReadEnum<CampaignOutcome>(reader); // 진행 또는 이미 확정된 종료 값 조회
            var reason = MarketAccount.ReadEnum<BankruptcyReason>(reader); // 파산 엔딩이 기록한 원인 복구
            LastSettlement = ReadSettlement(reader); // 정산 이후와 도중에 발생한 입출금 값 복구
            ReadRoomSave(reader); // 플레이어의 실제 위치와 열람·식사 상태 복구
            ReadItemsSave(reader); // 보유 재고와 설치 일정 및 현재 효과 복구
            if (outcome != CampaignOutcome.InProgress) // 저장 당시 게임이 이미 끝난 상태인지 확인
            {
                Engine.EndCampaign(); // 원래 차트와 거래 원장만 조회하도록 시장 종료
                Result = new CampaignResult(outcome, reason, TradingDay, NetAssets, DebtBalance, Account.TradeHistory); // 저장 시점의 확정 기록 표시
            }
        }

        private static void WriteSettlement(BinaryWriter writer, DailySettlement value) // 정산 UI에 표시할 금액을 같은 순서로 보존
        {
            writer.Write(value.Day); // 이전에 끝난 거래일 번호
            writer.Write(value.MarketChange); // 별도 비용을 적용하기 전의 시장 손익
            writer.Write(value.LivingCostPaid); // 식사 할인까지 반영한 실제 생활비
            writer.Write(value.InterestPaid); // 이미 지급된 이자
            writer.Write(value.ClosingValue); // 당일 마감과 생활 정산 뒤 평가액
            writer.Write(value.ForcedSaleLoss); // 페널티와 수수료로 잃은 금액
            writer.Write(value.PrincipalPaid); // 해당 거래일의 채무 원금 납부액
            writer.Write(value.ItemPurchases); // 당일에 결제한 아이템 금액
        }

        private static DailySettlement ReadSettlement(BinaryReader reader) => new DailySettlement(reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64()); // 기존 정산 금액과 날짜 재사용
    }
}
