using System; // 진단 콜백과 범위 검증
using System.Collections.Generic; // 식별자와 대상 집합
using System.Globalization; // JSON 수치의 고정 문화권
using System.IO; // 게임 데이터 파일 읽기
using System.Linq; // 대상 해석과 데이터 정렬
using System.Runtime.Serialization.Json; // JSON 구조 읽기
using System.Text; // 뉴스 원문의 UTF-8 인코딩
using System.Xml; // JSON 호환 리더와 읽기 오류
using System.Xml.Linq; // 개별 데이터 행과 필드 순회

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal enum MarketNewsCategory // 기획서의 뉴스·이벤트 발생 분류
    {
        Small, // 장중 틱별 소규모 뉴스
        Daily, // 매일 한두 건의 시장 이벤트
        Rumor, // 거래일별 루머
        Medium, // 거래일별 중규모 이벤트
        Block, // 거래일별 대형 거래
        Scripted, // 지정 거래일과 시각의 뉴스
        Earnings, // 지정 거래일의 실적 발표
        Macro, // 지정 거래일의 시장 위기
        FollowUp // 앞선 이벤트가 발생해야 발행할 후속 기사
    }

    internal sealed class MarketNewsDefinition // JSON에서 읽은 뉴스·이벤트 발생 조건
    {
        internal string Id { get; set; } // 두 파일에 걸쳐 유일한 데이터 코드
        internal string Headline { get; set; } // 공개할 제목
        internal string Body { get; set; } // 상세 본문
        internal string ConfirmationHeadline { get; set; } // 확인 공시용 선택 제목
        internal string ConfirmationBody { get; set; } // 확인 공시용 선택 본문
        internal string TargetLabel { get; set; } // 종목·산업군·시장의 표시 이름
        internal IReadOnlyList<string> Tickers { get; set; } // 해석한 실제 종목 코드 목록
        internal bool IsMarketWide { get; set; } // 시장 전체 대상 구분
        internal MarketNewsSource Source { get; set; } // 기사 출처
        internal MarketNewsCategory Category { get; set; } // 발생 방식
        internal bool? FixedTruth { get; set; } // 확정된 튜토리얼 진위 또는 출처별 추첨 사용
        internal double ImpactMin { get; set; } // 가격 충격의 최솟값
        internal double ImpactMax { get; set; } // 가격 충격의 최댓값
        internal double Probability { get; set; } // 발생 판정 확률
        internal int ImpactTicks { get; set; } // 공개 이후 충격 적용 틱 수
        internal int TradingDay { get; set; } // 고정 일정의 거래일
        internal int PublishedTick { get; set; } // 고정 일정의 장중 공개 틱
        internal int MaxOccurrence { get; set; } // 캠페인 내 최대 발생 횟수
        internal int CooldownDays { get; set; } // 같은 기사 재발 전 제한 거래일 수
        internal int LatestTick => MarketEngine.TicksPerSession - Math.Max(ImpactTicks, Source == MarketNewsSource.Disclosure || FixedTruth == true ? 1 : 2); // 원본과 확인 충격이 마감까지 적용될 공개 한도
    }

    internal static partial class MarketNewsData // Google Sheets 변환 JSON을 읽는 뉴스 카탈로그
    {
        private static readonly Dictionary<string, string> IndustryNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) // JSON 산업군 코드와 종목 데이터의 표시 이름
        {
            ["energy"] = "정유·에너지", // 에너지 산업군
            ["real_estate"] = "부동산", // 부동산 산업군
            ["game"] = "게임·엔터", // 게임 산업군
            ["semiconductor"] = "반도체", // 반도체 산업군
            ["biotech"] = "제약·바이오", // 바이오 산업군
            ["crypto"] = "암호화폐" // 암호화폐 산업군
        };

        internal static IReadOnlyList<MarketNewsDefinition> LoadDefault() // 일반 시장 시작 시 읽는 실제 뉴스 데이터
        {
            var (directory, warn) = GetDataLocation(); // 실행 환경의 배포 경로와 기록 방법
            return Parse(ReadFile(directory, "news.json", warn), ReadFile(directory, "events.json", warn), warn); // 두 파일의 데이터 합치기
        }

        private static (string Directory, Action<string> Warn) GetDataLocation() // 모든 시장 데이터 파일의 공통 위치와 진단 처리
        {
#if UNITY_5_3_OR_NEWER // Unity의 배포 데이터 경로
            var directory = Path.Combine(UnityEngine.Application.streamingAssetsPath, "Data"); // Unity 에디터와 Windows 실행 파일의 공통 경로
            Action<string> warn = message => UnityEngine.Debug.LogWarning(message); // 디자이너가 확인할 Unity 경고
#else // 콘솔 검증에 복사한 데이터 경로
            var directory = Path.Combine(AppContext.BaseDirectory, "Data"); // 실행 파일 옆 복사 데이터 경로
            Action<string> warn = Console.Error.WriteLine; // 테스트용 진단 출력
#endif // 실행 환경별 경로 선택 끝
            return (directory, warn); // 같은 경로를 연속 이벤트에서도 사용
        }

        internal static IReadOnlyList<MarketNewsDefinition> Parse(string newsJson, string eventsJson, Action<string> warn = null) // 변환기와 같은 배열 구조의 뉴스·이벤트 읽기
        {
            var definitions = new List<MarketNewsDefinition>(); // 정상 데이터 목록
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // 두 시트 사이의 중복을 찾을 ID 집합
            ReadRows(newsJson, "news.json", definitions, ids, warn); // 뉴스와 루머 정의 추가
            ReadRows(eventsJson, "events.json", definitions, ids, warn); // 일반 이벤트 정의 추가
            return definitions.AsReadOnly(); // 로딩한 정의 목록 공개
        }

        private static string ReadFile(string directory, string name, Action<string> warn) // 실행 파일의 데이터 읽기
        {
            try // 파일 또는 개별 배포 경로 오류 복구
            {
                return File.ReadAllText(Path.Combine(directory, name), Encoding.UTF8); // UTF-8 뉴스 데이터 읽기
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) // 데이터 접근 오류 구분
            {
                warn($"{name} 데이터 읽기 실패: {exception.Message}"); // 누락한 파일과 원인 기록
                return null; // 다른 데이터 파일과 게임 진행 유지
            }
        }

        private static void ReadRows(string json, string fileName, List<MarketNewsDefinition> definitions, HashSet<string> ids, Action<string> warn) // 배열의 행별 데이터 검증
        {
            var root = ReadArray(json, fileName, warn); // JSON 자료를 순회할 최상위 배열 읽기
            if (root == null) // 문법 오류 또는 데이터 파일의 누락 처리
            {
                return; // 나머지 데이터 파일은 계속 읽기
            }

            var rowNumber = 0; // 배열 안에서의 데이터 행 번호
            foreach (var row in root.Elements()) // 배열의 개별 뉴스와 이벤트 검증
            {
                rowNumber++; // 오류 메시지의 데이터 행 번호 갱신
                try // 오류가 난 행만 제외
                {
                    var definition = ReadDefinition(row, fileName == "news.json" ? "headline" : "name"); // 파일별 제목 열과 공통 조건 해석
                    if (definition.Id.StartsWith("CONFIRM_", StringComparison.OrdinalIgnoreCase)) // 시스템의 확인 기사 접두어 확인
                    {
                        throw new FormatException("CONFIRM_ 접두어는 자동 확인 기사 전용"); // 작성 기사와 확인 기사 ID 충돌 방지
                    }
                    if (!ids.Add(definition.Id)) // 이미 등록한 식별자 사용 여부 확인
                    {
                        throw new FormatException($"중복 ID {definition.Id}"); // 같은 ID의 뒤쪽 행 거절
                    }
                    definitions.Add(definition); // 검증한 데이터 행 등록
                }
                catch (FormatException exception) // 형식·범위·참조가 일치하지 않는 행 확인
                {
                    warn?.Invoke($"{fileName} {rowNumber}번 항목: {exception.Message}"); // 파일과 행 번호, 오류 이유 기록
                }
            }
        }

        private static XElement ReadArray(string json, string fileName, Action<string> warn) // 뉴스와 연속 이벤트의 공통 JSON 배열 검사
        {
            if (json == null) // 데이터 파일을 읽지 못한 상태 확인
            {
                return null; // 원본 읽기 오류가 이미 있었던 경우 건너뛰기
            }
            try // JSON 구조가 맞는지 확인
            {
                using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max); // 런타임 기본 JSON 리더 생성
                var root = XElement.Load(reader); // 데이터 행을 순회할 최상위 구조 읽기
                if (TypeOf(root) == "array") // 변환기의 JSON 배열 형태 확인
                {
                    return root; // 읽을 수 있는 데이터 행 반환
                }
                warn?.Invoke($"{fileName} 데이터는 JSON 배열이어야 합니다."); // 최상위 타입 오류 기록
            }
            catch (XmlException exception) // 올바르지 않은 JSON 구문 처리
            {
                warn?.Invoke($"{fileName} JSON 읽기 실패: {exception.Message}"); // 읽기 실패와 해당 파일 이름 기록
            }
            return null; // 해당 데이터 파일만 건너뛰기
        }

        private static MarketNewsDefinition ReadDefinition(XElement row, string headlineField) // 한 데이터 행의 값과 참조 확인
        {
            if (TypeOf(row) != "object") // JSON 행 객체 확인
            {
                throw new FormatException("객체 형식 필요"); // 비어 있거나 잘못된 행 거절
            }

            var targets = ReadTargets(row.Element("targets")); // 티커와 산업군을 실제 대상 집합으로 변환
            var source = ReadEnum<MarketNewsSource>(row, "source"); // 출처 코드 검증
            var category = ReadEnum<MarketNewsCategory>(row, "category"); // 발생 구분 검증
            var definition = new MarketNewsDefinition // 작성 데이터와 기본 발생 조건 결합
            {
                Id = ReadText(row, "id"), // 고유한 발생 식별자
                Headline = ReadText(row, headlineField), // 스프레드시트에서 지정한 제목
                Body = ReadText(row, "body", string.Empty), // 상세 본문 또는 빈 설명
                ConfirmationHeadline = ReadText(row, "confirmationHeadline", string.Empty), // 허위 판정 뒤만 사용할 정정 제목
                ConfirmationBody = ReadText(row, "confirmationBody", string.Empty), // 허위 판정 뒤만 사용할 정정 본문
                TargetLabel = targets.Label, // 화면에 표시할 대상
                Tickers = targets.Tickers, // 실제 적용할 종목 집합
                IsMarketWide = targets.IsMarketWide, // 시장 전체 이벤트 여부
                Source = source, // 가격 반영 규칙에 쓸 출처
                Category = category, // 일정 생성 규칙에 쓸 발생 분류
                FixedTruth = ReadOptionalBoolean(row, "isTrue"), // 명시한 진위 또는 출처별 확률 판정
                ImpactMin = ReadNumber(row, "impactMin"), // 최저 가격 변동률
                ImpactMax = ReadNumber(row, "impactMax"), // 최고 가격 변동률
                Probability = ReadNumber(row, "probability", DefaultProbability(category)), // 시트 또는 기획서 기본 확률
                ImpactTicks = ReadInteger(row, "delayTicks", MarketNews.GetSourceProfile(source).ImpactTicks), // 지정 기간 또는 출처에 따른 반영 기간
                TradingDay = ReadInteger(row, "tradingDay", 0), // 거래일 미지정 시 자동 발생
                PublishedTick = ReadInteger(row, "publishedTick", -1), // 시각 미지정 시 자동 배정
                MaxOccurrence = ReadInteger(row, "maxOccurrence", 1), // 캠페인 기본 한 번 발생
                CooldownDays = ReadInteger(row, "cooldownDays", 0) // 명시한 재발 제한만 적용
            };
            if (source == MarketNewsSource.Disclosure && definition.FixedTruth == false) // 항상 참인 공시의 데이터 규칙 확인
            {
                throw new FormatException("공시는 거짓 정보로 지정할 수 없음"); // 출처와 충돌하는 데이터 격리
            }
            if (string.IsNullOrEmpty(definition.ConfirmationHeadline) != string.IsNullOrEmpty(definition.ConfirmationBody)) // 작성한 확인 공시의 제목과 본문 짝 검사
            {
                throw new FormatException("확인 공시의 제목과 본문을 함께 입력해야 합니다."); // 불완전한 작성 데이터 격리
            }
            if (definition.ImpactMin < -1d || definition.ImpactMax > 1d || definition.ImpactMin > definition.ImpactMax || definition.Probability < 0d || definition.Probability > 1d) // 변동률 순서와 확률 범위 확인
            {
                throw new FormatException("충격 범위 또는 발생 확률 오류"); // 수치 범위가 맞지 않는 행 거절
            }
            if (definition.ImpactTicks < 1 || definition.LatestTick < 1 || definition.TradingDay < 0 || definition.PublishedTick < -1 || definition.PublishedTick > definition.LatestTick || definition.MaxOccurrence < 1 || definition.CooldownDays < 0) // 날짜·틱·재발 설정의 경계 확인
            {
                throw new FormatException("공개 시각, 반영 틱 수 또는 재발 제한 오류"); // 캠페인에서 처리할 수 없는 값 거절
            }
            if (category is MarketNewsCategory.Scripted or MarketNewsCategory.Earnings or MarketNewsCategory.Macro) // 지정 일정으로 발생하는 분류 확인
            {
                if (definition.TradingDay < 1 || definition.PublishedTick < 0) // 일정의 거래일과 장중 틱 확인
                {
                    throw new FormatException("고정 일정의 tradingDay와 publishedTick 필요"); // 공개 일정이 없는 고정 이벤트 거절
                }
            }
            else if (definition.TradingDay != 0 || definition.PublishedTick != -1 || (category == MarketNewsCategory.Daily && !definition.IsMarketWide)) // 자동 일정의 날짜·시각 및 일별 이벤트의 시장 범위 확인
            {
                throw new FormatException("자동 일정의 날짜·시각 또는 일별 이벤트의 시장 대상 오류"); // 자동 일정과 충돌하는 값 거절
            }
            return definition; // 검증한 뉴스·이벤트 정의 반환
        }

        private static (string Label, IReadOnlyList<string> Tickers, bool IsMarketWide) ReadTargets(XElement targets) // 대상 코드 목록을 종목에 연결
        {
            if (TypeOf(targets) != "array" || !targets.HasElements) // 비어 있거나 배열이 아닌 대상 확인
            {
                throw new FormatException("비어 있지 않은 targets 배열 필요"); // 없는 대상 거절
            }

            var resolved = new HashSet<string>(StringComparer.Ordinal); // 중복을 제거한 종목 코드
            var labels = new HashSet<string>(StringComparer.Ordinal); // 중복을 제거한 표시 이름
            var isMarketWide = false; // 시장 전체 대상의 기본값
            foreach (var value in targets.Elements()) // 작성한 대상 토큰 순회
            {
                var target = TypeOf(value) == "string" ? value.Value.Trim() : string.Empty; // 대상 코드의 텍스트 타입 확인
                var all = string.Equals(target, "ALL", StringComparison.OrdinalIgnoreCase); // 시장 전체 코드 구분
                var industry = IndustryNames.TryGetValue(target, out var name) ? name : target; // 영문 코드를 종목의 산업군 이름으로 바꾸기
                var matches = StockCatalog.All.Where(stock => all || string.Equals(stock.OpeningQuote.Ticker, target, StringComparison.OrdinalIgnoreCase) || stock.Industry == industry).ToArray(); // 등록된 티커 또는 산업군과 비교
                if (matches.Length == 0) // 등록된 실제 종목이 있는지 확인
                {
                    throw new FormatException($"알 수 없는 대상 코드 {target}"); // 오탈자나 없는 종목 거절
                }
                isMarketWide |= all; // 시장 전체 코드 존재 여부 기록
                labels.Add(matches[0].Industry == industry ? industry : matches[0].OpeningQuote.Ticker); // 단일 티커 또는 지정 산업군 이름 기록
                foreach (var stock in matches) // 현재 토큰과 일치하는 종목 등록
                {
                    resolved.Add(stock.OpeningQuote.Ticker); // 중복 없는 가격 충격 대상 추가
                }
            }

            var label = isMarketWide ? "시장" : labels.Count == 1 ? labels.First() : "복수 종목"; // 뉴스 바에 표시할 대상 이름
            var tickers = StockCatalog.All.Select(stock => stock.OpeningQuote.Ticker).Where(resolved.Contains).ToArray(); // 종목표와 같은 순서의 대상 목록
            return (label, Array.AsReadOnly(tickers), isMarketWide); // 시뮬레이션 대상과 표시 이름 반환
        }

        private static string TypeOf(XElement element) => (string)element?.Attribute("type") ?? "string"; // 런타임 JSON 리더의 타입 표기 해석

        private static bool? ReadOptionalBoolean(XElement row, string field) // 작성된 진위 선택 컬럼의 JSON 불리언 읽기
        {
            var element = row.Element(field); // 선택 컬럼 조회
            if (element == null || TypeOf(element) == "null") // 값이 없는 CSV 내보내기 행 확인
            {
                return null; // 출처별 확률을 사용하도록 표시
            }
            if (TypeOf(element) != "boolean" || !bool.TryParse(element.Value, out var value)) // 실제 불리언 자료형 확인
            {
                throw new FormatException($"'{field}' 불리언 필요"); // 문자열과 잘못된 숫자 값 제외
            }
            return value; // 원본 행에서 정한 진위 값 반환
        }

        private static string ReadText(XElement row, string field, string missing = null) // 형식을 확인한 제목·식별자·본문 읽기
        {
            var element = row.Element(field); // 요청한 텍스트 필드 찾기
            if ((element == null || TypeOf(element) == "null") && missing != null) // 빈 선택 필드의 기본값 확인
            {
                return missing; // 기본 본문 사용
            }
            if (element == null || TypeOf(element) != "string" || (missing == null && string.IsNullOrWhiteSpace(element.Value))) // 문자열 형식과 필수 값 확인
            {
                throw new FormatException($"{field} 문자열 필요"); // 필수 문자열 누락 또는 타입 혼동 표시
            }
            return element.Value.Trim(); // 데이터 앞뒤의 불필요한 공백 제거
        }

        private static T ReadEnum<T>(XElement row, string field) where T : struct, Enum // 출처와 분류의 이름 코드 읽기
        {
            var value = ReadText(row, field); // 열에서 지정한 코드 확인
            if (Enum.GetNames(typeof(T)).Any(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase))) // 정의된 이름과 대소문자 무관 비교
            {
                return Enum.Parse<T>(value, ignoreCase: true); // 확인한 이름의 열거형 변환
            }
            throw new FormatException($"알 수 없는 {field} 코드 {value}"); // 데이터에 없는 enum 이름 거절
        }

        private static double ReadNumber(XElement row, string field, double? missing = null) // 통화권과 무관한 JSON 실수 읽기
        {
            var element = row.Element(field); // 지정 수치 필드 찾기
            if ((element == null || TypeOf(element) == "null") && missing.HasValue) // 빈 선택 수치 처리
            {
                return missing.Value; // 기획서 기본 수치 반환
            }
            if (TypeOf(element) == "number" && double.TryParse(element.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && !double.IsInfinity(value) && !double.IsNaN(value)) // 유한한 JSON 숫자 확인
            {
                return value; // 검증한 수치 반환
            }
            throw new FormatException($"{field} 숫자 필요"); // 잘못된 수치 형식 기록
        }

        private static int ReadInteger(XElement row, string field, int missing) // 시간과 재발 제한의 정수 읽기
        {
            var value = ReadNumber(row, field, missing); // 선택 필드 또는 기본값 읽기
            if (value >= int.MinValue && value <= int.MaxValue && value == Math.Truncate(value)) // 지원 범위 안의 정수 확인
            {
                return (int)value; // 정수 변환 결과 반환
            }
            throw new FormatException($"{field} 정수 필요"); // 소수 또는 넘치는 정수 거절
        }

        private static double DefaultProbability(MarketNewsCategory category) => category switch // 기획서의 기본 발생 확률
        {
            MarketNewsCategory.Small => 0.08d, // 소규모 뉴스의 틱당 8%
            MarketNewsCategory.Rumor => 0.20d, // 루머의 거래일당 20%
            MarketNewsCategory.Medium => 0.10d, // 중규모 이벤트의 거래일당 10%
            MarketNewsCategory.Block => 0.05d, // 대형 거래의 거래일당 5%
            _ => 1d // 고정 일정 또는 일별 필수 발생
        };
    }
}
