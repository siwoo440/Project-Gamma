using UnityEngine; // 원형 그래프의 좌표와 색상
using UnityEngine.UI; // 단일 메시로 표시하는 UI 그래프

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    [RequireComponent(typeof(CanvasRenderer))] // 런타임 그래프의 필수 메시 렌더러 연결
    internal sealed class PortfolioAllocationGraphic : MaskableGraphic // 현금과 종목의 자산 비중 그래프
    {
        private static readonly Color32[] Tones = // 현금과 여섯 종목의 고정 그래프 색상
        {
            new Color32(122, 142, 165, 255), new Color32(103, 209, 245, 255), new Color32(111, 214, 159, 255), // 현금·종목 1·종목 2 색상
            new Color32(250, 183, 91, 255), new Color32(183, 155, 243, 255), new Color32(236, 127, 143, 255), new Color32(239, 218, 130, 255) // 종목 3~6 색상
        };
        private readonly long[] values = new long[Tones.Length]; // 화면에 반영한 자산별 금액
        private long total; // 원형 한 바퀴에 대응하는 총평가액

        internal static Color32 Tone(int index) => Tones[index]; // 그래프와 자산 범례의 공통 색상

        internal void Show(long[] amounts, long totalValue) // 새 비중이 생긴 경우 메시 갱신
        {
            var changed = total != totalValue; // 총평가액 변경 여부 확인
            total = totalValue; // 그리기에 사용할 전체 평가액 저장
            for (var index = 0; index < values.Length; index++) // 자산별 금액 동기화
            {
                changed |= values[index] != amounts[index]; // 같은 비율의 불필요한 다시 그리기 방지
                values[index] = amounts[index]; // 해당 자산의 최신 평가액 저장
            }
            if (changed) // 표시할 구성 변경 확인
            {
                SetVerticesDirty(); // 다음 캔버스 갱신에 그래프 메시 반영
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh) // 자산 비율에 맞춰 고리 형태의 삼각형 생성
        {
            mesh.Clear(); // 이전 자산 메시 정리
            var rect = GetPixelAdjustedRect(); // 현재 그래프의 가운데 좌표와 크기
            var radius = Mathf.Min(rect.width, rect.height) * 0.5f; // 그래프 바깥 반지름
            var angle = Mathf.PI * 0.5f; // 12시 방향에서 자산 표시 시작
            for (var index = 0; index < values.Length; index++) // 현금부터 각 보유 주식 순회
            {
                var fraction = total > 0 ? values[index] / (float)total : index == 0 ? 1f : 0f; // 비어 있는 계좌의 기본 고리 처리
                var segments = Mathf.CeilToInt(fraction * 96f); // 곡선으로 보이는 데 필요한 분할 수
                var sector = fraction * Mathf.PI * 2f; // 자산 비율의 전체 각도
                for (var part = 0; part < segments; part++) // 한 자산 영역의 부채꼴 분할
                {
                    var a = angle - sector * part / segments; // 분할 구간의 첫 각도
                    var b = angle - sector * (part + 1) / segments; // 분할 구간의 끝 각도
                    var from = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius; // 구간 시작점 방향과 거리
                    var to = new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius; // 구간 끝점 방향과 거리
                    var start = mesh.currentVertCount; // 추가하는 사각 조각의 첫 정점
                    mesh.AddVert(rect.center + from, Tones[index], Vector2.zero); // 외곽 시작점
                    mesh.AddVert(rect.center + to, Tones[index], Vector2.zero); // 외곽 끝점
                    mesh.AddVert(rect.center + to * 0.68f, Tones[index], Vector2.zero); // 내부 끝점
                    mesh.AddVert(rect.center + from * 0.68f, Tones[index], Vector2.zero); // 내부 시작점
                    mesh.AddTriangle(start, start + 1, start + 2); // 사각 조각의 외곽 삼각형
                    mesh.AddTriangle(start, start + 2, start + 3); // 사각 조각의 내부 삼각형
                }
                angle -= sector; // 다음 자산을 직전 영역 끝에 연결
            }
        }
    }
}
