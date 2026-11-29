using System; // 창 위치를 전달하는 콜백
using UnityEngine; // 화면 좌표를 투자 창 영역으로 변환
using UnityEngine.EventSystems; // 제목 줄의 마우스 끌기 이벤트

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal sealed class InvestmentWindowDrag : MonoBehaviour, IBeginDragHandler, IDragHandler // 상단 제목 줄의 창 이동 처리
    {
        private RectTransform bounds; // 투자 창의 부모 영역
        private RectTransform window; // 이동할 브라우저형 창
        private Action<Vector2> move; // 경계 안으로 제한할 위치 전달
        private Vector2 pointerStart; // 누르기 시작한 게임 화면 좌표
        private Vector2 windowStart; // 끌기 전 창 위치
        private bool dragging; // 제목 줄에서 시작한 왼쪽 클릭 상태

        internal void Bind(RectTransform bounds, RectTransform window, Action<Vector2> move) // 실제 투자 창과 입력 영역 연결
        {
            this.bounds = bounds; // 화면 좌표의 기준
            this.window = window; // 이전 창 위치의 기준
            this.move = move; // 계산한 새 위치 전달
        }

        public void OnBeginDrag(PointerEventData data) // 창 버튼과 제목 줄의 입력 구분
        {
            windowStart = window.anchoredPosition; // 마우스가 눌린 순간의 창 위치
            dragging = data.button == PointerEventData.InputButton.Left && data.pointerPressRaycast.gameObject == gameObject // 제목 줄에서 시작한 왼쪽 클릭
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(bounds, data.pressPosition, data.pressEventCamera, out pointerStart); // 초기 마우스 위치를 창 좌표로 변환
        }

        public void OnDrag(PointerEventData data) // 제목 줄을 따라 창 위치 이동
        {
            if (dragging && RectTransformUtility.ScreenPointToLocalPointInRectangle(bounds, data.position, data.pressEventCamera, out var pointer)) // 유효한 화면 좌표 확인
            {
                move(windowStart + pointer - pointerStart); // 처음 누른 위치와 현재 위치의 차이 반영
            }
        }
    }
}
