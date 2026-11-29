using UnityEngine; // 투자 창의 UI 위치와 색상
using UnityEngine.UI; // 브라우저형 상단 조작 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 방과 함께 열리는 투자 화면
    {
        private const float BrowserTitleHeight = 48f; // 투자 창 상단 탭 영역 높이
        private const float BrowserButtonWidth = 48f; // 제목 줄 조작 버튼의 공통 클릭 너비
        private const float InvestmentFadeSeconds = 0.3f; // 방과 투자 화면의 전환 시간
        private const float BrowserIconSize = 20f; // 최대화·복원·닫기 이미지의 공통 표시 크기
        private static readonly Color32 BrowserBar = new Color32(32, 38, 49, 255); // 탭과 창 조작의 배경색
        private static readonly Color32 BrowserTab = new Color32(46, 57, 73, 255); // 현재 열린 투자 탭의 배경색
        [SerializeField] private Sprite maximizeWindowSprite; // 일반 창의 최대화 이미지
        [SerializeField] private Sprite restoreWindowSprite; // 최대화된 창의 원래 크기 이미지
        [SerializeField] private Sprite closeWindowSprite; // 투자 창 닫기 이미지
        private RectTransform investmentOverlay; // 배경 차단막과 투자 창 영역
        private CanvasGroup investmentWindowInput; // 투자 창의 투명도와 입력 허용
        private RectTransform investmentWindow; // 창 테두리 및 투자 화면 배치 기준
        private RectTransform investmentContent; // 시세와 주문을 보여 주는 기존 대시보드
        private Image maximizeIcon; // 창 크기에 따라 바뀌는 버튼 이미지
        private bool investmentMaximized; // 투자 창의 최대화 여부
        private Vector2 lastInvestmentBounds; // 직전 창 배치의 게임 화면 크기
        private Vector2 restoredPosition; // 최대화 전 일반 창의 위치

        private void BuildInvestmentWindow(RectTransform full, RectTransform dashboard) // 기존 대시보드를 브라우저형 창에 연결
        {
            var shade = Block(full, "Investment overlay", 0, 0, 0, 0, new Color32(9, 14, 22, 150)); // 방 배경을 어둡게 표시하는 차단막
            shade.raycastTarget = true; // 창 밖 클릭이 뒤의 모니터까지 전달되지 않도록 처리
            investmentOverlay = shade.rectTransform; // 전체 캔버스로 확장할 배경 영역
            investmentWindowInput = shade.gameObject.AddComponent<CanvasGroup>(); // 화면 전환 중의 입력과 투명도 연결
            investmentWindowInput.alpha = showingRoom ? 0f : 1f; // 시작 화면을 즉시 표시
            investmentOverlay.anchorMin = Vector2.zero; // 차단막의 왼쪽 아래 앵커
            investmentOverlay.anchorMax = Vector2.one; // 차단막의 오른쪽 위 앵커
            investmentOverlay.offsetMin = Vector2.zero; // 화면 왼쪽 아래 여백 제거
            investmentOverlay.offsetMax = Vector2.zero; // 화면 오른쪽 위 여백 제거
            investmentWindow = Block(investmentOverlay, "Investment browser window", 0, 0, 0, 0, Border).rectTransform; // 떠 있는 창의 테두리
            var center = new Vector2(0.5f, 0.5f); // 일반 크기 창의 화면 중앙 기준점
            investmentWindow.anchorMin = center; // 브라우저 창의 최소 앵커
            investmentWindow.anchorMax = center; // 브라우저 창의 최대 앵커
            investmentWindow.pivot = center; // 브라우저 창 자체의 중앙 기준점
            investmentWindow.anchoredPosition = Vector2.zero; // 화면 가운데 배치

            var viewport = Block(investmentWindow, "Investment viewport", 0, 0, 0, 0, Background).rectTransform; // 투자 본문의 배경과 좌표
            viewport.anchorMin = Vector2.zero; // 본문 왼쪽 아래 앵커
            viewport.anchorMax = Vector2.one; // 본문 오른쪽 위 앵커
            viewport.offsetMin = Vector2.one; // 왼쪽과 아래쪽 테두리 노출
            viewport.offsetMax = new Vector2(-1f, -BrowserTitleHeight); // 오른쪽 테두리와 탭 영역 확보
            investmentContent = dashboard; // 기존 시장 화면 재사용
            investmentContent.SetParent(viewport, false); // 기존 화면 크기를 유지한 채 창 안으로 이동
            BuildInvestmentTitleBar(); // 상단 탭과 창 조작 배치
            LayoutInvestmentWindow(); // 최초 크기 계산
            SetInvestmentWindowVisible(!showingRoom); // 방을 먼저 표시하는 시작 상태 반영
        }

        private void SetInvestmentWindowVisible(bool show) // 시각 효과와 독립적인 투자 창 입력 전환
        {
            investmentWindowInput.interactable = show; // 현재 화면만 키보드 조작 허용
            investmentWindowInput.blocksRaycasts = show; // 창을 닫으면 방의 클릭을 바로 허용
            investmentOverlay.gameObject.SetActive(show || investmentWindowInput.alpha > 0f); // 전환이 끝날 때까지 창 표시
        }

        private void UpdateInvestmentTransition() // 실시간 기준의 짧은 투자 창 페이드
        {
            if (!investmentOverlay.gameObject.activeSelf) // 이미 사라진 투자 창의 갱신 여부
            {
                return; // 숨겨진 투자 창은 추가 갱신 생략
            }
            var targetAlpha = showingRoom ? 0f : 1f; // 현재 화면에 맞는 최종 투명도
            investmentWindowInput.alpha = Mathf.MoveTowards(investmentWindowInput.alpha, targetAlpha, Time.unscaledDeltaTime / InvestmentFadeSeconds); // 배속과 무관한 화면 전환
            if (showingRoom && investmentWindowInput.alpha <= 0f) // 방으로 완전히 돌아온 상태 확인
            {
                investmentOverlay.gameObject.SetActive(false); // 전환이 끝난 투자 창 숨김
            }
        }

        private void BuildInvestmentTitleBar() // 투자 탭과 오른쪽 창 조작 배치
        {
            var bar = Block(investmentWindow, "Investment browser title bar", 1, 1, 0, BrowserTitleHeight - 1f, BrowserBar).rectTransform; // 브라우저형 상단 배경
            bar.anchorMax = Vector2.one; // 창 너비에 맞게 오른쪽으로 확장
            bar.offsetMax = new Vector2(-1f, -1f); // 오른쪽과 위쪽 테두리 노출
            bar.GetComponent<Image>().raycastTarget = true; // 제목 줄에서 마우스 끌기 허용
            bar.gameObject.AddComponent<InvestmentWindowDrag>().Bind(investmentOverlay, investmentWindow, MoveInvestmentWindow); // 투자 창의 이동 입력 연결
            var tab = Block(bar, "Investment browser tab", 12, 8, 200, 38, BrowserTab).rectTransform; // 열린 투자 탭 표시
            Block(tab, "Investment tab indicator", 13, 11, 3, 16, Accent); // 활성 탭을 구분하는 강조선
            Label(tab, "Investment tab title", "투자 화면", 26, 0, 167, 38, 17, Foreground, bold: true); // 현재 열린 화면 이름
            var controlsWidth = roomMonitor == null ? BrowserButtonWidth : BrowserButtonWidth * 2f; // 사용할 수 있는 창 조작의 너비
            var controls = Block(bar, "Investment browser controls", 0, 0, controlsWidth, BrowserTitleHeight - 1f, BrowserBar).rectTransform; // 상단 오른쪽 조작 묶음
            controls.anchorMin = Vector2.one; // 조작을 오른쪽 위에 고정하는 최소 앵커
            controls.anchorMax = Vector2.one; // 조작을 오른쪽 위에 고정하는 최대 앵커
            controls.pivot = Vector2.one; // 오른쪽 위를 기준으로 배치
            controls.anchoredPosition = Vector2.zero; // 창 오른쪽 끝에 맞춤
            maximizeIcon = InvestmentTitleButton(controls, "투자 창 최대화", maximizeWindowSprite, 0, BrowserTab, ToggleInvestmentSize); // 최대화와 원래 크기를 나타내는 이미지
            if (roomMonitor != null) // 닫아서 돌아갈 플레이어 방이 있는 경우 확인
            {
                InvestmentTitleButton(controls, "투자 창 닫기", closeWindowSprite, BrowserButtonWidth, new Color32(186, 52, 65, 255), () => ShowRoom(true)); // 투자 창을 닫고 방으로 이동
            }
        }

        private Image InvestmentTitleButton(RectTransform parent, string name, Sprite sprite, float x, Color hover, System.Action click) // 같은 크기의 클릭 영역과 이미지 생성
        {
            var button = ActionButton(parent, name, x, 0, BrowserButtonWidth, BrowserTitleHeight - 1f, Color.white, click); // 클릭과 키보드 처리 재사용
            var colors = button.colors; // 기본 클릭 전환 설정
            colors.normalColor = BrowserBar; // 평상시 상단 배경과 일치
            colors.highlightedColor = hover; // 마우스로 창 조작 선택 시 강조
            colors.selectedColor = hover; // 키보드 포커스에 같은 강조색 적용
            colors.pressedColor = Color.Lerp(hover, Color.black, 0.2f); // 누르는 동안 진한 색으로 표시
            button.colors = colors; // 조작 상태별 색상 연결
            var icon = Place<Image>((RectTransform)button.transform, "Window icon", 0, 0, BrowserIconSize, BrowserIconSize); // 투명 이미지의 공통 표시 영역
            var center = new Vector2(0.5f, 0.5f); // 버튼과 이미지의 중앙 기준점
            icon.rectTransform.anchorMin = center; // 버튼 중앙의 최소 앵커
            icon.rectTransform.anchorMax = center; // 버튼 중앙의 최대 앵커
            icon.rectTransform.pivot = center; // 이미지 중앙의 기준점
            icon.rectTransform.anchoredPosition = Vector2.zero; // 이미지와 버튼의 중앙 정렬
            icon.sprite = sprite; // 최대화·복원·닫기 그림 연결
            icon.color = Foreground; // 제목 줄의 공통 밝은 아이콘 색
            icon.raycastTarget = false; // 전체 버튼에서 포인터 입력 처리
            return icon; // 크기 전환 시 그림을 교체할 참조
        }

        private void ToggleInvestmentSize() // 최대화 버튼으로 창 크기 전환
        {
            investmentMaximized = !investmentMaximized; // 일반 크기와 최대 크기 상태 전환
            maximizeIcon.sprite = investmentMaximized ? restoreWindowSprite : maximizeWindowSprite; // 현재 선택할 수 있는 다음 동작의 이미지
            LayoutInvestmentWindow(); // 선택한 크기를 즉시 반영
        }

        private void LayoutInvestmentWindow() // 창 크기와 기존 투자 UI 비율 계산
        {
            lastInvestmentBounds = investmentOverlay.rect.size; // 기준이 되는 현재 게임 화면 크기
            var contentSize = investmentContent.sizeDelta; // 기존 대시보드의 고정 설계 크기
            var frameInsets = new Vector2(2f, BrowserTitleHeight + 1f); // 테두리와 탭을 위해 남겨 둘 공간
            var windowedBounds = lastInvestmentBounds - new Vector2(96f, 64f); // 기본 창 주변에 보이는 방 영역
            var windowedContent = windowedBounds - frameInsets; // 기본 창 안에서 사용할 수 있는 대시보드 크기
            var windowedScale = Mathf.Min(0.9f, windowedContent.x / contentSize.x, windowedContent.y / contentSize.y); // 대시보드 비율을 보존하는 기본 창 배율
            investmentWindow.sizeDelta = investmentMaximized ? lastInvestmentBounds : contentSize * windowedScale + frameInsets; // 최대화 또는 방 위 기본 창 크기
            var viewportSize = investmentWindow.sizeDelta - frameInsets; // 탭 아래의 실제 대시보드 영역
            var contentScale = Mathf.Min(viewportSize.x / contentSize.x, viewportSize.y / contentSize.y); // 본문이 잘리지 않는 균일 배율
            investmentContent.localScale = new Vector3(contentScale, contentScale, 1f); // 차트와 버튼에 같은 비율 적용
            if (investmentMaximized) // 게임 화면 전체로 확장되는 상태 확인
            {
                investmentWindow.anchoredPosition = Vector2.zero; // 최대화된 창을 화면 가운데 정렬
            }
            else // 일반 창의 위치 또는 복원 위치
            {
                MoveInvestmentWindow(restoredPosition); // 변경된 화면 크기에 맞춰 이전 위치 복원
            }
        }

        private void MoveInvestmentWindow(Vector2 nextPosition) // 제목 줄 끌기 및 복원 위치 제한
        {
            if (investmentMaximized) // 전체 크기에서는 창이 고정된 상태
            {
                return; // 일반 창의 위치 보존
            }
            var extent = Vector2.Max(Vector2.zero, (lastInvestmentBounds - investmentWindow.sizeDelta) * 0.5f); // 창 전체가 화면 안에 남는 이동 범위
            restoredPosition = new Vector2(Mathf.Clamp(nextPosition.x, -extent.x, extent.x), Mathf.Clamp(nextPosition.y, -extent.y, extent.y)); // 가로·세로 경계 적용
            investmentWindow.anchoredPosition = restoredPosition; // 화면에 이동한 위치 표시
        }
    }
}
