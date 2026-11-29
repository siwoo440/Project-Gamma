using System; // 기본 타입과 예외
using System.Collections.Generic; // 원본 행과 JSON 필드 목록
using System.Globalization; // 지역 설정과 무관한 숫자 해석
using System.IO; // CSV 읽기와 JSON 저장
using System.Runtime.Serialization; // JSON 자료형 설정
using System.Runtime.Serialization.Json; // 표준 JSON 작성기
using System.Text; // UTF-8 인코딩과 CSV 셀 버퍼

namespace ProjectGamma.Editor // 프로젝트 감마 에디터 영역
{
    public enum GammaDataTable // 변환 가능한 데이터 표
    {
        Stocks, // 종목
        News, // 뉴스
        Events, // 이벤트
        EventChains, // 연쇄 이벤트
        Items, // 아이템
        Places, // 장소
        Mail, // 우편
        Balance // 밸런스
    }

    public sealed class GammaDataExportResult // 검증이 끝난 변환 결과
    {
        public string Json { get; } // 저장할 JSON 본문
        public int RowCount { get; } // 변환에 포함된 원본 행 수
        public string FileName { get; } // 데이터 표의 출력 파일명

        internal GammaDataExportResult(string json, int rowCount, string fileName) // 변환 결과 생성
        {
            Json = json; // 완성된 JSON 본문
            RowCount = rowCount; // 처리한 원본 행 수
            FileName = fileName; // 확인된 출력 파일명
        }
    }

    public static class GammaDataExport // Google Sheets CSV의 JSON 변환
    {
        private enum ColumnType // 셀의 JSON 자료형
        {
            Text, // 문자열
            Integer, // 정수
            Number, // 소수 포함 숫자
            Boolean, // 참과 거짓
            List // 문자열 배열
        }

        private enum CsvFieldState // CSV 셀의 읽기 상태
        {
            Start, // 셀 시작
            Unquoted, // 일반 셀
            Quoted, // 인용 기호 안쪽
            AfterQuote // 닫는 인용 기호 뒤
        }

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true); // BOM 없는 출력과 잘못된 UTF-8 거부

        public static string GetFileName(GammaDataTable table) => table switch // 표마다 고정된 출력 파일명
        {
            GammaDataTable.Stocks => "stocks.json", // 종목 파일
            GammaDataTable.News => "news.json", // 뉴스 파일
            GammaDataTable.Events => "events.json", // 이벤트 파일
            GammaDataTable.EventChains => "event_chains.json", // 연쇄 이벤트 파일
            GammaDataTable.Items => "items.json", // 아이템 파일
            GammaDataTable.Places => "places.json", // 장소 파일
            GammaDataTable.Mail => "mail.json", // 우편 파일
            GammaDataTable.Balance => "balance.json", // 밸런스 파일
            _ => throw new ArgumentOutOfRangeException(nameof(table)) // 등록되지 않은 표 거부
        };

        public static GammaDataExportResult ConvertFile(string path, GammaDataTable table) // UTF-8 원본 파일 변환
        {
            return ConvertCsv(Utf8.GetString(File.ReadAllBytes(path)), table); // 원본 읽기와 검증 실행
        }

        public static GammaDataExportResult ConvertCsv(string csv, GammaDataTable table) // CSV 본문 검증과 변환
        {
            var fileName = GetFileName(table); // 결과 파일 이름 확인
            var rows = new List<Dictionary<string, object>>(); // 순서대로 보관할 JSON 행
            var ids = new HashSet<string>(StringComparer.Ordinal); // 중복 확인용 ID 집합
            (string Name, ColumnType Type)[] columns = null; // 첫 유효 행에서 정할 열 정보

            foreach (var record in ReadRecords(csv.TrimStart('\uFEFF'))) // UTF-8 BOM 제외 후 원본 행 읽기
            {
                if (record.Cells.TrueForAll(cell => cell.Length == 0)) // 값이 없는 원본 행 확인
                {
                    continue; // 빈 행 제외
                }

                if (columns == null) // 아직 열 정보가 없는 상태 확인
                {
                    columns = ReadColumns(record.Cells, record.Line, table); // 첫 유효 행을 헤더로 읽기
                    continue; // 헤더를 JSON 행에서 제외
                }

                if (record.Cells.Count != columns.Length) // 헤더와 다른 셀 개수 확인
                {
                    throw new FormatException($"{record.Line}행의 열 개수가 {columns.Length}개여야 합니다. 실제 값은 {record.Cells.Count}개입니다."); // 원본 행 위치와 열 개수 표시
                }

                var row = new Dictionary<string, object>(StringComparer.Ordinal); // 현재 행의 JSON 필드
                for (var index = 0; index < columns.Length; index++) // 현재 행의 열 순회
                {
                    var column = columns[index]; // 현재 열의 이름과 자료형
                    var value = record.Cells[index]; // 현재 열의 원본 값
                    if (column.Name == "id") // 레코드 식별자 열 확인
                    {
                        CheckId(value, ids, record.Line); // 빈 ID와 중복 ID 검사
                    }

                    row.Add(column.Name, ConvertCell(value, column.Type, column.Name, record.Line)); // 자료형 변환 후 필드 추가
                }

                rows.Add(row); // 변환한 행을 원본 순서로 추가
            }

            if (columns == null) // 헤더를 읽지 못한 경우 확인
            {
                throw new FormatException("CSV에 헤더 행이 없습니다."); // 비어 있는 CSV 거부
            }

            return new GammaDataExportResult(WriteJson(rows), rows.Count, fileName); // 검증된 JSON과 행 수 반환
        }

        public static string Save(string directory, GammaDataExportResult result) // 변환 결과를 출력 폴더에 저장
        {
            Directory.CreateDirectory(directory); // 출력 폴더 생성
            var outputPath = Path.Combine(directory, result.FileName); // 이름이 정해진 JSON 출력 경로
            var temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp"); // 동시 쓰기와 충돌하지 않는 임시 파일
            try // 완성된 내용만 출력 경로에 반영
            {
                File.WriteAllText(temporaryPath, result.Json, Utf8); // UTF-8 임시 파일 작성
                if (File.Exists(outputPath)) // 같은 이름의 기존 결과 확인
                {
                    File.Replace(temporaryPath, outputPath, null); // 완성된 파일로 기존 결과 교체
                }
                else // 첫 내보내기 분기
                {
                    File.Move(temporaryPath, outputPath); // 완성된 파일을 출력 위치로 이동
                }

                return outputPath; // 저장한 실제 경로 반환
            }
            finally // 실패 시 남은 임시 파일 정리
            {
                File.Delete(temporaryPath); // 임시 파일 제거
            }
        }

        private static (string Name, ColumnType Type)[] ReadColumns(List<string> header, int line, GammaDataTable table) // 헤더의 이름과 자료형 결정
        {
            var columns = new (string Name, ColumnType Type)[header.Count]; // 열 순서대로 이름과 자료형 보관
            var names = new HashSet<string>(StringComparer.Ordinal); // 중복 열 이름 확인용 집합
            for (var index = 0; index < header.Count; index++) // 헤더 셀 순회
            {
                var parts = header[index].Split(new[] { ':' }, 2); // 헤더 이름과 선택 자료형 분리
                var name = parts[0].Trim(); // 필드 이름 앞뒤 공백 제거
                if (name.Length == 0) // 빈 헤더 확인
                {
                    throw new FormatException($"{line}행의 {index + 1}번째 헤더가 비어 있습니다."); // 빈 헤더 위치 표시
                }

                if (!names.Add(name)) // 접미사를 제외한 중복 확인
                {
                    throw new FormatException($"{line}행에 중복 헤더 '{name}'이 있습니다."); // 중복 헤더 이름 표시
                }

                var type = parts.Length == 2 ? ReadColumnType(parts[1].Trim(), name, line) : GetDefaultColumnType(table, name); // 명시 자료형 또는 표의 기본 자료형
                columns[index] = (name, type); // 이름과 자료형을 원본 열 위치에 저장
            }

            return columns; // 검증된 헤더 정보 반환
        }

        private static ColumnType ReadColumnType(string label, string name, int line) => label switch // 헤더 접미사의 자료형 해석
        {
            "text" => ColumnType.Text, // 문자열 자료형
            "integer" => ColumnType.Integer, // 정수 자료형
            "number" => ColumnType.Number, // 소수 포함 숫자 자료형
            "bool" => ColumnType.Boolean, // 참과 거짓 자료형
            "list" => ColumnType.List, // 배열 자료형
            _ => throw new FormatException($"{line}행 '{name}' 헤더의 자료형 '{label}'을 알 수 없습니다.") // 알 수 없는 자료형 표시
        };

        private static ColumnType GetDefaultColumnType(GammaDataTable table, string name) => (table, name) switch // 기획서와 실행기가 공유하는 기본 자료형
        {
            (GammaDataTable.Stocks, "basePrice") => ColumnType.Integer, // 종목 기준가
            (GammaDataTable.Stocks, "sigmaDaily" or "eventSensitivity" or "rumorSensitivity" or "dividendYield") => ColumnType.Number, // 종목 변동성과 민감도, 배당 수익률
            (GammaDataTable.News or GammaDataTable.Events, "targets") => ColumnType.List, // 뉴스와 이벤트 대상 목록
            (GammaDataTable.News or GammaDataTable.Events, "impactMin" or "impactMax" or "probability") => ColumnType.Number, // 뉴스와 이벤트 충격 범위와 확률
            (GammaDataTable.News or GammaDataTable.Events, "isTrue") => ColumnType.Boolean, // 출처 확률을 덮어쓰는 선택 진위 설정
            (GammaDataTable.News or GammaDataTable.Events, "delayTicks" or "durationDays" or "maxOccurrence" or "cooldownDays" or "tradingDay" or "publishedTick") => ColumnType.Integer, // 발행·지연 시점과 기간·횟수
            (GammaDataTable.EventChains, "delayDays" or "publishedTick") => ColumnType.Integer, // 선행과 결과 사이의 날짜와 공개 틱
            (GammaDataTable.EventChains, "positiveProbability") => ColumnType.Number, // 연속 이벤트의 긍정 결과 확률
            (GammaDataTable.Places, "openHour" or "closeHour" or "travelMinutes" or "stayMinutes") => ColumnType.Integer, // 장소 영업 시각과 이동·체류 시간
            (GammaDataTable.Places, "functions") => ColumnType.List, // 장소 이용 기능 목록
            _ => ColumnType.Text // 자료형이 생략된 다른 열의 기본 문자열
        };

        private static void CheckId(string value, HashSet<string> ids, int line) // 원본 식별자 검사
        {
            if (string.IsNullOrWhiteSpace(value)) // 값이 없는 ID 확인
            {
                throw new FormatException($"{line}행의 'id'가 비어 있습니다."); // 빈 ID 행 표시
            }

            if (!ids.Add(value)) // 이미 사용한 ID 확인
            {
                throw new FormatException($"{line}행에 중복 ID '{value}'가 있습니다."); // 중복 ID와 행 표시
            }
        }

        private static object ConvertCell(string raw, ColumnType type, string name, int line) // 셀을 지정된 JSON 자료형으로 변환
        {
            if (type == ColumnType.Text) // 원본 문자열 열 확인
            {
                return raw; // 앞뒤 공백과 선행 0이 보존된 문자열
            }

            var value = raw.Trim(); // 숫자·불리언·목록 셀의 바깥 공백 제거
            if (value.Length == 0) // 비어 있는 자료형 셀 확인
            {
                return type == ColumnType.List ? Array.Empty<string>() : null; // 빈 배열 또는 빈 자료형 값
            }

            switch (type) // 자료형별 값 읽기
            {
                case ColumnType.Integer when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer): // 지역 설정과 무관한 정수 읽기
                    return integer; // 정수 값 반환
                case ColumnType.Number when decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number): // 마침표 소수와 과학 표기 읽기
                    return number; // 소수 값 반환
                case ColumnType.Boolean when bool.TryParse(value, out var boolean): // 참과 거짓 읽기
                    return boolean; // 불리언 값 반환
                case ColumnType.List: // 파이프로 나뉜 목록 읽기
                    var values = Array.ConvertAll(value.Split('|'), item => item.Trim()); // 각 목록 항목의 바깥 공백 제거
                    if (Array.TrueForAll(values, item => item.Length > 0)) // 목록 안의 빈 항목 확인
                    {
                        return values; // 문자열 배열 반환
                    }

                    break; // 잘못된 목록 값을 공통 오류로 전달
            }

            throw new FormatException($"{line}행 '{name}'의 값 '{raw}'을(를) {type} 자료형으로 읽을 수 없습니다."); // 원본 행·열과 값 표시
        }

        private static IEnumerable<(int Line, List<string> Cells)> ReadRecords(string csv) // 쉼표와 인용부호를 해석해 원본 행 읽기
        {
            var cells = new List<string>(); // 현재 행에서 닫힌 셀 목록
            var field = new StringBuilder(); // 현재 읽는 셀의 내용
            var state = CsvFieldState.Start; // 인용부호 상태
            var position = 0; // 원본 문자열 읽기 위치
            var line = 1; // 현재 물리적 줄 번호
            var recordLine = 1; // 현재 레코드 시작 줄 번호

            while (position < csv.Length) // CSV 문자 순회
            {
                var character = csv[position++]; // 다음 문자 읽기
                if (state == CsvFieldState.Quoted) // 인용부호 안쪽 확인
                {
                    if (character == '"') // 인용부호 이스케이프 또는 종료 확인
                    {
                        if (position < csv.Length && csv[position] == '"') // 연속 인용부호 확인
                        {
                            field.Append('"'); // 인용부호 한 글자 보존
                            position++; // 두 번째 인용부호 소비
                        }
                        else // 단독 인용부호의 끝 처리
                        {
                            state = CsvFieldState.AfterQuote; // 구분자 또는 행 끝 대기
                        }
                    }
                    else // 인용된 셀의 일반 문자
                    {
                        field.Append(character); // 쉼표와 줄바꿈을 포함한 내용 보존
                        if (character == '\r' && position < csv.Length && csv[position] == '\n') // 인용된 CRLF 확인
                        {
                            field.Append(csv[position++]); // 인용된 CRLF 전체 보존
                        }

                        if (character == '\r' || character == '\n') // 인용된 여러 줄 계수 확인
                        {
                            line++; // 물리적 줄 번호 증가
                        }
                    }

                    continue; // 인용된 문자에 일반 구분자 처리 생략
                }

                if (character == ',' || character == '\r' || character == '\n') // 셀 또는 행의 구분자 확인
                {
                    cells.Add(field.ToString()); // 닫힌 셀의 값 저장
                    field.Clear(); // 다음 셀 버퍼 비우기
                    state = CsvFieldState.Start; // 다음 셀의 인용 처리 초기화
                    if (character == ',') // 행이 계속되는 구분자 확인
                    {
                        continue; // 다음 셀 읽기
                    }

                    if (character == '\r' && position < csv.Length && csv[position] == '\n') // 행 끝 CRLF 확인
                    {
                        position++; // 행 끝 LF 소비
                    }

                    yield return (recordLine, cells); // 완성한 원본 행 전달
                    cells = new List<string>(); // 다음 행의 셀 목록 준비
                    recordLine = ++line; // 다음 원본 행의 시작 줄 갱신
                    continue; // 다음 행 읽기
                }

                if (character == '"' && state == CsvFieldState.Start) // 셀 시작의 여는 인용부호 확인
                {
                    state = CsvFieldState.Quoted; // 인용된 셀 읽기 시작
                    continue; // 여는 인용부호 제외
                }

                if (character == '"' || state == CsvFieldState.AfterQuote) // 셀 중간 따옴표 또는 닫는 따옴표 뒤 문자 확인
                {
                    throw new FormatException($"{line}행에 잘못 놓인 인용부호가 있습니다."); // 잘못된 인용부호 위치 표시
                }

                field.Append(character); // 인용하지 않은 문자 추가
                state = CsvFieldState.Unquoted; // 인용하지 않은 셀 상태
            }

            if (state == CsvFieldState.Quoted) // 파일 끝의 닫히지 않은 인용부호 확인
            {
                throw new FormatException($"{recordLine}행에서 시작한 인용부호가 닫히지 않았습니다."); // 문제가 있는 레코드 시작 줄 표시
            }

            if (cells.Count > 0 || state != CsvFieldState.Start) // 마지막 줄바꿈 없이 끝난 행 확인
            {
                cells.Add(field.ToString()); // 끝까지 읽은 마지막 셀 저장
                yield return (recordLine, cells); // 마지막 원본 행 전달
            }
        }

        private static string WriteJson(List<Dictionary<string, object>> rows) // 데이터 행을 읽기 쉬운 JSON 배열로 직렬화
        {
            var serializer = new DataContractJsonSerializer(typeof(List<Dictionary<string, object>>), new DataContractJsonSerializerSettings // JSON 객체의 필드 저장 방식
            {
                EmitTypeInformation = EmitTypeInformation.Never, // .NET 자료형 메타데이터 제외
                KnownTypes = new[] { typeof(string[]) }, // 셀 값의 문자열 배열 허용
                UseSimpleDictionaryFormat = true // 이름과 값으로 이루어진 JSON 객체 사용
            }); // 표준 JSON 직렬화기 구성 끝
            using var buffer = new MemoryStream(); // 검증 결과를 담을 메모리 버퍼
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(buffer, Utf8, false, true, "  ")) // 두 칸 들여쓰기 설정
            {
                serializer.WriteObject(writer, rows); // 원본과 같은 행 순서로 배열 작성
            }

            return Utf8.GetString(buffer.ToArray()) + "\n"; // 텍스트 파일 끝 줄바꿈이 있는 본문 반환
        }
    }
}
