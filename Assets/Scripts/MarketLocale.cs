using System; // 저장 파일 접근 예외 처리
using System.IO; // Unity에 포함한 언어 데이터 위치
using UnityEngine; // 플레이어 언어 설정과 배포 문서 읽기

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal static class MarketLocale // 앱 전체가 공유하는 번역표와 선택 언어
    {
        internal const string PreferenceKey = "ProjectGamma.Language"; // 화면 효과와 분리한 기기별 언어 설정 키
        private static GameLocalization catalog = GameLocalization.Empty; // 기본 언어 화면을 유지할 공통 번역표
        private static GameLanguage selected; // 현재 화면에 즉시 적용하는 선택 언어
        private static bool loaded; // 파일 반복 읽기를 막는 번역표 초기화 상태
        internal static bool Available => catalog.Count > 0; // 설정에서 활성화할 실제 언어 데이터 여부
        internal static bool IsEnglish => selected == GameLanguage.English; // 거래 정보 표시에 쓰는 현재 언어

        internal static void Initialize() // 투자 화면 생성 전에 파일과 기존 언어 설정 준비
        {
            if (!loaded) // 처음 씬에서만 같은 데이터 파일을 실제로 읽음
            {
                loaded = true; // 화면을 새로 열어도 같은 언어 정보 사용
                try // 없는 배포 파일이나 파싱 문제가 있어도 게임 화면 유지
                {
                    var path = Path.Combine(Application.streamingAssetsPath, "Data", "localization.csv"); // Windows 게임 빌드에 포함된 언어표 위치
                    catalog = GameLocalization.Parse(File.ReadAllText(path)); // CRC나 거래 기록을 건드리지 않는 UI 언어 데이터
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException) // 읽기 권한이나 CSV 문제에서 기본 표현 유지
                {
                    Debug.LogWarning("번역 데이터를 불러오지 못했습니다. " + error.Message); // 누락 또는 손상 파일의 개발 로그
                }
            }
            selected = Available && PlayerPrefs.GetInt(PreferenceKey, 0) == (int)GameLanguage.English ? GameLanguage.English : GameLanguage.Korean; // 유효한 저장 값만 재실행 때 영어로 복원
        }

        internal static void Select(GameLanguage language) // 설정 버튼에 연결한 언어 변경과 저장
        {
            var next = language == GameLanguage.English && Available ? GameLanguage.English : GameLanguage.Korean; // 배포한 언어가 없거나 잘못된 값의 한국어 복원
            if (selected == next) // 같은 상태에서 불필요한 설정 쓰기 방지
            {
                return; // 현재 언어의 게임 화면 유지
            }
            selected = next; // 지금 다시 그리는 모든 화면에 반영
            PlayerPrefs.SetInt(PreferenceKey, (int)next); // 같은 기기의 다음 앱 실행에 사용할 언어 기록
            PlayerPrefs.Save(); // 씬 이동이나 게임 종료 전에도 설정 보존
        }

        internal static string Text(string key, string korean) => IsEnglish ? catalog.Get(key, selected, korean) : korean ?? string.Empty; // 원래 한국어 화면과 같은 명시 키의 영어 표시
        internal static string Literal(string value) => catalog.Literal(value, selected); // 기존 고정 화면 문구의 정확한 번역
        internal static string Format(string key, string korean, params (string Name, object Value)[] arguments) => catalog.Format(key, selected, korean, arguments); // 시간이 들어가는 공통 화면 문구 조립
        internal static string Article(string id, string correctionOf, string part, string korean) => catalog.Article(id, correctionOf, part, selected, korean); // 기사 저장 데이터와 무관한 현재 표시 언어
    }
}
