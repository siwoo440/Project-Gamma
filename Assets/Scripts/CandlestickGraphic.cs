using System.Collections.Generic; // 읽기 전용 캔들 이력
using UnityEngine; // 좌표와 색상
using UnityEngine.UI; // 캔들 메시 렌더링

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    [RequireComponent(typeof(CanvasRenderer))] // 에디터와 플레이어에서 차트 렌더러를 먼저 연결
    public sealed partial class CandlestickGraphic : MaskableGraphic // 거래일의 캔들과 격자 표시
    {
        public const int GridIntervals = 4; // 세로 가격 눈금 사이 간격 수
        internal static readonly int[] TimeGridTicks = { 0, 9, 18, 27, MarketEngine.TicksPerSession }; // 거래 시각 눈금의 틱 번호
        private static readonly Color32 Grid = new Color32(47, 65, 85, 255); // 기준선 색상
        private static readonly Color32 ReferenceLine = new Color32(100, 184, 220, 255); // 개장 전과 첫 틱 전 기준가 선
        internal static readonly Color32 Rising = new Color32(62, 218, 165, 255); // 상승봉 색상
        internal static readonly Color32 Falling = new Color32(255, 113, 123, 255); // 하락봉 색상
        internal static readonly Color32 Flat = new Color32(163, 183, 203, 255); // 보합봉 색상
        private Color32 risingColor = Rising; // 표시 설정에 맞는 상승봉 색
        private Color32 fallingColor = Falling; // 표시 설정에 맞는 하락봉 색
        private Color32 flatColor = Flat; // 표시 설정에 맞는 보합봉 색
        private IReadOnlyList<MarketCandle> candles; // 선택한 종목의 캔들 이력
        private int lowestPrice; // 가격축의 아래 값
        private int axisStep; // 가격축의 한 간격 가격
        private int referencePrice; // 시세 이력이 비어 있을 때의 실제 기준가

        internal void SetDirectionColors(Color32 rising, Color32 falling, Color32 flat) // 기본 차트와 비교 차트의 환경설정 색 적용
        {
            risingColor = rising; // 선택된 팔레트의 상승 색 저장
            fallingColor = falling; // 선택된 팔레트의 하락 색 저장
            flatColor = flat; // 선택된 팔레트의 보합 색 저장
            SetVerticesDirty(); // 거래 틱을 기다리지 않고 현재 차트의 색 다시 그리기
        }

        public void Show(IReadOnlyList<MarketCandle> history, int currentPrice, int movingAveragePeriod = 0, int extendedMovingAveragePeriod = 0) // 캔들 이력과 두 보조지표 갱신
        {
            averagePeriod = movingAveragePeriod; // 현재 장비가 추가한 이동평균 주기 저장
            extendedAveragePeriod = extendedMovingAveragePeriod; // B등급의 별도 이동평균 주기 저장
            candles = history; // 선택한 종목의 이력 저장
            referencePrice = currentPrice; // 첫 봉 전 기준가 유지
            var low = currentPrice; // 고저가 조회의 초기 하한
            var high = currentPrice; // 고저가 조회의 초기 상한
            foreach (var candle in candles) // 거래일의 전체 범위 조회
            {
                low = Mathf.Min(low, candle.Low); // 거래 중 최저가
                high = Mathf.Max(high, candle.High); // 거래 중 최고가
            }
            var margin = Mathf.Max(10, Mathf.CeilToInt((high - low) * 0.12f)); // 봉과 격자 양끝의 여백
            var paddedLow = Mathf.FloorToInt((low - margin) / 10f) * 10; // 10원 단위의 가격축 시작값
            lowestPrice = Mathf.Max(0, paddedLow); // 가격축 음수 방지
            axisStep = Mathf.Max(10, Mathf.CeilToInt((high + margin - lowestPrice) / (GridIntervals * 10f)) * 10); // 균등한 10원 단위 눈금
            SetVerticesDirty(); // 다음 렌더링에 새 그래픽 반영
        }

        public int GetGridPrice(int indexFromBottom) => lowestPrice + axisStep * indexFromBottom; // 아래부터 센 눈금의 가격

        protected override void OnPopulateMesh(VertexHelper mesh) // 캔들 그래픽의 화면 좌표 생성
        {
            mesh.Clear(); // 이전 메시 제거
            var plot = rectTransform.rect; // 차트 표시 영역
            for (var index = 0; index <= GridIntervals; index++) // 가격 기준선 순회
            {
                var y = Mathf.Lerp(plot.yMin, plot.yMax, index / (float)GridIntervals); // 눈금 높이 계산
                AddRectangle(mesh, plot.xMin, y - 0.5f, plot.width, 1f, Grid); // 얇은 가로 격자 추가
            }

            foreach (var tick in TimeGridTicks) // 시간 표시와 일치하는 거래일 구간
            {
                var x = Mathf.Lerp(plot.xMin, plot.xMax, tick / (float)MarketEngine.TicksPerSession); // 거래일 안의 시각 위치
                AddRectangle(mesh, x - 0.5f, plot.yMin, 1f, plot.height, Grid); // 얇은 세로 격자 추가
            }

            if (candles == null) // 첫 화면 갱신 이전의 빈 차트 확인
            {
                return; // 격자만 표시
            }
            if (candles.Count == 0) // 첫 10분봉이 생기기 전 확인
            {
                var referenceY = PriceY(referencePrice, plot); // 현재 기준가의 가격축 높이
                AddRectangle(mesh, plot.xMin, referenceY - 1f, plot.width, 2f, ReferenceLine); // 실제 기준가의 가로선 표시
                return; // 첫 봉이 기록될 때까지 기준선 유지
            }

            var slotWidth = plot.width / MarketEngine.TicksPerSession; // 거래일을 한 봉씩 나눈 너비
            var bodyWidth = slotWidth * 0.6f; // 캔들 사이의 간격 확보
            for (var index = 0; index < candles.Count; index++) // 선택한 종목의 봉 순회
            {
                var candle = candles[index]; // 표시할 시가·고가·저가·종가
                var x = plot.xMin + (index + 0.5f) * slotWidth; // 구간 가운데의 봉 위치
                var rose = candle.Close > candle.Open; // 비어 있는 몸통으로도 구분할 상승봉
                var tone = rose ? risingColor : candle.Close < candle.Open ? fallingColor : flatColor; // 등락 방향의 색상
                var lowY = PriceY(candle.Low, plot); // 저가 꼬리 좌표
                var highY = PriceY(candle.High, plot); // 고가 꼬리 좌표
                var openY = PriceY(candle.Open, plot); // 시가 몸통 좌표
                var closeY = PriceY(candle.Close, plot); // 종가 몸통 좌표
                var bottomY = Mathf.Min(openY, closeY); // 몸통의 아래 좌표
                var bodyHeight = Mathf.Max(2f, Mathf.Abs(closeY - openY)); // 보합봉의 최소 높이
                AddRectangle(mesh, x - 0.75f, lowY, 1.5f, highY - lowY, tone); // 고가와 저가를 잇는 꼬리
                var left = x - bodyWidth / 2f; // 가운데 꼬리와 몸통 왼쪽 좌표
                if (rose) // 상승은 색과 별개로 가운데가 빈 윤곽 표시
                {
                    var edge = Mathf.Min(1.2f, bodyHeight * 0.28f); // 실제 몸통 크기 안에서 읽히는 테두리
                    AddRectangle(mesh, left, bottomY, bodyWidth, edge, tone); // 상승봉의 아래 윤곽
                    AddRectangle(mesh, left, bottomY + bodyHeight - edge, bodyWidth, edge, tone); // 상승봉의 위 윤곽
                    AddRectangle(mesh, left, bottomY + edge, edge, bodyHeight - 2f * edge, tone); // 상승봉의 왼쪽 윤곽
                    AddRectangle(mesh, left + bodyWidth - edge, bottomY + edge, edge, bodyHeight - 2f * edge, tone); // 상승봉의 오른쪽 윤곽
                }
                else // 하락 또는 보합은 기존 몸통의 채운 모양 유지
                {
                    AddRectangle(mesh, left, bottomY, bodyWidth, bodyHeight, tone); // 상승 윤곽과 구분하는 채운 몸통
                } // 시가와 종가의 몸통
            }
            DrawMovingAverage(mesh, plot, slotWidth, averagePeriod, new Color32(252, 184, 48, 255)); // 장비가 제공하는 단기 평균선 표시
            DrawMovingAverage(mesh, plot, slotWidth, extendedAveragePeriod, new Color32(104, 168, 255, 255)); // 등급이 제공하는 장기 평균선 표시
        }

        private float PriceY(int price, Rect plot) => Mathf.Lerp(plot.yMin, plot.yMax, (price - lowestPrice) / (float)(axisStep * GridIntervals)); // 원화 시세의 화면 높이 변환

        private static void AddRectangle(VertexHelper mesh, float x, float y, float width, float height, Color32 tint) // 단색 사각형 정점 추가
        {
            var start = mesh.currentVertCount; // 새 사각형의 첫 정점 번호
            mesh.AddVert(new Vector3(x, y), tint, Vector2.zero); // 왼쪽 아래 정점
            mesh.AddVert(new Vector3(x, y + height), tint, Vector2.zero); // 왼쪽 위 정점
            mesh.AddVert(new Vector3(x + width, y + height), tint, Vector2.zero); // 오른쪽 위 정점
            mesh.AddVert(new Vector3(x + width, y), tint, Vector2.zero); // 오른쪽 아래 정점
            mesh.AddTriangle(start, start + 1, start + 2); // 사각형의 첫 삼각형
            mesh.AddTriangle(start, start + 2, start + 3); // 사각형의 두 번째 삼각형
        }
    }
}
