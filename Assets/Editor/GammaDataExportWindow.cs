using System; // 파일 처리 예외 구분
using System.IO; // 원본 폴더와 출력 경로 처리
using System.Runtime.Serialization; // JSON 작성 예외
using System.Text; // 잘못된 UTF-8 입력 예외
using UnityEditor; // 에디터 창과 파일 선택 도구
using UnityEngine; // 에디터 창 배치와 프로젝트 경로

namespace ProjectGamma.Editor // 프로젝트 감마 에디터 영역
{
    public sealed class GammaDataExportWindow : EditorWindow // CSV 변환 및 내보내기 창
    {
        private const int PreviewLength = 5000; // 창에서 한 번에 보여 줄 글자 수
        private const string OutputFolder = "Assets/StreamingAssets/Data"; // 프로젝트 창에 표시할 출력 폴더

        private GammaDataTable table; // 사용자가 선택한 데이터 표
        private string csvPath; // 선택한 원본 경로
        private GammaDataExportResult preview; // 확인한 원본의 변환 결과
        private string status; // 현재 작업 결과 또는 오류 안내
        private MessageType statusType; // 현재 안내의 종류
        private Vector2 previewScroll; // 미리 보기 스크롤 위치

        [MenuItem("Project Gamma/Google Sheets CSV → JSON")] // 데이터 변환 창 메뉴 등록
        private static void Open() // Unity 에디터 메뉴 진입점
        {
            var window = GetWindow<GammaDataExportWindow>("CSV → JSON"); // 데이터 변환 창 열기
            window.minSize = new Vector2(460f, 340f); // 작업 버튼과 검토 공간의 최소 크기
        }

        private void OnGUI() // CSV 지정과 변환 도구 표시
        {
            EditorGUILayout.HelpBox("Google Sheets에서 현재 시트를 CSV로 내려받습니다. 첫 행에 필드 이름을 넣고 이 창에서 파일을 선택합니다.\n헤더 자료형 예시  amount:integer, rate:number, enabled:bool, targets:list, id:text\n숫자는 소수점에 마침표를 쓰고 목록 항목은 |로 구분합니다.", MessageType.Info); // 입력 형식 안내

            var selected = (GammaDataTable)EditorGUILayout.EnumPopup("데이터 표", table); // 출력 데이터 표 선택
            if (selected != table) // 표 선택이 달라진 경우 확인
            {
                table = selected; // 새 표 선택 저장
                ResetPreview(); // 이전 표의 결과 제거
            }

            if (GUILayout.Button("CSV 파일 선택")) // 원본 파일 선택 버튼 확인
            {
                SelectCsv(); // Google Sheets CSV 파일 열기
            }

            EditorGUILayout.LabelField("원본 CSV", string.IsNullOrEmpty(csvPath) ? "선택 전" : Path.GetFileName(csvPath)); // 선택한 원본 이름 표시
            EditorGUILayout.LabelField($"{OutputFolder}/{GammaDataExport.GetFileName(table)}", EditorStyles.wordWrappedLabel); // 정해진 출력 위치 표시

            using (new EditorGUILayout.HorizontalScope()) // 검토와 저장 버튼을 한 줄에 배치
            {
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(csvPath))) // 원본 선택 전 미리 보기 비활성화
                {
                    if (GUILayout.Button("미리 보기")) // 변환 결과 검토 시작 확인
                    {
                        BuildPreview(); // 원본 검증과 JSON 미리 보기 갱신
                    }
                }

                using (new EditorGUI.DisabledScope(preview == null)) // 검증된 결과가 생길 때까지 저장 비활성화
                {
                    if (GUILayout.Button("JSON 저장")) // 검사한 JSON의 저장 요청 확인
                    {
                        SavePreview(); // 검토한 JSON을 지정 위치에 저장
                    }
                }
            }

            if (!string.IsNullOrEmpty(status)) // 작업 결과 안내 유무 확인
            {
                EditorGUILayout.HelpBox(status, statusType); // 확인 결과 또는 오류 표시
            }

            if (preview != null) // 검토할 JSON 유무 확인
            {
                DrawPreview(); // JSON 내용과 행 수 표시
            }
        }

        private void SelectCsv() // 디스크의 CSV 선택
        {
            var directory = string.IsNullOrEmpty(csvPath) ? string.Empty : Path.GetDirectoryName(csvPath); // 이전 원본 폴더를 선택 창의 시작 위치로 사용
            var selected = EditorUtility.OpenFilePanel("Google Sheets CSV 선택", directory, "csv"); // 로컬 CSV 선택 열기
            if (!string.IsNullOrEmpty(selected)) // 파일 선택 취소 여부 확인
            {
                csvPath = selected; // 선택한 파일 경로 보관
                ResetPreview(); // 이전 CSV의 결과 제거
            }
        }

        private void ResetPreview() // 원본이나 표가 변경된 뒤 검토 상태 초기화
        {
            preview = null; // 저장 대기 중인 이전 결과 제거
            status = null; // 이전 작업 결과 안내 제거
            previewScroll = Vector2.zero; // 새 결과를 처음부터 표시
        }

        private void BuildPreview() // 현재 원본의 JSON 생성
        {
            ResetPreview(); // 재검토 실패 시 이전 결과 저장 방지
            try // 원본 읽기와 변환 오류 처리 범위
            {
                preview = GammaDataExport.ConvertFile(csvPath, table); // 원본 검증 후 저장할 JSON 확보
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or FormatException or SerializationException) // 변환 과정의 파일 및 형식 오류
            {
                status = exception.Message; // 읽기 실패 원인 또는 원본 행 정보
                statusType = MessageType.Error; // 오류 표시 지정
            }
        }

        private void DrawPreview() // 검토용 행 수와 JSON 일부 렌더링
        {
            var truncated = preview.Json.Length > PreviewLength; // 큰 내보내기인지 확인
            var text = truncated ? preview.Json.Substring(0, PreviewLength) : preview.Json; // 창에서 보여 줄 길이 선택
            EditorGUILayout.LabelField($"변환한 데이터 {preview.RowCount:N0}행", EditorStyles.boldLabel); // 원본 행 수 확인용 집계 표시
            if (truncated) // 미리 보기에서 전체 범위가 보이지 않는 경우 확인
            {
                EditorGUILayout.LabelField("미리 보기는 앞 5,000자를 표시합니다. 저장 시 전체 행을 포함합니다.", EditorStyles.wordWrappedLabel); // 미리 보기 표시 범위 안내
            }

            var style = new GUIStyle(EditorStyles.textArea) // JSON 본문 스타일
            {
                wordWrap = true // 긴 줄의 자동 줄바꿈
            };
            var width = Mathf.Max(100f, position.width - 36f); // 스크롤바와 여백을 뺀 본문 너비
            var height = style.CalcHeight(new GUIContent(text), width); // 검토할 JSON의 전체 표시 높이
            using (var scroll = new EditorGUILayout.ScrollViewScope(previewScroll)) // 읽기 전용 JSON의 스크롤 영역
            {
                previewScroll = scroll.scrollPosition; // 새 스크롤 위치 저장
                EditorGUILayout.SelectableLabel(text, style, GUILayout.Height(height)); // 복사 가능한 읽기 전용 본문 표시
            }
        }

        private void SavePreview() // 검토한 JSON을 StreamingAssets에 반영
        {
            var directory = Path.Combine(Application.streamingAssetsPath, "Data"); // 절대 경로의 데이터 저장 폴더
            var outputPath = Path.Combine(directory, preview.FileName); // 선택한 표의 최종 출력 경로
            if (File.Exists(outputPath) && !EditorUtility.DisplayDialog("기존 JSON 교체", $"{preview.FileName}을(를) 검토한 {preview.RowCount:N0}행으로 교체합니다.", "교체", "취소")) // 기존 결과의 교체 확인
            {
                return; // 취소한 교체 건너뛰기
            }

            try // JSON 저장과 Unity 파일 갱신 처리 범위
            {
                GammaDataExport.Save(directory, preview); // 검토 결과 전체 저장
                AssetDatabase.Refresh(); // Unity 프로젝트에 새 JSON 반영
                status = $"{preview.FileName}에 {preview.RowCount:N0}행을 저장했습니다."; // 실제 저장한 파일과 행 수 표시
                statusType = MessageType.Info; // 완료 안내 지정
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) // 출력 폴더 또는 파일 쓰기 실패
            {
                status = exception.Message; // 저장 실패 원인 표시
                statusType = MessageType.Error; // 오류 표시 지정
            }
        }
    }
}
