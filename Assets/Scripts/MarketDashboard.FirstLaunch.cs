using UnityEngine; // 첫 실행 여부 저장과 크기가 다른 화면의 표시
using UnityEngine.EventSystems; // 첫 시작 모달의 키보드 초점
using UnityEngine.UI; // 안내 클릭과 기존 시장 화면 복귀

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 게임 첫 실행의 투자·화면 안내
    {
        private const string LaunchNoticeKey = "ProjectGamma.FirstLaunchNotice.1"; // 같은 안내를 이미 읽은 기기의 저장 키
        private RectTransform launchNoticeOverlay; // 사용자 입력과 첫 시세 틱을 잠시 막는 전체 화면
        private Button launchNoticeButton; // 안내 확인 뒤 실제 방으로 들어가는 조작

        private void BuildFirstLaunchNotice(RectTransform parent) // 지원 언어로 가상 거래와 광과민성 안내 구성
        {
            var shade = Block(parent, "First launch notice", 0, 0, 0, 0, new Color32(5, 9, 18, 239)); // 사용자 확인 전에 주문과 생활 입력을 차단하는 배경
            shade.raycastTarget = true; // 화면 뒤의 기존 조작으로 포인터가 전달되지 않도록 설정
            launchNoticeOverlay = shade.rectTransform; // 전체 모달의 실제 표시 위치
            StretchDisplayArea(launchNoticeOverlay); // 화면 해상도와 화면비 전체에 안내 적용
            var card = Block(launchNoticeOverlay, "First launch notice card", 0, 0, 836, 380, Panel).rectTransform; // 길이가 다른 두 언어의 안내 카드
            card.anchorMin = new Vector2(.5f, .5f); // 화면 중앙의 가로세로 기준 위치
            card.anchorMax = card.anchorMin; // 장치 비율에 무관한 고정 중심
            card.pivot = card.anchorMin; // 중심을 기준으로 양옆의 균등한 여백
            card.anchoredPosition = Vector2.zero; // 원점에 안내 카드 배치
            var english = MarketLocale.IsEnglish; // 새 실행 시 이미 선택한 플레이어 언어 적용
            var title = english ? "Before you play" : "플레이 전 안내"; // 처음 실행할 때 확인하는 안내 제목
            var fiction = english ? "All stocks, news and events in this game are fictional. They are not real investment information or recommendations." : "본 게임의 모든 종목·뉴스·사건은 가상이며, 실제 투자 정보나 투자 권유가 아닙니다."; // 기획서의 가상 시장 고지
            var photosensitive = english ? "Visual effects such as flashes and rapid changes in brightness may affect people with photosensitivity." : "화면 깜박임과 급격한 밝기 변화가 광과민성이 있는 플레이어에게 영향을 줄 수 있습니다."; // 실제 화면 효과에 관한 광과민성 안내
            Label(card, "First launch title", title, 34, 26, 762, 52, 31, Foreground, bold: true); // 실행 언어의 안내 제목 표시
            Label(card, "Fictional market notice", fiction, 34, 109, 762, 66, 23, Foreground); // 거래 이벤트가 가상임을 본문으로 안내
            Label(card, "Photosensitivity notice", photosensitive, 34, 192, 762, 74, 21, Muted); // 별도의 글줄로 시각 효과 확인
            launchNoticeButton = OrderButton(card, "Acknowledge first launch", english ? "Continue" : "확인", 576, 300, 220, 46, ActiveRow, AcknowledgeFirstLaunch); // 처음 상태를 확인하고 게임으로 이동
            launchNoticeButton.navigation = new Navigation // 뒤쪽 장면으로 초점이 넘어가지 않도록 제한
            {
                mode = Navigation.Mode.None // 안내 확인 외의 자동 초점 이동 차단
            };
            var open = PlayerPrefs.GetInt(LaunchNoticeKey, 0) == 0; // 같은 안내를 기존 실행에서 읽었는지 확인
            launchNoticeOverlay.gameObject.SetActive(open); // 새 프로필의 첫 시작에서만 안내 표시
            if (open) // 읽을 수 있는 상태에서 시장 시간을 잠시 정지
            {
                marketSession.SetSaveMenuPaused(true); // 첫 거래일의 09시 진행을 안내 확인까지 보존
                EventSystem.current?.SetSelectedGameObject(launchNoticeButton.gameObject); // 키보드로 바로 확인할 수 있는 상태
            }
        }

        private void AcknowledgeFirstLaunch() // 사용자 확인을 기억하고 같은 첫 거래일을 시작
        {
            PlayerPrefs.SetInt(LaunchNoticeKey, 1); // 읽은 첫 실행 안내의 버전 저장
            PlayerPrefs.Save(); // 갑작스러운 종료 전에도 확인 기록 반영
            launchNoticeOverlay.gameObject.SetActive(false); // 확인한 안내 모달을 닫기
            marketSession.SetSaveMenuPaused(false); // 실제로 대기 중인 첫 09시 시계 재개
            var target = roomMonitor != null ? roomMonitor : stockRows[selectedIndex]; // 씬 구성이 방 또는 투자 전용인지에 맞춘 입구
            EventSystem.current?.SetSelectedGameObject(target.gameObject); // 사용자가 조작할 기존 입구에 초점 복원
        }

        private bool HandleFirstLaunchInput() => launchNoticeOverlay != null && launchNoticeOverlay.gameObject.activeSelf; // 안내를 읽는 동안 방과 차트 단축키 우선 차단
    }
}
