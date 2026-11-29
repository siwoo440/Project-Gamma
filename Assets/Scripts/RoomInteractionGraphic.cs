using UnityEngine; // 방 소품의 스프라이트 위 표시 좌표
using UnityEngine.UI; // 포인터를 가로채지 않는 얇은 상호작용 표시

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal enum RoomCueShape // 색이 달라도 구분되는 조작 표시 형태
    {
        Marker, // 기본 상태의 작은 정사각형
        Pointer, // 포인터 위치의 네 모서리
        Focus // 키보드 선택 위치의 연속 윤곽
    }

    [RequireComponent(typeof(CanvasRenderer))] // 런타임 마스크가 사용할 캔버스 렌더러 확보
    internal sealed class RoomInteractionGraphic : MaskableGraphic // 원본 소품과 분리된 클릭 가능 표시
    {
        private static readonly Color32 Shadow = new Color32(28, 20, 18, 222); // 밝은 소품 위에서 표시를 읽을 어두운 바탕
        private RoomCueShape shape; // 위치를 알리는 표시의 모양

        internal void SetShape(RoomCueShape value, Color32 tint) // 표시 종류와 모양에 사용할 전경색 선택
        {
            shape = value; // 포인터와 키보드 조작의 서로 다른 윤곽 적용
            color = tint; // 표시에 쓸 실제 전경색 기록
            SetVerticesDirty(); // 새 모양으로 메시 다시 그리기
        }

        protected override void OnPopulateMesh(VertexHelper mesh) // 실제 표시 사각형 안의 메시 구성
        {
            mesh.Clear(); // 이전 소품 크기에 맞춘 정점 제거
            var rect = rectTransform.rect; // 현재 대상 스프라이트 위의 표시 영역
            if (shape == RoomCueShape.Marker) // 조작하지 않을 때의 작은 사각형 그림 확인
            {
                AddBox(mesh, rect.xMin, rect.yMin, rect.width, rect.height, Shadow); // 밝고 어두운 아트 위의 기준점 바탕
                AddBox(mesh, rect.xMin + 2f, rect.yMin + 2f, rect.width - 4f, rect.height - 4f, color); // 누를 수 있는 원래 물건의 공통 표시
                return; // 기본 표시에는 큰 윤곽 없음
            }
            var cornersOnly = shape == RoomCueShape.Pointer; // 마우스는 모서리, 키보드는 전체 테두리 형태
            DrawOutline(mesh, rect, 5f, cornersOnly, Shadow); // 밝은 창문과 어두운 현관 모두에서 대비 확보
            var foreground = new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f); // 어두운 바탕 안쪽의 밝은 윤곽 영역
            DrawOutline(mesh, foreground, 3f, cornersOnly, color); // 현재 초점 또는 포인터의 선명한 실제 표시
        }

        private static void DrawOutline(VertexHelper mesh, Rect rect, float thickness, bool cornersOnly, Color32 tint) // 연속 윤곽과 모서리만 보이는 윤곽의 공통 그리기
        {
            var run = cornersOnly ? Mathf.Min(20f, Mathf.Min(rect.width, rect.height) * 0.3f) : rect.width; // 모서리 네 구간의 최대 길이 또는 전체 선 길이
            var rise = cornersOnly ? run : rect.height - thickness * 2f; // 좌우 선의 길이 및 모서리 길이
            AddBox(mesh, rect.xMin, rect.yMin, run, thickness, tint); // 아래쪽 왼편 가로선
            AddBox(mesh, rect.xMin, rect.yMax - thickness, run, thickness, tint); // 위쪽 왼편 가로선
            AddBox(mesh, rect.xMin, rect.yMin + thickness, thickness, rise, tint); // 왼쪽 아래 세로선
            AddBox(mesh, rect.xMax - thickness, rect.yMin + thickness, thickness, rise, tint); // 오른쪽 아래 세로선
            if (cornersOnly) // 모서리 네 곳으로 나뉜 포인터 윤곽인지 확인
            {
                AddBox(mesh, rect.xMax - run, rect.yMin, run, thickness, tint); // 오른쪽 아래 가로선
                AddBox(mesh, rect.xMax - run, rect.yMax - thickness, run, thickness, tint); // 오른쪽 위 가로선
                AddBox(mesh, rect.xMin, rect.yMax - rise - thickness, thickness, rise, tint); // 왼쪽 위 세로선
                AddBox(mesh, rect.xMax - thickness, rect.yMax - rise - thickness, thickness, rise, tint); // 오른쪽 위 세로선
            }
        }

        private static void AddBox(VertexHelper mesh, float x, float y, float width, float height, Color32 tint) // 네 정점에서 한 방향 표시 조각 생성
        {
            var start = mesh.currentVertCount; // 이 조각의 첫 정점 번호
            mesh.AddVert(new Vector3(x, y), tint, Vector2.zero); // 왼쪽 아래 점
            mesh.AddVert(new Vector3(x, y + height), tint, Vector2.zero); // 왼쪽 위 점
            mesh.AddVert(new Vector3(x + width, y + height), tint, Vector2.zero); // 오른쪽 위 점
            mesh.AddVert(new Vector3(x + width, y), tint, Vector2.zero); // 오른쪽 아래 점
            mesh.AddTriangle(start, start + 1, start + 2); // 첫 번째 사각형 절반
            mesh.AddTriangle(start, start + 2, start + 3); // 두 번째 사각형 절반
        }
    }
}
