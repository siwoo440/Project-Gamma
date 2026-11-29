using UnityEngine; // Unity 씬 연결과 프레임 시간

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed class MarketSession : MonoBehaviour // 씬 시작과 시장 시간 연결
    {
        [SerializeField] private int seed = 42; // 프로토타입 재현용 시드
        [SerializeField] private bool showNewsReliability; // 신뢰도 수치의 에디터 검증용 해금 상태
        private MarketEngine engine; // 씬의 시장 엔진 보관
        private MarketAccount account; // 소유 현금과 종목별 보유량 보관
        private double previousFrameTime; // 직전 프레임의 배속과 무관한 시각

        public MarketEngine Engine => engine ??= new MarketEngine(seed); // 씬에서 접근하는 시장 엔진
        public MarketAccount Account => account ??= new MarketAccount(Engine); // 씬에서 공유하는 플레이어 계좌
        internal bool ShowNewsReliability => showNewsReliability; // 뉴스 바의 신뢰도 수치 표시 조건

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
