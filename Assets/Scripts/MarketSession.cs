using UnityEngine; // Unity 씬 연결과 프레임 시간

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketSession : MonoBehaviour // 씬 시작과 시장 시간 연결
    {
        [SerializeField] private int seed = 42; // 프로토타입 재현용 시드
        [SerializeField] private CampaignDifficulty startingDifficulty = CampaignDifficulty.Normal; // 새 캠페인 시작에 적용할 씬의 난이도
        private TradingCampaign campaign; // 거래일과 계좌를 연결한 프로토타입 캠페인
        private double previousFrameTime; // 직전 프레임의 배속과 무관한 시각

        public TradingCampaign Campaign => campaign ?? StartCampaign(); // 씬에서 공유하는 현재 캠페인 상태
        public MarketEngine Engine => Campaign.Engine; // 캠페인에 연결된 시장 엔진 조회
        public MarketAccount Account => Campaign.Account; // 날짜 변경 후에도 유지되는 플레이어 계좌 조회
        internal bool ShowNewsReliability => Account.CanSeeNewsReliability; // 캠페인 C등급부터 뉴스 신뢰도 수치 제공

        internal void WaitMinutes(int minutes) => RunRoomAction(() => Campaign.AdvanceMinutes(minutes)); // 대기로 생활 및 장중 시각 진행

        internal void Sleep() => RunRoomAction(Campaign.TrySleep); // 정상 취침 후 다음 거래일 09:00

        internal bool RunRoomAction(System.Func<bool> action) // 행동 시간과 같은 프레임의 중복 경과 방지
        {
            var succeeded = action(); // 행동에서 시장과 정산의 변경 처리 완료
            SaveAutomaticBoundary(); // 행동이 넘긴 마감 또는 취침 완료 상태 저장
            if (!succeeded) // 실제로 성공한 행동인지 확인
            {
                return false; // 실패한 조작의 프레임 기준 유지
            }
            previousFrameTime = Time.unscaledTimeAsDouble; // 행동 이전의 현실 시간을 다음 시장 틱에서 제외
            return true; // 행동과 시계 진행 성공
        }

        private void OnEnable() // 씬 활성화 시 시간 기준 설정
        {
            previousFrameTime = Time.unscaledTimeAsDouble; // 현재 프레임 시각 보관
            _ = Campaign; // 첫 개장과 월초 저장을 한 번 준비
        }

        private void Update() // Unity 프레임 시간 전달
        {
            var currentFrameTime = Time.unscaledTimeAsDouble; // 배속과 무관한 현재 프레임 시각
            var elapsedSeconds = currentFrameTime - previousFrameTime; // 시각 차이로 정확한 경과 시간 계산
            previousFrameTime = currentFrameTime; // 다음 프레임의 시간 기준 갱신
            if (!saveMenuPaused) // 저장 창 뒤에서 시장이 진행되지 않도록 확인
            {
                Campaign.AdvanceRealTime(elapsedSeconds); // 장중에만 실시간으로 게임 시각과 틱 진행
                SaveAutomaticBoundary(); // 갱신 도중이 아닌 완료된 마감 상태만 저장
            }
        }
    }
}
