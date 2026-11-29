using System.IO; // 출력 경로와 디렉터리 처리
using System.Linq; // 활성 씬 선택
using UnityEditor; // 유니티 에디터 빌드 API
using UnityEditor.Build; // 빌드 실패 예외
using UnityEditor.Build.Reporting; // 빌드 결과 상태
using UnityEngine; // 프로젝트 경로와 로그

namespace ProjectGamma.Editor // 프로젝트 감마 에디터 영역
{ // 에디터 영역 시작
    public static class DevelopmentBuild // 개발 빌드 진입점
    { // 빌드 클래스 시작
        [MenuItem("Project Gamma/Windows 개발 빌드")] // 에디터 메뉴 등록
        public static void BuildWindows() // Windows 개발 빌드 실행
        { // 빌드 메서드 시작
            var scenes = EditorBuildSettings.scenes // 빌드 설정의 씬 목록
                .Where(scene => scene.enabled) // 사용 중인 씬 선별
                .Select(scene => scene.path) // 씬 경로 추출
                .ToArray(); // 빌드용 경로 배열

            if (scenes.Length == 0) // 활성 씬 유무 확인
            { // 씬 누락 처리 시작
                throw new BuildFailedException("빌드 설정에 활성화된 씬이 없습니다."); // 빌드 중단 사유 전달
            } // 씬 누락 처리 끝

            var outputPath = Path.GetFullPath(Path.Combine( // 빌드 출력 절대 경로
                Application.dataPath, "..", "Builds", "Windows", "ProjectGamma.exe")); // 프로젝트 기준 실행 파일 경로
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)); // 빌드 출력 폴더 생성

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions // 플레이어 빌드 실행
            { // 빌드 옵션 시작
                scenes = scenes, // 시작 순서가 반영된 씬 목록
                locationPathName = outputPath, // 실행 파일 출력 위치
                target = BuildTarget.StandaloneWindows64, // Windows 64비트 대상
                options = BuildOptions.Development // 개발 빌드 옵션
            }); // 빌드 결과 저장

            if (report.summary.result != BuildResult.Succeeded) // 성공 여부 확인
            { // 빌드 실패 처리 시작
                throw new BuildFailedException($"Windows 개발 빌드 실패 ({report.summary.result})"); // 빌드 실패 상태 전달
            } // 빌드 실패 처리 끝

            Debug.Log($"Windows 개발 빌드 완료: {report.summary.outputPath}"); // 생성한 실행 파일 위치 표시
        } // 빌드 메서드 끝
    } // 빌드 클래스 끝
} // 에디터 영역 끝
