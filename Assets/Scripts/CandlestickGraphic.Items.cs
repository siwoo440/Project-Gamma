using UnityEngine; // 이동평균 좌표와 선 색상
using UnityEngine.UI; // 기존 차트와 같은 메시 그리기

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class CandlestickGraphic // 장비로 해금한 이동평균 보조지표
    {
        private int averagePeriod; // 고성능 장비로 표시하는 평균 봉 수

        private void DrawMovingAverage(VertexHelper mesh, Rect plot, float slotWidth) // 완료한 봉의 평균 종가 연결
        {
            if (averagePeriod < 2 || candles.Count <= averagePeriod) // 두 평균 정점을 그릴 충분한 봉 확인
            {
                return; // 장비가 없거나 초기 틱의 보조선 생략
            }
            var color = new Color32(252, 184, 48, 255); // 다른 봉 색상과 구분하는 이동평균선
            var previous = Vector2.zero; // 직전 평균값의 화면 좌표
            long rollingSum = 0; // 이동 구간의 종가 합계
            for (var index = 0; index < candles.Count; index++) // 오래된 봉부터 평균점 계산
            {
                rollingSum += candles[index].Close; // 현재 봉의 종가 추가
                if (index >= averagePeriod) // 이동 구간에서 제외하는 종가 확인
                {
                    rollingSum -= candles[index - averagePeriod].Close; // 구간에서 벗어난 종가 차감
                }
                if (index < averagePeriod - 1) // 평균값을 계산할 봉 수 확인
                {
                    continue; // 충분한 종가가 모일 때까지 선 생략
                }
                var average = (int)(rollingSum / averagePeriod); // 원 단위의 이동평균 값
                var current = new Vector2(plot.xMin + (index + 0.5f) * slotWidth, PriceY(average, plot)); // 해당 봉 위치와 공통 가격축 적용
                if (index >= averagePeriod) // 이전 평균 점이 있는 경우 확인
                {
                    AddAverageSegment(mesh, previous, current, color); // 이전 평균과 현재 평균의 선분 추가
                }
                previous = current; // 다음 봉의 연결점 보존
            }
        }

        private static void AddAverageSegment(VertexHelper mesh, Vector2 start, Vector2 end, Color32 color) // 이동평균선의 한 구간을 메시로 추가
        {
            var direction = (end - start).normalized; // 구간의 진행 방향
            var normal = new Vector2(-direction.y, direction.x); // 2픽셀 두께를 표현하는 좌표
            var first = mesh.currentVertCount; // 새 사각형의 첫 정점 번호
            mesh.AddVert(start - normal, color, Vector2.zero); // 시작점 아래쪽 정점
            mesh.AddVert(start + normal, color, Vector2.zero); // 시작점 위쪽 정점
            mesh.AddVert(end + normal, color, Vector2.zero); // 끝점 위쪽 정점
            mesh.AddVert(end - normal, color, Vector2.zero); // 끝점 아래쪽 정점
            mesh.AddTriangle(first, first + 1, first + 2); // 선분의 위쪽 삼각형
            mesh.AddTriangle(first, first + 2, first + 3); // 선분의 아래쪽 삼각형
        }
    }
}
