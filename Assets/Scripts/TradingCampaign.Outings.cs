using System; // 남은 체류 시간의 최소값 계산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class TradingCampaign // 시장 진행과 연결된 외출 상태
    {
        private bool changingOuting; // 일정 처리 중 콜백의 재진입 방지

        public OutingPlan? CurrentOuting { get; private set; } // 도착한 목적지와 진행 중인 방문 일정
        public bool IsAwayFromRoom => !IsComplete && (changingOuting || CurrentOuting.HasValue); // 이동이나 체류로 방을 비운 상태
        public int? OutingReturnMinute => CurrentOuting is OutingPlan outing ? Math.Max(outing.VisitEndMinute, CurrentMinute) + OutingCatalog.TravelMinutes : (int?)null; // 체류 중 흐른 시간을 반영한 귀가 시각

        public OutingPlan PreviewOuting(OutingPlace place) => OutingCatalog.Preview(place, CurrentMinute); // 공통 게임 시각을 기준으로 한 출발 일정

        public bool TryStartOuting(OutingPlace place) // 지금 시각에 가능한 장소로 출발
        {
            var outing = PreviewOuting(place); // 입력 시점의 일정 재검사
            if (!outing.CanStart || PlayActionsClosed || IsAwayFromRoom || Engine.IsUpdating || processingBanking) // 영업시간과 이동 가능 상태 확인
            {
                return false; // 시장과 플레이어 위치 유지
            }
            changingOuting = true; // 이동 알림 도중 중복 외출 제한
            try // 편도 이동 경과 처리
            {
                if (!AdvanceMinutes(OutingCatalog.TravelMinutes)) // 공통 시계의 이동 반영 확인
                {
                    return false; // 시간 경과 불가 상태 유지
                }
                if (!IsComplete && (!IsDemoLimitReached || CurrentMinute >= outing.ArrivalMinute)) // 데모 마감 전에 실제로 도착했는지 확인
                {
                    CurrentOuting = outing; // 출발이 완료된 장소의 체류 시작
                }
            }
            finally // 시간 처리 이후 이동 잠금 회수
            {
                changingOuting = false; // 다음 외출 단계의 진행 허용
            }
            Changed?.Invoke(); // 도착한 장소 또는 최종 정산 표시 갱신
            return true; // 출발 시간 반영 완료
        }

        public bool TryReturnFromOuting() // 남은 용무와 이동을 마치고 방으로 귀가
        {
            var returnMinute = OutingReturnMinute; // 현재 시각을 반영한 귀가 예정 시각
            if (!returnMinute.HasValue || changingOuting || PlayActionsClosed || Engine.IsUpdating) // 장소 도착과 귀가 가능 상태 확인
            {
                return false; // 이동 중이거나 방에 있는 기존 상태 유지
            }
            changingOuting = true; // 귀가 알림 도중 중복 처리 제한
            try // 시장과 정산을 포함한 귀가 시간 처리
            {
                if (!AdvanceMinutes(returnMinute.Value - CurrentMinute)) // 남은 체류와 편도 이동 반영
                {
                    return false; // 시간 경과 불가 상태 유지
                }
                if (!IsDemoLimitReached || CurrentMinute >= returnMinute.Value) // 데모 경계에서 끝나지 않은 귀가의 현재 장소 보존
                {
                    ClearOuting(); // 이동이 끝났을 때 방으로 귀가한 상태 반영
                }
            }
            finally // 시간 처리 이후 이동 잠금 회수
            {
                changingOuting = false; // 다음 외출 단계의 진행 허용
            }
            Changed?.Invoke(); // 방 또는 강제 취침 이후 최신 상태 표시
            return true; // 귀가 시간 반영 완료
        }

        private void ClearOuting() => CurrentOuting = null; // 귀가·날짜 변경·캠페인 종료의 장소 초기화
    }
}
