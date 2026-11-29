using System; // 경로 시각과 빌드용 심볼 배열
using System.IO; // 실제 데이터와 빌드 출력 위치 확인
using System.Linq; // 활성 씬과 데이터 바이트 비교
using UnityEditor; // Unity Windows 플레이어 빌드 API
using UnityEditor.Build; // 빌드 실패와 플랫폼 심볼 검사
using UnityEditor.Build.Reporting; // Windows 빌드 결과 확인
using UnityEngine; // 프로젝트 자산 경로와 완료 로그

namespace ProjectGamma.Editor // 프로젝트 감마 빌드 도구 영역
{
    public static class ReleaseBuild // 에디터와 배치 실행용 Windows 빌드 진입점
    {
        private const string DemoDefine = "GAMMA_DEMO"; // 데모 플레이어에만 전달할 컴파일 심볼
        private const string PlayerName = "ProjectGamma.exe"; // 같은 제품 저장 경로를 쓰는 실행 파일
        private static readonly string[] RequiredData = // Windows 런타임과 콘텐츠 검증에 사용할 실제 데이터
        {
            "news.json", "events.json", "event_chains.json", "stocks.json", // 시장·뉴스에서 사용하는 일반 및 연속 자료
            "places.json", "items.json", "life_events.json", "choice_events.json", // 생활·선택 콘텐츠와 외출·아이템 자료
            "localization.csv" // Windows에서 실제로 읽는 한국어·영어 콘텐츠
        };

        [MenuItem("Project Gamma/Windows 데모 빌드")] // 로컬에서만 만드는 Windows 데모 메뉴
        public static void BuildWindowsDemo() => BuildWindows(demo: true); // 배치 모드에서 호출할 데모 빌드

        [MenuItem("Project Gamma/Windows 본편 릴리스 빌드")] // 로컬 Windows 본편 메뉴
        public static void BuildWindowsRelease() => BuildWindows(demo: false); // 배치 모드에서 호출할 본편 빌드

        private static void BuildWindows(bool demo) // 공통 설정과 결과 검증을 한 번에 적용
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) // 실제 Windows 컴파일 설정으로 열린 프로젝트 확인
            {
                throw new BuildFailedException("Windows x64 빌드 대상으로 전환하십시오. 명령행 옵션은 -buildTarget Win64 입니다."); // 다른 플랫폼의 에셋과 설정 혼입 방지
            }
            var globalDefines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone).Split(';'); // 저장된 전역 스탠드얼론 컴파일 심볼
            if (globalDefines.Any(symbol => symbol.Trim() == DemoDefine)) // 데모가 본편이나 에디터에 전파될 수 있는 설정 확인
            {
                throw new BuildFailedException("전역 스크립트 심볼 GAMMA_DEMO를 제거하십시오. 데모 빌드에서 자동 지정합니다."); // 빌드 옵션에서만 데모 모드 사용
            }
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(); // 기존에 설정한 활성 씬과 시작 순서
            if (scenes.Length == 0) // 실행에 사용할 시작 씬이 있는지 확인
            {
                throw new BuildFailedException("빌드 설정에 활성화된 씬이 없습니다."); // 빈 플레이어 생성 방지
            }
            var sourceData = Path.Combine(Application.dataPath, "StreamingAssets", "Data"); // Unity가 실제 패키지에 넣는 원본 폴더
            var dataFiles = RequiredData.ToDictionary(name => name, name => ReadRequiredData(sourceData, name)); // 빌드 시작 시점의 실제 콘텐츠 사본
            var edition = demo ? "WindowsDemo" : "WindowsRelease"; // 기존 Windows 개발 출력과 분리된 실행 종류
            var buildId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8); // 이전 파일을 섞지 않는 고유 후보 폴더
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", edition, buildId)); // 한 번의 빌드만 담는 Windows 로컬 폴더
            Directory.CreateDirectory(folder); // 고정된 빌드 범위 안에 후보 기록 공간 생성
            var output = Path.Combine(folder, PlayerName); // Unity가 실제 플레이어를 작성하는 위치
            var options = new BuildPlayerOptions // Windows 대상과 플레이어에 전달하는 빌드 옵션
            {
                scenes = scenes, // 기존 씬 설정과 시작 순서 사용
                locationPathName = output, // 다른 빌드와 공유하지 않는 실행 파일
                target = BuildTarget.StandaloneWindows64, // 64비트 Windows 플레이어
                targetGroup = BuildTargetGroup.Standalone, // Windows 독립 실행형 컴파일 설정
                options = BuildOptions.None, // 개발 연결과 스크립트 디버깅 없는 빌드
                extraScriptingDefines = demo ? new[] { DemoDefine } : Array.Empty<string>() // 데모에만 적용되는 플레이어 컴파일 심볼
            };
            var report = BuildPipeline.BuildPlayer(options); // 지정한 실행 종류의 로컬 빌드 생성
            if (report.summary.result != BuildResult.Succeeded || !File.Exists(output)) // Unity가 보고한 성공과 실제 실행 파일 대조
            {
                throw new BuildFailedException($"Windows 빌드 실패 ({report.summary.result})"); // 불완전한 후보 배포 차단
            }
            var packagedData = Path.Combine(folder, Path.GetFileNameWithoutExtension(PlayerName) + "_Data", "StreamingAssets", "Data"); // 실제 실행 파일이 읽는 포함 데이터 폴더
            foreach (var file in dataFiles) // 원본 스냅샷과 출력 데이터 8개 대조
            {
                if (!ReadRequiredData(packagedData, file.Key).SequenceEqual(file.Value)) // 누락 외에도 다른 버전의 자료가 섞였는지 확인
                {
                    throw new BuildFailedException($"패키지 시장 데이터 불일치 {file.Key}"); // 콘텐츠가 달라진 후보 표시
                }
            }
            Debug.Log($"Windows {edition} 빌드 완료 {output} · 데이터 {dataFiles.Count}개 일치"); // 배포 준비 도구에 넘길 정확한 후보 경로
        }

        private static byte[] ReadRequiredData(string directory, string name) // 원본과 결과의 필수 데이터 존재 확인
        {
            var path = Path.Combine(directory, name); // 실제 빌드 데이터 경로
            if (!File.Exists(path)) // 필수 StreamingAssets가 비어 있는 후보 차단
            {
                throw new BuildFailedException($"필수 StreamingAssets 누락 {path}"); // 실제 누락 경로 표시
            }
            var bytes = File.ReadAllBytes(path); // 변환 없이 직접 비교할 자료
            if (bytes.Length == 0) // 빈 데이터 파일에 대한 구조 검사
            {
                throw new BuildFailedException($"필수 StreamingAssets 내용 없음 {path}"); // 정상 자료가 반입될 때까지 중단
            }
            return bytes; // 원본 또는 후보 데이터 사본
        }
    }
}
