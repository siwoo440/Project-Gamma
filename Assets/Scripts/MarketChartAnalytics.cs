using System; // 상관계수 제곱근과 범위 제한
using System.Collections.Generic; // 차트 이력의 읽기 전용 범위

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal static class MarketChartAnalytics // 시장 캔들의 통계 계산
    {
        internal static double? GetCorrelation(IReadOnlyList<MarketCandle> first, IReadOnlyList<MarketCandle> second) // 같은 날 10분봉 수익률의 피어슨 상관계수
        {
            var count = first.Count; // 시각을 맞춰 비교할 공통 봉 수
            if (count < 3 || count != second.Count) // 최소 세 쌍의 관측값과 길이 확인
            {
                return null; // 상관을 계산할 수 없는 표본
            }
            var sumFirst = 0d; // 첫 종목 수익률 누계
            var sumSecond = 0d; // 두 번째 종목 수익률 누계
            var sumFirstSquare = 0d; // 첫 종목 수익률 제곱합
            var sumSecondSquare = 0d; // 두 번째 종목 수익률 제곱합
            var sumProduct = 0d; // 두 종목 수익률의 쌍별 곱 합계
            for (var index = 0; index < count; index++) // 같은 시각의 봉끼리 비교
            {
                if (first[index].OpenTime != second[index].OpenTime) // 한쪽에서 봉이 누락됐는지 확인
                {
                    return null; // 맞지 않는 시각으로 계수 계산 차단
                }
                var firstReturn = (first[index].Close - first[index].Open) / (double)first[index].Open; // 단위 가격 차이를 시가 기준 비율로 환산
                var secondReturn = (second[index].Close - second[index].Open) / (double)second[index].Open; // 같은 시간 구간의 두 번째 가격 수익률
                sumFirst += firstReturn; // 첫 수익률 값 누적
                sumSecond += secondReturn; // 둘째 수익률 값 누적
                sumFirstSquare += firstReturn * firstReturn; // 첫 수익률 제곱 누적
                sumSecondSquare += secondReturn * secondReturn; // 둘째 수익률 제곱 누적
                sumProduct += firstReturn * secondReturn; // 같은 틱 수익률의 공분산 계산 자료 누적
            }
            var firstVariance = count * sumFirstSquare - sumFirst * sumFirst; // 첫 종목의 중심화한 분산 항
            var secondVariance = count * sumSecondSquare - sumSecond * sumSecond; // 두 번째 종목의 중심화한 분산 항
            if (firstVariance <= 1e-16d || secondVariance <= 1e-16d) // 일정한 가격과 계산 오차를 분모에서 제외
            {
                return null; // 변화가 없어 계수를 계산할 수 없는 상태
            }
            var covariance = count * sumProduct - sumFirst * sumSecond; // 평균값 영향을 뺀 두 종목의 공분산 항
            return Math.Max(-1d, Math.Min(1d, covariance / Math.Sqrt(firstVariance * secondVariance))); // 실제 상관계수를 유효한 범위에 제한
        }
    }
}
