using System; // 캠페인 교체 알림과 예상한 파일 오류 검증
using System.IO; // 자동·수동·월초 파일 경로 처리
using UnityEngine; // 앱마다 유지되는 개인 저장 위치와 프레임 시각

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketSession // 실제 저장 슬롯과 캠페인 교체 수명 주기
    {
        internal const int ManualSaveSlots = 3; // 게임에서 선택할 수 있는 수동 저장 슬롯 수
        internal const int MonthSaveSlots = 12; // 한 캠페인에 보관할 월초 스냅샷 수
        private GameSaveStore commonSaveStore; // 같은 설치에서 공유하는 자동 및 수동 저장소
        private GameSaveStore monthSaveStore; // 현재 캠페인의 식별자로 제한된 월초 저장소
        private GameSaveStore demoHandoffStore; // 본편에서 데모 원본을 읽는 전용 저장소
        private bool demoHandoffSaved; // 현재 데모 진행의 마감 인계 기록 성공 여부
        private int observedSaveDay; // 자동 저장 여부를 판별할 직전 거래일
        private int observedSettlementDay; // 장 마감 직후 자동 저장 기준일
        private bool saveMenuPaused; // 저장 메뉴가 시장 시간을 가리고 있는 상태

        internal event Action<TradingCampaign> CampaignReplaced; // 복원한 캠페인과 화면 관찰자를 다시 연결하는 알림
        internal string SaveMessage { get; private set; } = string.Empty; // 저장 작업과 복구 안내의 화면 문구

#if GAMMA_DEMO // 데모 플레이어를 만들 때만 전달하는 컴파일 구분
        internal static bool IsDemoBuild => true; // 데모 실행 파일에서만 체험 제한
#else // 에디터와 기존 개발 및 본편 실행
        internal static bool IsDemoBuild => false; // 기존과 같은 전체 기간의 진행
#endif // 플레이어별 실행 규칙 선택 완료

        private static string SaveRoot => GameSaveStore.CampaignDirectory(ProfileRoot(), IsDemoBuild); // 같은 제품의 실행 종류별 저장 폴더
        private GameSaveStore CommonSaveStore => commonSaveStore ??= new GameSaveStore(SaveRoot); // 자동과 세 수동 위치의 공통 파일 접근
        private GameSaveStore DemoHandoffStore => demoHandoffStore ??= new GameSaveStore(GameSaveStore.CampaignDirectory(ProfileRoot(), demoMode: true)); // 본편에서 사용할 같은 프로필의 데모 원본 위치
        internal bool HasDemoHandoff => !IsDemoBuild && DemoHandoffStore.Exists(CampaignSaveSlot.DemoHandoff); // 본편 저장 메뉴에서만 데모 이어하기 표시
        internal bool DemoHandoffSaved => demoHandoffSaved; // 데모 마감 화면에 보여 줄 실제 저장 결과

        private static string ProfileRoot() // 신규 배포본의 독립 프로필 검증 경로 선택
        {
            var location = Environment.GetEnvironmentVariable("PROJECT_GAMMA_PROFILE_ROOT"); // 실제 시작 프로세스에 지정할 격리 프로필
            return !string.IsNullOrWhiteSpace(location) && Path.IsPathRooted(location) ? Path.GetFullPath(location) : Application.persistentDataPath; // 정상 실행은 기존 Unity의 사용자 저장 위치 사용
        }

        internal bool HasSave(CampaignSaveSlot slot) => CommonSaveStore.Exists(slot); // 버튼에 표시할 공통 슬롯 존재 여부

        internal bool HasMonthSave(int month) => IsCurrentRunMonth(month) && monthSaveStore.Exists(CampaignSaveSlot.MonthStart(month)); // 현재 진행에서 볼 수 있는 월초 저장 여부

        internal bool TrySave(CampaignSaveSlot slot) => WriteSave(CommonSaveStore, slot, reportSuccess: true); // 수동이나 빠른 저장 요청 처리

        internal bool TryLoad(CampaignSaveSlot slot) => RestoreFrom(CommonSaveStore, slot); // 자동 또는 수동 진행 불러오기

        internal bool TryContinueDemo() => !IsDemoBuild && RestoreFrom(DemoHandoffStore, CampaignSaveSlot.DemoHandoff, demoHandoff: true); // 본편에서 검증한 데모 진행만 명시적으로 불러오기

        internal void SaveDemoHandoff() // 실제 데모 마감의 별도 파일 저장과 재시도
        {
            if (Campaign.IsDemoLimitReached && !demoHandoffSaved) // 현재 정산에 대한 첫 기록 또는 실패 뒤 다시 쓰기
            {
                demoHandoffSaved = WriteSave(CommonSaveStore, CampaignSaveSlot.DemoHandoff); // 이후 본편이 읽을 마감의 독립 저장
            }
        }

        internal bool TryLoadMonth(int month) // 현재 캠페인에서 도달했던 월초로 되돌리기
        {
            if (!IsCurrentRunMonth(month)) // 현재 진행에서 아직 도달하지 못한 월 또는 잘못된 번호 확인
            {
                SaveMessage = "이 진행에서 열 수 있는 월초 저장이 없습니다."; // 숨겨진 스냅샷의 복원 제한 안내
                return false; // 현재 진행 유지
            }
            return RestoreFrom(monthSaveStore, CampaignSaveSlot.MonthStart(month)); // 같은 캠페인에 속한 월초 저장 불러오기
        }

        internal void SetSaveMenuPaused(bool paused) // 메뉴의 활성 상태를 시장 시계에 반영
        {
            saveMenuPaused = paused; // 메뉴가 열린 동안의 시장 진행 제한
            previousFrameTime = Time.unscaledTimeAsDouble; // 메뉴 조작 시간의 다음 프레임 중복 방지
        }

        private bool IsCurrentRunMonth(int month) => month >= 1 && month <= MonthSaveSlots && month <= Campaign.Month; // 현재 날짜와 프로젝트의 월초 슬롯 범위 확인

        private TradingCampaign StartCampaign() // 새 게임의 첫 거래일과 월초 저장 초기화
        {
            AttachCampaign(new TradingCampaign(seed, startingDifficulty, IsDemoBuild)); // 빌드 모드와 첫 시세 및 이자 상태 연결
            SaveMonthStart(); // 첫 거래일 09시의 독립된 월초 스냅샷 생성
            return campaign; // 기존 화면이 조회할 바로 시작한 상태
        }

        private void AttachCampaign(TradingCampaign replacement) // 이전 상태의 이벤트 연결을 새 캠페인으로 이동
        {
            if (campaign != null) // 기존 캠페인이 있을 때 구독을 먼저 분리
            {
                campaign.MonthStarted -= SaveMonthStart; // 이전 타임라인에서 반복되는 월초 이벤트 제거
            }
            campaign = replacement; // 검증된 도메인 상태를 세션에 적용
            campaign.MonthStarted += SaveMonthStart; // 새 월의 09시 시점에 월초 스냅샷 저장
            demoHandoffSaved = false; // 새로 선택한 진행의 마감 파일 기록 여부 초기화
            observedSaveDay = campaign.TradingDay; // 읽은 직후 상태가 자동 저장으로 덮이지 않도록 날짜 기준 변경
            observedSettlementDay = campaign.LastSettlement.Day; // 복원한 마감을 자동 저장의 관찰 시작점으로 사용
            monthSaveStore = new GameSaveStore(Path.Combine(SaveRoot, "Runs", campaign.SaveRunId.ToString("N"))); // 같은 캠페인의 여러 월초 파일만 같은 폴더 사용
            previousFrameTime = Time.unscaledTimeAsDouble; // 복원과 저장소 준비에 걸린 프레임 시간 제외
        }

        private void SaveMonthStart() // 늦잠 틱 직전의 새 월 첫 거래일 보관
        {
            var month = campaign.Month; // 새 월의 실제 캠페인 번호
            if (month >= 1 && month <= MonthSaveSlots) // 생성 가능한 전용 월초 슬롯인지 확인
            {
                WriteSave(monthSaveStore, CampaignSaveSlot.MonthStart(month), firstOnly: true); // 그 월의 최초 파일만 보존
            }
        }

        private void SaveAutomaticBoundary() // 장 마감과 취침이 완료된 상태의 자동 저장
        {
            var day = Campaign.TradingDay; // 현재 갱신을 마친 거래일
            var settledDay = campaign.LastSettlement.Day; // 마지막으로 정산된 거래일
            if (day == observedSaveDay && settledDay == observedSettlementDay) // 새 마감이나 날짜 변경 여부 확인
            {
                return; // 같은 상태에서 매 프레임 중복 저장 방지
            }
            observedSaveDay = day; // 마지막으로 처리한 거래일 경계 반영
            observedSettlementDay = settledDay; // 반복 자동 쓰기를 피하는 마감 추적
            WriteSave(CommonSaveStore, CampaignSaveSlot.Automatic); // 현재 위치와 정산을 자동 슬롯에 기록
            SaveDemoHandoff(); // 체험이 끝나면 자동 슬롯과 별도로 인계 파일 보관
        }

        private bool WriteSave(GameSaveStore store, CampaignSaveSlot slot, bool firstOnly = false, bool reportSuccess = false) // 해당 시점의 상태를 지정한 슬롯에 안전하게 저장
        {
            try // 파일 또는 캠페인 상태 오류를 화면 알림으로 전환
            {
                if (!firstOnly || !store.Exists(slot)) // 기존 월초 파일이 있는지 상태 생성 전에 확인
                {
                    store.Save(slot, Campaign.CaptureSave(), firstOnly); // 현재 캠페인의 독립적인 세이브 바이트 쓰기
                }
                if (reportSuccess) // 사용자가 요청한 저장에만 성공 문구 표시
                {
                    SaveMessage = "현재 진행을 저장했습니다."; // 메뉴 및 단축키의 수동 저장 성공 알림
                }
                return true; // 선택 슬롯에 저장 상태 확인
            }
            catch (Exception error) when (IsSaveFailure(error)) // 사용 권한이나 잘못된 저장 데이터 확인
            {
                SaveMessage = "저장하지 못했습니다. 기존 저장은 유지됩니다."; // 파일 교체 실패의 사용자 안내
                Debug.LogWarning($"게임 저장 실패\n{error.Message}", this); // 원인을 찾을 수 있는 개발 로그
                return false; // 화면에 전달할 실제 파일 처리 결과
            }
        }

        private bool RestoreFrom(GameSaveStore store, CampaignSaveSlot slot, bool demoHandoff = false) // 바이트 복원이 끝난 뒤에만 게임 상태 교체
        {
            if (!store.Exists(slot)) // 원본 또는 복구용 세이브가 있는지 확인
            {
                SaveMessage = "선택한 슬롯에 저장된 진행이 없습니다."; // 빈 슬롯이나 처음 누른 빠른 불러오기 안내
                return false; // 현재 활성 게임을 그대로 유지
            }
            TradingCampaign replacement; // 파일 검증 뒤 화면에 공개할 새 상태
            bool recovered; // 손상된 최신 저장 대신 백업을 읽은 경우의 표시
            try // 저장 파일의 무결성 확인과 독립 캠페인 복원
            {
                var save = store.Load(slot); // 정상 원본 또는 파일 백업 읽기
                replacement = demoHandoff ? TradingCampaign.RestoreDemoHandoff(save.Payload) : TradingCampaign.RestoreSave(save.Payload, IsDemoBuild); // 인계와 일반 슬롯의 진행 조건 검증
                recovered = save.Recovered; // 복구한 저장인지 사용자에게 전달할 상태
            }
            catch (Exception error) when (IsSaveFailure(error)) // 지원하지 않는 저장이나 파일 접근 오류 확인
            {
                SaveMessage = "불러오지 못했습니다. 현재 진행을 유지합니다."; // 실패한 복원의 명확한 결과 안내
                Debug.LogWarning($"게임 불러오기 실패\n{error.Message}", this); // 세이브 형식과 파일 오류의 개발 로그
                return false; // 이전 플레이 세션 유지
            }
            AttachCampaign(replacement); // 복원된 시간과 계좌로 세션 및 저장 이벤트 교체
            SaveDemoHandoff(); // 복구한 데모 마감도 종료 전에 인계 파일 확보
            if (!replacement.IsDemoLimitReached || demoHandoffSaved) // 마감 파일 기록 오류가 있으면 안내 유지
            {
                SaveMessage = recovered ? "이전 백업 저장을 불러왔습니다." : demoHandoff ? "데모 진행을 불러왔습니다. 취침하면 22거래일이 시작됩니다." : "저장한 진행을 불러왔습니다."; // 정상과 백업 및 인계의 실제 결과 표시
            }
            CampaignReplaced?.Invoke(replacement); // 화면의 시장과 계좌 구독을 새 진행에 연결
            return true; // 검증된 게임 교체 성공 전달
        }

        private static bool IsSaveFailure(Exception error) => error is IOException || error is InvalidDataException || error is UnauthorizedAccessException || error is NotSupportedException || error is InvalidOperationException || error is ArgumentException || error is OverflowException; // 예상한 저장소와 페이로드 오류만 화면에서 처리

        private void OnApplicationQuit() // 게임 프로세스 종료 시 자동 슬롯 갱신
        {
            if (campaign != null) // 실제로 시작한 게임이 있는지 확인
            {
                WriteSave(CommonSaveStore, CampaignSaveSlot.Automatic); // 종료 직전의 시각과 현재 위치 저장
                SaveDemoHandoff(); // 마감 자동 기록이 실패한 경우 정상 종료에서 같은 원본 재시도
            }
        }

        private void OnDestroy() // 세션 제거 시 도메인의 월초 이벤트 연결 회수
        {
            if (campaign != null) // 초기화되거나 불러온 캠페인 참조 확인
            {
                campaign.MonthStarted -= SaveMonthStart; // 제거된 세션이 더 이상 저장 요청을 받지 않도록 정리
            }
        }
    }
}
