using System; // 문자열과 잘못된 입력 검사
using System.Collections.Generic; // 언어표와 정확한 한국어 연결 저장소
using System.Globalization; // 치환 값의 고정된 숫자 형식
using System.IO; // 잘못된 언어 파일을 판별할 예외
using System.Text; // 큰따옴표가 있는 CSV 셀 조립

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal enum GameLanguage // 게임 표시 언어와 기기에 보관하는 값
    {
        Korean, // 기본 한국어 표시값 0
        English // 영문 표시값 1
    }

    internal sealed class GameLocalization // 원래 한영 키를 사용하는 불변 번역표
    {
        private readonly Dictionary<string, (string Korean, string English)> entries; // 데이터 키마다 조회할 원문과 번역
        private readonly Dictionary<string, string> literals; // 모호하지 않은 기존 화면 문구의 영어 대응
        internal static GameLocalization Empty { get; } = new GameLocalization(new Dictionary<string, (string, string)>(StringComparer.Ordinal)); // 자료가 없을 때 한국어 화면을 유지하는 빈 표
        internal int Count => entries.Count; // 실제로 검증하여 읽은 언어 행 수

        private GameLocalization(Dictionary<string, (string Korean, string English)> values) // 키와 기존 UI 문구의 색인 구성
        {
            entries = values; // CSV에서 검증한 이름별 언어 쌍 저장
            literals = new Dictionary<string, string>(StringComparer.Ordinal); // 두 화면에서 의미가 같은 완전 일치 문자열의 대응
            var ambiguous = new HashSet<string>(StringComparer.Ordinal); // 서로 다른 영어로 번역되는 원문 집합
            foreach (var pair in values) // 기존 화면에서 문맥이 유일한 번역 모으기
            {
                var key = pair.Key; // 현지화 데이터의 사용 영역
                var translation = pair.Value; // 해당 행의 한국어·영어 값
                if (!CanUseLiteral(key) || translation.Korean.IndexOf('{') >= 0 || ambiguous.Contains(translation.Korean)) // 기사 본문과 자리표시자 및 의미 충돌을 단순 대입에서 제외
                {
                    continue; // 다음 정적 화면 문구 확인
                }
                if (literals.TryGetValue(translation.Korean, out var oldEnglish) && oldEnglish != translation.English) // 같은 한국어에 서로 다른 영어가 연결된 경우 확인
                {
                    literals.Remove(translation.Korean); // 임의로 번역하지 않도록 기존 대응 제거
                    ambiguous.Add(translation.Korean); // 다른 화면에서 다시 등록하는 것도 방지
                }
                else // 일관된 화면 번역값 선택
                {
                    literals[translation.Korean] = translation.English; // 정확히 일치하는 한글 문구에만 사용
                }
            }
        }

        internal string Get(string key, GameLanguage language, string fallback) // 지정 언어에 맞는 단일 키 조회
        {
            if (key != null && entries.TryGetValue(key, out var pair)) // 배송한 언어표에 해당 키가 있는지 확인
            {
                return language == GameLanguage.English ? pair.English : pair.Korean; // 요청한 언어의 실제 값 반환
            }
            return fallback ?? string.Empty; // 등록되지 않은 문자열의 기존 게임 문구 유지
        }

        internal string Literal(string korean, GameLanguage language) // 기존 고정 화면 문구의 완전 일치 번역
        {
            return language == GameLanguage.English && korean != null && literals.TryGetValue(korean, out var english) ? english : korean ?? string.Empty; // 모호하거나 없는 기존 값은 그대로 표시
        }

        internal string Format(string key, GameLanguage language, string fallback, params (string Name, object Value)[] arguments) // 이름 있는 자리표시자로 조립할 화면 문구
        {
            if (language != GameLanguage.English || key == null || !entries.TryGetValue(key, out var pair)) // 영문 템플릿을 읽을 수 있는지 확인
            {
                return fallback ?? string.Empty; // 기존 게임의 한국어 표현과 문법 보존
            }
            var text = pair.English; // 데이터에서 지정한 영어 문장 양식
            foreach (var argument in arguments) // 실제 게임 시각과 수치를 지정한 이름으로 배치
            {
                text = text.Replace("{" + argument.Name + "}", Convert.ToString(argument.Value, CultureInfo.InvariantCulture) ?? string.Empty); // 현재 값으로 정확히 일치하는 자리만 치환
            }
            return text; // 한국어와 같은 의미의 현재 게임 상태 표시
        }

        internal string Article(string id, string correctionOf, string part, GameLanguage language, string fallback) // 가변 발행 번호 대신 원본 기사 ID로 번역 조회
        {
            if (language != GameLanguage.English || string.IsNullOrEmpty(id)) // 기본 언어이거나 아직 표시할 기사가 없는 상태 확인
            {
                return fallback ?? string.Empty; // 저장한 원문이나 빈 기사 카드 유지
            }
            if (!string.IsNullOrEmpty(correctionOf)) // 동적으로 발행되는 확인 기사인지 확인
            {
                return Get($"content.confirmation.check_{correctionOf.ToLowerInvariant()}.{part}", language, fallback); // 작성된 확인 기사는 원본에 배정한 영구 키 사용
            }
            var suffix = $"{id.ToLowerInvariant()}.{part}"; // 실제 원본 ID를 번역표 키의 고정 형식으로 변환
            return Get("content.news." + suffix, language, null) is { Length: > 0 } title ? title : Get("content.market_event." + suffix, language, fallback); // 일반 뉴스와 시장 이벤트의 고유 그룹 조회
        }

        internal static GameLocalization Parse(string input) // 배포 CSV의 헤더와 한영 텍스트를 엄격히 검사
        {
            var values = new Dictionary<string, (string, string)>(StringComparer.Ordinal); // 중복을 허용하지 않는 공통 키 조회표
            using var rows = ReadRows((input ?? string.Empty).TrimStart('\uFEFF')).GetEnumerator(); // UTF-8 서명의 유무에 무관한 CSV 전체 행 조회
            if (!rows.MoveNext()) // 빈 언어표는 누락된 배포 데이터로 처리
            {
                throw new InvalidDataException("번역 데이터에 헤더가 없습니다."); // 배포 파일 형식 오류 전달
            }
            var header = rows.Current; // 필요한 세 열을 실제 CSV 헤더에서 확인
            var keyIndex = Array.IndexOf(header, "key"); // 현재 코드가 찾는 안정 키 열
            var koreanIndex = Array.IndexOf(header, "ko"); // 한국어 원문 열의 실제 번호
            var englishIndex = Array.IndexOf(header, "en"); // 영어 번역 열의 실제 번호
            if (keyIndex < 0 || koreanIndex < 0 || englishIndex < 0 || new HashSet<string>(header, StringComparer.Ordinal).Count != header.Length) // 중복된 열이나 필요한 언어 필드 없는지 검사
            {
                throw new InvalidDataException("번역 데이터의 key, ko, en 열을 확인하세요."); // 정상 원문을 침범하지 않는 헤더 실패
            }
            while (rows.MoveNext()) // 각 언어값의 키와 유효한 값 확인
            {
                var row = rows.Current; // 인용 부호를 제거한 실제 CSV 한 행
                if (row.Length != header.Length || string.IsNullOrWhiteSpace(row[keyIndex]) || string.IsNullOrWhiteSpace(row[koreanIndex]) || string.IsNullOrWhiteSpace(row[englishIndex]) || values.ContainsKey(row[keyIndex])) // 필수 값 누락과 키 중복 제한
                {
                    throw new InvalidDataException("번역 데이터에 빈 언어값 또는 중복 키가 있습니다."); // 읽을 수 없는 일부 행을 조용히 누락하지 않음
                }
                values.Add(row[keyIndex], (row[koreanIndex], row[englishIndex])); // 양쪽 언어를 같은 영구 키로 연결
            }
            return new GameLocalization(values); // 전체 CSV를 확인한 뒤 읽기 전용 언어표로 초기화
        }

        private static bool CanUseLiteral(string key) => key.StartsWith("ui.", StringComparison.Ordinal) || key.StartsWith("tutorial.", StringComparison.Ordinal) || key.StartsWith("content.event_chain.", StringComparison.Ordinal) || key.StartsWith("content.ending.", StringComparison.Ordinal) || key.StartsWith("content.place.", StringComparison.Ordinal) || (key.StartsWith("content.stock.", StringComparison.Ordinal) && key.EndsWith(".industry", StringComparison.Ordinal)); // 고정 표시값으로만 쓰는 영역 제한

        private static IEnumerable<string[]> ReadRows(string input) // 쉼표와 인용 줄바꿈을 지원하는 CSV 행 처리
        {
            var row = new List<string>(); // 현재 행을 끝낼 때까지 저장할 필드
            var cell = new StringBuilder(); // 인용된 셀의 여러 줄 문자 조합
            var quoted = false; // 큰따옴표 안에서 줄바꿈을 보존할 상태
            var quoteClosed = false; // 큰따옴표 뒤 잘못된 문자를 확인할 상태
            for (var offset = 0; offset < input.Length; offset++) // 파일의 모든 문자를 한 번씩 읽기
            {
                var value = input[offset]; // 현재 처리할 문자나 구분 기호
                if (quoted) // 큰따옴표 안에서 쉼표와 줄바꿈을 값으로 취급
                {
                    if (value == '"' && offset + 1 < input.Length && input[offset + 1] == '"') // 두 큰따옴표로 이스케이프한 실제 문자 확인
                    {
                        cell.Append('"'); // 이어지는 인용 문자 하나 보존
                        offset++; // 이스케이프에 사용된 두 번째 큰따옴표 건너뛰기
                    }
                    else if (value == '"') // 인용 영역이 실제 끝나는지 확인
                    {
                        quoted = false; // 다음 쉼표 또는 줄바꿈으로 필드 종료
                        quoteClosed = true; // 인용 종료 뒤 다른 문자가 붙지 않도록 검사
                    }
                    else // 인용 문장의 일반 글자와 줄바꿈
                    {
                        cell.Append(value); // 원문에 쓰인 문자 그대로 보존
                    }
                    continue; // 인용 안에서는 행 구분 기호 처리 생략
                }
                if (value == '\r' || value == '\n') // 큰따옴표 밖의 실제 행 마지막 확인
                {
                    row.Add(cell.ToString()); // 마지막 언어값이나 빈 열 완성
                    yield return row.ToArray(); // 완성한 행만 파서 상위에 전달
                    row.Clear(); // 다음 행의 빈 필드 저장소 준비
                    cell.Clear(); // 다음 행 첫 셀이 시작하도록 내용 제거
                    quoteClosed = false; // 다음 행의 인용 문자를 새로 처리
                    if (value == '\r' && offset + 1 < input.Length && input[offset + 1] == '\n') // Windows의 두 문자 줄끝 확인
                    {
                        offset++; // 줄바꿈을 두 번 처리하지 않도록 다음 문자 제외
                    }
                }
                else if (value == ',') // 큰따옴표 밖의 열 구분 확인
                {
                    row.Add(cell.ToString()); // 받은 셀의 내용을 한 개의 열로 등록
                    cell.Clear(); // 다음 열의 빈 입력 준비
                    quoteClosed = false; // 구분 기호 뒤 새 인용의 시작을 허용
                }
                else if (value == '"' && cell.Length == 0 && !quoteClosed) // 셀의 시작에서 인용문 시작 확인
                {
                    quoted = true; // 다음 구분 기호를 인용문의 값으로 취급
                }
                else if (value == '"' || quoteClosed) // 정상 문법에서 허용되지 않는 인용부호 확인
                {
                    throw new InvalidDataException("번역 CSV의 큰따옴표 위치가 올바르지 않습니다."); // 잘못된 인용에서 데이터 유실 방지
                }
                else // 큰따옴표 없는 셀의 일반 글자
                {
                    cell.Append(value); // 열 구분 기호 사이 텍스트 조합
                }
            }
            if (quoted) // 파일 끝까지 닫히지 않은 인용문 확인
            {
                throw new InvalidDataException("번역 CSV의 인용문이 닫히지 않았습니다."); // 잘린 배포 문서 적용 방지
            }
            if (row.Count > 0 || cell.Length > 0 || quoteClosed) // 마지막 줄바꿈 없이 끝난 문서 처리
            {
                row.Add(cell.ToString()); // 종료 여부와 무관하게 남은 열 포함
                yield return row.ToArray(); // 마지막 실제 데이터 행 반환
            }
        }
    }
}
