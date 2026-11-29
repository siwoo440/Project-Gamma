using UnityEngine; // 표시 영역의 좌표와 클리핑
using UnityEngine.EventSystems; // 키보드 선택의 스크롤 위치 추적
using UnityEngine.UI; // 투자 화면과 기사 본문의 스크롤바

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자 화면 확대와 뉴스 읽기 영역
    {
        private ScrollRect investmentBodyScroll; // 해상도에 따라 넘치는 투자 화면의 스크롤
        private RectTransform investmentClip; // 실제로 보이는 투자 창의 본문 사각형
        private Scrollbar investmentHorizontalBar; // 확대 중 주문 패널까지 이동할 가로 막대
        private Scrollbar investmentVerticalBar; // 확대 중 뉴스와 정산 조작까지 이동할 세로 막대
        private ScrollRect articleScroll; // 글자 확대 후 전체 기사를 읽는 세로 영역
        private GameObject lastScrolledSelection; // 스크롤하면서도 유지해야 할 키보드 선택
        private readonly Vector3[] focusCorners = new Vector3[4]; // 키보드 조작 위치의 실제 좌표 재사용

        private void BuildInvestmentScrolling(RectTransform viewportShell, RectTransform dashboard) // 기존 투자 본문 안에 마스크와 이동 막대 연결
        {
            var clipped = Block(viewportShell, "Investment viewport clip", 0, 0, 0, 0, Background); // 스크롤 영역 전체의 마우스 입력 배경
            clipped.raycastTarget = true; // 차트 사이 공간에서도 스크롤을 전달
            investmentClip = clipped.rectTransform; // 창 높이에 따라 늘어나는 클리핑 기준
            StretchDisplayArea(investmentClip); // 뷰포트 셸을 가득 채우는 앵커
            investmentClip.gameObject.AddComponent<RectMask2D>(); // 화면 밖 본문과 클릭 대상 잘라내기
            dashboard.SetParent(investmentClip, false); // 같은 레이아웃 전체를 한 스크롤 콘텐츠에 배치
            investmentBodyScroll = viewportShell.gameObject.AddComponent<ScrollRect>(); // 기존 창 바로 아래의 확대 조작 추가
            investmentBodyScroll.viewport = investmentClip; // 격리된 가로·세로 보이는 범위
            investmentBodyScroll.content = dashboard; // 투자·상세 조회·정산이 공통 이동
            investmentBodyScroll.movementType = ScrollRect.MovementType.Clamped; // 표시 콘텐츠 끝에서 추가 이동 제한
            investmentBodyScroll.inertia = false; // 조작을 끝낼 때 글자가 계속 미끄러지는 현상 방지
            investmentBodyScroll.scrollSensitivity = 30f; // 휠 한 칸의 읽기 위치 이동 거리
            investmentHorizontalBar = DisplayScrollbar(viewportShell, "Investment horizontal scrollbar", horizontal: true); // 좌우로 이동하는 넓은 트랙
            investmentVerticalBar = DisplayScrollbar(viewportShell, "Investment vertical scrollbar", horizontal: false); // 위아래로 이동하는 넓은 트랙
            investmentBodyScroll.horizontalScrollbar = investmentHorizontalBar; // 실제 투자 콘텐츠의 가로 위치 연결
            investmentBodyScroll.verticalScrollbar = investmentVerticalBar; // 실제 투자 콘텐츠의 세로 위치 연결
        }

        private void LayoutInvestmentScrolling(InvestmentWindowLayout layout) // 확대 배율과 스크롤바가 차지할 공간 적용
        {
            var bottom = layout.ShowHorizontal ? MarketPresentation.ScrollbarWidth : 0f; // 하단 가로 막대가 보이는 경우의 높이
            var right = layout.ShowVertical ? MarketPresentation.ScrollbarWidth : 0f; // 오른쪽 세로 막대가 보이는 경우의 너비
            investmentClip.offsetMin = new Vector2(0f, bottom); // 투자 내용과 아래 스크롤 트랙 분리
            investmentClip.offsetMax = new Vector2(-right, 0f); // 투자 내용 오른쪽 크기 조정
            ((RectTransform)investmentHorizontalBar.transform).offsetMax = new Vector2(-right, MarketPresentation.ScrollbarWidth); // 가로 막대 끝을 세로 막대 바깥에 배치
            ((RectTransform)investmentVerticalBar.transform).offsetMin = new Vector2(-MarketPresentation.ScrollbarWidth, bottom); // 세로 막대 아래 가로 막대 여백
            investmentHorizontalBar.gameObject.SetActive(layout.ShowHorizontal); // 실제 초과 영역이 있는 방향만 조작 표시
            investmentVerticalBar.gameObject.SetActive(layout.ShowVertical); // 실제 초과 영역이 있는 방향만 조작 표시
            investmentBodyScroll.horizontal = layout.ShowHorizontal; // 가로 입력을 받을 수 있는 상태 적용
            investmentBodyScroll.vertical = layout.ShowVertical; // 세로 입력을 받을 수 있는 상태 적용
            investmentBodyScroll.enabled = layout.ShowHorizontal || layout.ShowVertical; // 기본 배율에서는 기존 투자 입력 유지
            investmentContent.anchoredPosition = new Vector2(layout.HorizontalOverflow * 0.5f, -layout.VerticalOverflow * 0.5f); // 첫 화면과 확대 복귀에서도 위쪽 왼쪽 내용부터 표시
            lastScrolledSelection = null; // 창 크기가 바뀌면 현재 선택을 화면에 다시 표시
        }

        private void KeepInvestmentFocusVisible() // 확대 창에서 키보드로 선택한 항목을 본문 안에 표시
        {
            if (!investmentBodyScroll.enabled) // 스크롤이 필요 없는 투자 UI 확인
            {
                return; // 기본 상태에서 선택 위치와 좌표 유지
            }
            var selected = EventSystem.current?.currentSelectedGameObject; // 지금 표시할 입력 대상
            if (selected == lastScrolledSelection) // 이전 프레임에서 선택이 그대로인 경우 확인
            {
                return; // 마우스로 움직이는 중 선택으로 강제 복귀하지 않음
            }
            lastScrolledSelection = selected; // 이번에 확인한 실제 키보드 위치 기억
            if (selected == null || !selected.transform.IsChildOf(investmentContent) || !(selected.transform is RectTransform target)) // 방·제목·환경 설정의 선택 제외
            {
                return; // 대시보드 밖의 조작에 스크롤 적용 생략
            }
            target.GetWorldCorners(focusCorners); // 확대된 실제 버튼의 월드 사각형 조회
            var min = investmentClip.InverseTransformPoint(focusCorners[0]); // 마스크 내부의 선택 항목 왼쪽과 아래쪽
            var max = investmentClip.InverseTransformPoint(focusCorners[2]); // 마스크 내부의 선택 항목 오른쪽과 위쪽
            var bounds = investmentClip.rect; // 지금 보이는 실제 화면 경계
            var shiftX = investmentBodyScroll.horizontal ? DisplayShift(min.x, max.x, bounds.xMin, bounds.xMax) : 0f; // 가로로 밀린 버튼을 읽는 최소 거리
            var shiftY = investmentBodyScroll.vertical ? DisplayShift(min.y, max.y, bounds.yMin, bounds.yMax) : 0f; // 세로로 밀린 버튼을 읽는 최소 거리
            investmentContent.anchoredPosition += new Vector2(shiftX, shiftY); // 선택한 입력이 바로 보이는 위치로 이동
        }

        private static float DisplayShift(float min, float max, float visibleMin, float visibleMax) => min < visibleMin ? visibleMin - min : max > visibleMax ? visibleMax - max : 0f; // 선택 영역과 화면의 필요한 이동 거리

        private Text BuildScrollableArticle(RectTransform panel) // 큰 글자에서도 가려진 기사 행을 끝까지 읽는 영역
        {
            var shell = Block(panel, "News article scroll", 396, 230, 651, 166, Panel).rectTransform; // 기존 뉴스 본문의 위치와 넓이 사용
            var clip = Block(shell, "News article clip", 0, 0, 0, 0, Panel); // 기사 읽기 위치의 가시 범위
            clip.raycastTarget = true; // 기사 내부 휠과 드래그의 입력 시작점
            StretchDisplayArea(clip.rectTransform); // 본문을 새 마스크 안쪽에 맞춤
            clip.rectTransform.offsetMax = new Vector2(-MarketPresentation.ScrollbarWidth, 0f); // 오른쪽 막대가 문자를 가리지 않게 분리
            clip.gameObject.AddComponent<RectMask2D>(); // 긴 줄을 기사 본문 상자 밖에 그리지 않음
            var body = Label(clip.rectTransform, "News detail body", "", 0, 0, 651 - MarketPresentation.ScrollbarWidth - 12f, 166, 20, Foreground, TextAnchor.UpperLeft); // 고유 글자 크기를 가지는 스크롤 기사
            body.verticalOverflow = VerticalWrapMode.Overflow; // 내용 길이에 따라 본문의 실제 세로 크기 계산
            var fitter = body.gameObject.AddComponent<ContentSizeFitter>(); // 긴 기사가 필요한 높이로 늘어나는 컴포넌트
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize; // 모든 기사 줄을 스크롤 영역에 포함
            articleScroll = shell.gameObject.AddComponent<ScrollRect>(); // 읽기 영역 내부만 이동하는 세로 조작
            articleScroll.content = body.rectTransform; // 원본 글자 전체의 콘텐츠 지정
            articleScroll.viewport = clip.rectTransform; // 스크롤 본문을 잘라내는 좁은 영역
            articleScroll.horizontal = false; // 기사 줄은 가로를 맞추고 세로만 이동
            articleScroll.movementType = ScrollRect.MovementType.Clamped; // 본문 처음과 끝 이상으로 이동 금지
            articleScroll.inertia = false; // 클릭과 스크롤이 끝날 때 본문 정지
            articleScroll.scrollSensitivity = 25f; // 긴 기사의 휠 읽기 이동 거리
            articleScroll.verticalScrollbar = DisplayScrollbar(shell, "News text scrollbar", horizontal: false); // 기사 오른쪽에서 전체 읽기 위치 표시
            return body; // 다음 공개 또는 선택한 뉴스의 본문 대상
        }

        private Scrollbar DisplayScrollbar(RectTransform parent, string name, bool horizontal) // 확대 창과 긴 기사에서 재사용하는 실제 스크롤 조작
        {
            var track = Block(parent, name, 0, 0, 0, 0, Row); // 마우스로 이동할 트랙 배경
            track.raycastTarget = true; // 막대와 가장자리 조작의 클릭 허용
            var rect = track.rectTransform; // 해상도에 따라 늘어나는 스크롤 트랙
            rect.anchorMin = horizontal ? Vector2.zero : new Vector2(1f, 0f); // 아래 가로 막대 또는 오른쪽 세로 막대 고정
            rect.anchorMax = horizontal ? new Vector2(1f, 0f) : Vector2.one; // 양쪽 끝에 맞춰 같은 방향으로 확장
            rect.offsetMin = horizontal ? Vector2.zero : new Vector2(-MarketPresentation.ScrollbarWidth, 0f); // 바깥쪽 트랙 왼쪽과 아래 여백
            rect.offsetMax = horizontal ? new Vector2(0f, MarketPresentation.ScrollbarWidth) : Vector2.zero; // 선택한 방향에만 너비 또는 높이 부여
            var handle = Block(rect, name + " handle", 0, 0, 0, 0, Accent); // 실제 잡을 수 있는 대비 높은 이동 손잡이
            handle.raycastTarget = true; // 드래그를 받는 스크롤바 조작 위치
            handle.rectTransform.offsetMin = new Vector2(2f, 2f); // 트랙과 손잡이 사이 작은 바탕 경계
            handle.rectTransform.offsetMax = new Vector2(-2f, -2f); // 트랙 끝에 손잡이가 닿지 않는 여백
            var scrollbar = track.gameObject.AddComponent<Scrollbar>(); // Unity 스크롤뷰와 연결할 진행 위치 조작
            scrollbar.handleRect = handle.rectTransform; // 콘텐츠 범위에 따라 움직이는 이미지
            scrollbar.targetGraphic = handle; // 마우스와 키보드 선택을 손잡이에 표시
            scrollbar.direction = horizontal ? Scrollbar.Direction.LeftToRight : Scrollbar.Direction.BottomToTop; // 실제 휠과 막대 위치의 운동 방향
            return scrollbar; // 화면 또는 뉴스 본문에 연결할 스크롤바
        }

        private static void StretchDisplayArea(RectTransform area) // 전체 가용 투자 영역에 맞추는 공통 사각형
        {
            area.anchorMin = Vector2.zero; // 아래 왼쪽 앵커
            area.anchorMax = Vector2.one; // 위 오른쪽 앵커
            area.offsetMin = Vector2.zero; // 왼쪽과 아래의 공간 전부 사용
            area.offsetMax = Vector2.zero; // 오른쪽과 위의 공간 전부 사용
        }
    }
}
