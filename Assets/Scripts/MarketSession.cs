using UnityEngine; // Unity 씬 연결과 프레임 시간

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed class MarketSession : MonoBehaviour // 씬 시작과 시장 시간 연결
    {
        [SerializeField] private int seed = 42; // 프로토타입 재현용 시드
        [SerializeField] private bool showNewsReliability; // 신뢰도 수치의 에디터 검증용 해금 상태
        private TradingCampaign campaign; // 거래일과 계좌를 연결한 프로토타입 캠페인
        private double previousFrameTime; // 직전 프레임의 배속과 무관한 시각

        public TradingCampaign Campaign => campaign ??= new TradingCampaign(seed); // 씬에서 공유하는 거래일 상태
        public MarketEngine Engine => Campaign.Engine; // 캠페인에 연결된 시장 엔진 조회
        public MarketAccount Account => Campaign.Account; // 날짜 변경 후에도 유지되는 플레이어 계좌 조회
        internal bool ShowNewsReliability => showNewsReliability; // 뉴스 바의 신뢰도 수치 표시 조건

        internal void StartNextTradingDay() // 새 거래일의 Unity 시간 기준 설정
        {
            if (Campaign.TryStartNextDay()) // 실제로 새 거래일이 시작되었는지 확인
            {
                previousFrameTime = Time.unscaledTimeAsDouble; // 장이 닫혀 있던 마지막 프레임의 시간 제외
            }
        }

        private void OnEnable() // 씬 활성화 시 시간 기준 설정
        {
            previousFrameTime = Time.unscaledTimeAsDouble; // 현재 프레임 시각 보관
        }

        private void Update() // Unity 프레임 시간 전달
        {
            var currentFrameTime = Time.unscaledTimeAsDouble; // 배속과 무관한 현재 프레임 시각
            var elapsedSeconds = currentFrameTime - previousFrameTime; // 시각 차이로 정확한 경과 시간 계산
            previousFrameTime = currentFrameTime; // 다음 프레임의 시간 기준 갱신
            Engine.Advance(elapsedSeconds); // 누적 시간에 따라 고정 틱 진행
        }
    }
}
