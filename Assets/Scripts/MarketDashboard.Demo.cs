using UnityEngine; // 전체 화면과 종료 이벤트
using UnityEngine.EventSystems; // 마감 화면 키보드 초점
using UnityEngine.UI; // 조작 버튼과 안내 텍스트

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 데모 마감 안내와 독립된 입력 제한
    {
        private RectTransform demoLimitOverlay; // 기존 플레이 입력을 가리는 체험 완료 화면
        private Text demoHandoffNotice; // 본편에서 읽을 저장 작업의 실제 상태
        private Button demoSaveMenu; // 기존 저장 및 불러오기 화면 진입
        private Button demoRetrySave; // 처음 저장이 실패한 경우 재시도
        private Button demoExit; // 데모 종료와 일반 자동 저장

        private void BuildDemoLimit(RectTransform full) // 데모 플레이어용 마감 화면 구성
        {
            var shield = Block(full, "Demo closing overlay", 0, 0, 0, 0, new Color32(5, 10, 18, 235)); // 게임 조작을 가리는 화면 전체 배경
            shield.raycastTarget = true; // 마감 배경 뒤의 마우스 입력 방지
            demoLimitOverlay = shield.rectTransform; // 마감 안내가 켜질 전체 화면 영역
            demoLimitOverlay.anchorMin = Vector2.zero; // 배경의 아래 왼쪽 화면 경계
            demoLimitOverlay.anchorMax = Vector2.one; // 배경의 위 오른쪽 화면 경계
            demoLimitOverlay.offsetMin = Vector2.zero; // 화면과 같은 왼쪽 및 아래 여백
            demoLimitOverlay.offsetMax = Vector2.zero; // 화면과 같은 오른쪽 및 위 여백
            var panel = Block(demoLimitOverlay, "Demo closing panel", 0, 0, 710, 290, Panel).rectTransform; // 해상도에 맞춰 가운데 보이는 안내
            panel.anchorMin = new Vector2(0.5f, 0.5f); // 내용 영역의 가운데 기준점
            panel.anchorMax = panel.anchorMin; // 창 크기와 무관한 중심 정렬
            panel.pivot = panel.anchorMin; // 패널에서 화면 중심과 맞출 위치
            panel.anchoredPosition = Vector2.zero; // 화면 정중앙에 위치 배치
            Label(panel, "Demo closing title", "21거래일 데모 완료", 36, 26, 638, 54, 33, Foreground, bold: true); // 실제 체험 기간 종료 안내
            demoHandoffNotice = Label(panel, "Demo handoff status", "", 36, 96, 638, 94, 23, Foreground); // 실제 기록 결과와 본편에서의 계속하기 안내
            demoSaveMenu = OrderButton(panel, "Demo saves", "저장 메뉴", 36, 210, 170, 48, ActiveRow, OpenSaveMenu); // 이전 기록을 보거나 수동 저장할 조작
            demoRetrySave = OrderButton(panel, "Demo retry handoff", "인계 저장 재시도", 227, 210, 216, 48, Row, marketSession.SaveDemoHandoff); // 파일 쓰기 실패를 복구할 조작
            demoExit = OrderButton(panel, "Exit demo", "종료", 511, 210, 163, 48, Row, () => Application.Quit()); // 실제 데모 종료
            demoLimitOverlay.gameObject.SetActive(false); // 플레이 도중에는 상태와 조작을 숨김
        }

        private bool HandleDemoLimit() // 체험 마감의 안내 및 입력 제한 관리
        {
            if (demoLimitOverlay == null) // 본편 화면에서는 별도 처리가 없는지 확인
            {
                return false; // 기존 본편 입력 계속 처리
            }
            if (!campaign.IsDemoLimitReached) // 마감 전 진행을 불러오거나 실제 캠페인 종료 여부 확인
            {
                demoLimitOverlay.gameObject.SetActive(false); // 마감에서만 보이던 안내 숨김
                return false; // 기존 방 또는 시장 입력 처리
            }
            if (!demoLimitOverlay.gameObject.activeSelf) // 첫 마감 처리 및 저장 메뉴를 닫은 경우 확인
            {
                demoLimitOverlay.gameObject.SetActive(true); // 마감 안내·버튼과 배경 클릭 차단 표시
                demoLimitOverlay.SetAsLastSibling(); // 기존 게임 팝업 위에 마감 안내 배치
                EventSystem.current?.SetSelectedGameObject(demoSaveMenu.gameObject); // 게임의 이전 조작 대신 안전한 마감 메뉴에 초점 이동
            }
            var saved = marketSession.DemoHandoffSaved; // 대기 상태 대신 마지막 호출에서 확인한 파일 결과
            demoHandoffNotice.text = saved ? "마감 진행을 저장했습니다.\n본편의 저장 메뉴에서 ‘데모 이어하기’를 선택하세요." : "인계 저장을 완료하지 못했습니다.\n인계 저장 재시도 버튼으로 다시 저장하세요."; // 실제 쓰기 결과와 다음 조작 안내
            var candidate = saved ? demoExit : demoRetrySave; // 저장이 성공한 뒤에는 불필요한 재시도 선택 제외
            demoSaveMenu.navigation = DemoMenuNavigation(demoExit, candidate); // 현재 조작만 도는 좌우 이동
            demoRetrySave.navigation = DemoMenuNavigation(demoSaveMenu, demoExit); // 파일 저장을 다시 시도할 때의 좌우 이동
            demoExit.navigation = DemoMenuNavigation(saved ? demoSaveMenu : demoRetrySave, demoSaveMenu); // 종료에서 다시 저장 메뉴로 이동
            if (saved && demoRetrySave.gameObject.activeSelf && EventSystem.current?.currentSelectedGameObject == demoRetrySave.gameObject) // 저장 성공으로 사라질 버튼에 초점이 있는지 확인
            {
                EventSystem.current.SetSelectedGameObject(demoSaveMenu.gameObject); // 다른 게임 화면으로 빠지지 않도록 초점 이동
            }
            demoRetrySave.gameObject.SetActive(!saved); // 인계 파일 생성 실패 중에만 재시도 노출
            return true; // 게임의 방·거래 화면 단축키 차단
        }

        private static Navigation DemoMenuNavigation(Button previous, Button next) => new Navigation // 전면 마감 화면 버튼 안에서만 이동
        {
            mode = Navigation.Mode.Explicit, // 숨은 게임 버튼의 자동 연결 차단
            selectOnLeft = previous, // 왼쪽의 현재 사용 가능한 조작
            selectOnRight = next, // 오른쪽의 현재 사용 가능한 조작
            selectOnUp = previous, // 위 방향으로 이전 조작 선택
            selectOnDown = next // 아래 방향으로 다음 조작 선택
        };
    }
}
