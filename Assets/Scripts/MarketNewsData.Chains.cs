using System; // 연속 이벤트의 오류와 검증 로그
using System.Collections.Generic; // 선행 사건으로 조회할 연속 규칙
using System.Collections.ObjectModel; // 게임이 변경하지 않는 연속 이벤트 목록
using System.Linq; // 참조할 뉴스 정의를 ID로 조회

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal readonly struct MarketEventChain // 원본이 공개된 뒤 예약할 연속 이벤트 규칙
    {
        internal MarketNewsDefinition Positive { get; } // 성공했을 때 공개할 뉴스 정의
        internal MarketNewsDefinition Negative { get; } // 실패했을 때 공개할 뉴스 정의
        internal string ForecastTitle { get; } // 결과를 가린 상태로 보여 주는 일정 제목
        internal int DelayDays { get; } // 원본과 결과 사이의 거래일 수
        internal int PublishedTick { get; } // 결과를 발표할 장중 틱
        internal double PositiveProbability { get; } // 성공 뉴스를 선택할 확률

        internal MarketEventChain(MarketNewsDefinition positive, MarketNewsDefinition negative, string forecastTitle, int delayDays, int publishedTick, double positiveProbability) // 검증한 연속 이벤트 조건 생성
        {
            Positive = positive; // 긍정 결과의 데이터 저장
            Negative = negative; // 부정 결과의 데이터 저장
            ForecastTitle = forecastTitle; // 아직 확정 결과를 알리지 않는 일정 제목 저장
            DelayDays = delayDays; // 공개할 거래일 계산을 위한 간격 저장
            PublishedTick = publishedTick; // 결과 공개 시각 저장
            PositiveProbability = positiveProbability; // 결과 판정 기준 확률 저장
        }
    }

    internal static partial class MarketNewsData // 작성 시트에서 연속 이벤트 조건을 읽는 데이터 계층
    {
        internal static MarketNewsTimeline LoadProductionTimeline(int seed) // Windows 빌드의 일반 뉴스와 연속 이벤트를 같은 데이터로 구성
        {
            var (directory, warn) = GetDataLocation(); // 뉴스와 이벤트에서 공통으로 쓰는 데이터 경로
            var definitions = Parse(ReadFile(directory, "news.json", warn), ReadFile(directory, "events.json", warn), warn); // 선행 이벤트와 가능한 결과의 정의 읽기
            var chains = ParseChains(ReadFile(directory, "event_chains.json", warn), definitions, warn); // 선행과 후속 이벤트 간의 데이터 검증
            return new MarketNewsTimeline(seed, definitions, chains); // 실제 시장에서 사용할 날짜별 이벤트 일정 생성
        }

        internal static IReadOnlyDictionary<string, MarketEventChain> ParseChains(string json, IReadOnlyList<MarketNewsDefinition> definitions, Action<string> warn = null) // 변환기가 내보낸 연속 이벤트의 ID 참조와 시간을 검증
        {
            const string file = "event_chains.json"; // 데이터 진단에 표시할 실제 파일명
            var chains = new Dictionary<string, MarketEventChain>(StringComparer.OrdinalIgnoreCase); // 선행 기사당 적용하는 연속 이벤트 규칙
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // 중복된 연속 이벤트 행 이름 확인
            var byId = definitions.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase); // 이미 검증한 원본·후속 뉴스들 조회
            var root = ReadArray(json, file, warn); // 다른 데이터 파일과 동일한 최상위 배열 읽기
            if (root == null) // 유효한 연속 이벤트 배열이 없는 경우 확인
            {
                return new ReadOnlyDictionary<string, MarketEventChain>(chains); // 일반 뉴스 일정만 사용하도록 빈 규칙 전달
            }
            var rowNumber = 0; // 로그에 표시할 시트 행 위치
            foreach (var row in root.Elements()) // 변환한 각각의 선행·후속 이벤트 연결 읽기
            {
                rowNumber++; // 개발자가 수정할 데이터 행 번호
                try // 잘못된 개별 이벤트를 다른 규칙과 격리
                {
                    var id = ReadText(row, "id"); // 연속 이벤트 행의 식별자 조회
                    var trigger = ReadText(row, "triggerId"); // 먼저 공개되어야 하는 이벤트 ID 조회
                    var positiveId = ReadText(row, "positiveId"); // 성공할 경우 공개할 기사 ID 조회
                    var negativeId = ReadText(row, "negativeId"); // 실패할 경우 공개할 기사 ID 조회
                    if (usedIds.Contains(id) || chains.ContainsKey(trigger) || !byId.ContainsKey(trigger) || !byId.TryGetValue(positiveId, out var positive) || !byId.TryGetValue(negativeId, out var negative)) // 중복 행·시작 이벤트·후속 기사들의 존재 확인
                    {
                        throw new FormatException("연속 이벤트 ID 중복 또는 없는 선행·후속 기사"); // 편집기에 수정할 참조 오류 출력
                    }
                    if (positive == negative || positive.Category != MarketNewsCategory.FollowUp || negative.Category != MarketNewsCategory.FollowUp || LeadsTo(positive.Id, trigger, chains) || LeadsTo(negative.Id, trigger, chains)) // 스스로를 반복하거나 독립 발행하는 결과 차단
                    {
                        throw new FormatException("후속 기사의 분류·분기 또는 순환 참조 오류"); // 자동 발생 또는 끝없이 반복되는 연속 규칙 방지
                    }
                    var delay = ReadInteger(row, "delayDays", 0); // 실제 경과할 거래일 수 조회
                    var tick = ReadInteger(row, "publishedTick", -1); // 발표가 진행될 장중 틱 조회
                    var probability = ReadNumber(row, "positiveProbability"); // 긍정 결과 발생 확률 조회
                    var name = ReadText(row, "forecastTitle"); // 결과와 별개로 공개할 일정 제목
                    if (delay < 1 || delay >= TradingCampaign.TradingDayLimit || tick < 0 || tick > Math.Min(positive.LatestTick, negative.LatestTick) || probability < 0d || probability > 1d) // 유효한 예약 기간과 시장 틱 범위 검증
                    {
                        throw new FormatException("연속 이벤트 날짜·공개 틱 또는 성공 확률이 범위를 벗어남"); // 게임에서 적용할 수 없는 예약 조건 설명
                    }
                    usedIds.Add(id); // 통과한 행 식별자를 중복 검사에 추가
                    chains.Add(trigger, new MarketEventChain(positive, negative, name, delay, tick, probability)); // 앞선 이벤트가 알려진 뒤 사용할 규칙 등록
                }
                catch (FormatException error) // 참조나 시간의 설정 오류 확인
                {
                    warn?.Invoke($"{file} {rowNumber}번 항목: {error.Message}"); // 잘못된 데이터 행만 건너뛰고 진단 표시
                }
            }
            return new ReadOnlyDictionary<string, MarketEventChain>(chains); // 캠페인 도중 연속 규칙의 변경 방지
        }

        private static bool LeadsTo(string current, string destination, IReadOnlyDictionary<string, MarketEventChain> chains) // 검증한 분기가 새 규칙의 원본으로 되돌아오는지 확인
        {
            return string.Equals(current, destination, StringComparison.OrdinalIgnoreCase) || chains.TryGetValue(current, out var chain) && (LeadsTo(chain.Positive.Id, destination, chains) || LeadsTo(chain.Negative.Id, destination, chains)); // 기존 양쪽 분기에 현재 원본이 있는지 재귀 탐색
        }
    }
}
