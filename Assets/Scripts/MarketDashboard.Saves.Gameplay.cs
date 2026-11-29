namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 복원 시 상점과 추가 주문 조작 정리
    {
        partial void CloseItemShopForRestore() // 실제 방과 외출 상태를 적용하기 전 상점 화면 정리
        {
            if (itemOverlay != null && itemOverlay.gameObject.activeSelf) // 이전 캠페인의 물품 처리 화면 확인
            {
                CloseItemScreen(); // 불러올 장소와 충돌하는 현재 상점이나 장비 화면 닫기
            }
        }

        partial void ResetUnlockedOrderDraftForRestore() // 다른 진행에서 입력한 미제출 지정가 초기화
        {
            if (rankToolsOpen) // 이전 계좌에서 등급 도구 화면을 열어 둔 상태 확인
            {
                CloseRankTools(); // 새로 불러올 등급에 따라 정상 도구 상태 복원
            }
            limitPrice.DeactivateInputField(); // 이전 지정가 편집 포커스 해제
            limitPrice.SetTextWithoutNotify(string.Empty); // 이전 타임라인의 미제출 지정 가격 제거
        }
    }
}
