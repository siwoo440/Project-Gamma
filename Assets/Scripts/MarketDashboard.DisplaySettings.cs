using System; // 표시 설정의 조작 콜백
using System.Collections.Generic; // 버튼 포커스와 확대 글자의 목록
using UnityEngine; // 설정 영속 저장과 색상
using UnityEngine.EventSystems; // 설정 전후의 키보드 포커스
using UnityEngine.InputSystem; // 설정 닫기와 이동 단축키
using UnityEngine.UI; // 설정 옵션과 가시 상태

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자·뉴스·정산의 표시 설정
    {
        private const string ColorModeKey = "ProjectGamma.Display.ColorMode"; // 저장 슬롯과 별개인 전역 색각 설정
        private const string UiSizeKey = "ProjectGamma.Display.UiPercent"; // 기기에서 다시 적용할 투자 화면 배율
        private const string TextSizeKey = "ProjectGamma.Display.TextPercent"; // 기기에서 다시 적용할 글자 배율
        private readonly List<(Text Label, int Size)> displayLabels = new List<(Text Label, int Size)>(); // 글자 크기를 다시 계산할 원래 기준
        private readonly List<Button> displayNavigation = new List<Button>(); // 환경 설정 안에 유지할 키보드 이동 경로
        private readonly int[] uiSizeChoices = { 75, 100, 125, 150 }; // 지원하는 투자 창 확대 네 단계
        private readonly int[] textSizeChoices = { 100, 125, 150 }; // 지원하는 글자 크기 세 단계
        private Button[] colorModeButtons; // 색각 보정 선택의 강조 상태
        private Button[] uiSizeButtons; // UI 확대율 선택의 강조 상태
        private Button[] textSizeButtons; // 글자 확대율 선택의 강조 상태
        private RectTransform displayOverlay; // 화면보다 위에 보이는 환경 설정 창
        private Button closeDisplaySettings; // 환경 설정을 닫고 투자 또는 방으로 복귀
        private GameObject displayReturnFocus; // 열기 전 키보드 위치
        private MarketColorVisionMode colorVisionMode; // 현재 선택한 색각 팔레트
        private int investmentUiPercent = 100; // 기본 투자 창 확대율
        private int interfaceTextPercent = 100; // 기본 인터페이스 글자 크기
        private Color32 risingTone; // 현재 설정의 상승 표시색
        private Color32 fallingTone; // 현재 설정의 하락 표시색
        private Color32 flatTone; // 현재 설정의 보합 표시색
        private Text risingLegend; // 색과 화살표를 보여 주는 상승 범례
        private Text fallingLegend; // 색과 화살표를 보여 주는 하락 범례
        private Text flatLegend; // 색과 기호를 보여 주는 보합 범례

        private void ReadDisplaySettings() // 첫 화면을 만들기 전에 저장된 옵션 적용
        {
            colorVisionMode = MarketPresentation.ReadColorMode(PlayerPrefs.GetInt(ColorModeKey, 0)); // 손상된 설정값의 기본색 복원
            investmentUiPercent = MarketPresentation.ReadUiSize(PlayerPrefs.GetInt(UiSizeKey, 100)); // 정해진 네 단계만 적용
            interfaceTextPercent = MarketPresentation.ReadTextSize(PlayerPrefs.GetInt(TextSizeKey, 100)); // 지원하는 글자 배율 검증
            SetDisplayPalette(); // 차트와 방향 강조의 실제 색 저장
        }

        private void SetDisplayPalette() // 순수 팔레트 수치를 Unity의 공통 색으로 변환
        {
            var palette = MarketPresentation.Palette(colorVisionMode); // 코어 레이아웃 테스트에서 확인한 세 방향 색
            risingTone = new Color32(palette.Rising.Red, palette.Rising.Green, palette.Rising.Blue, 255); // 상승 방향 색
            fallingTone = new Color32(palette.Falling.Red, palette.Falling.Green, palette.Falling.Blue, 255); // 하락 방향 색
            flatTone = new Color32(palette.Flat.Red, palette.Flat.Green, palette.Flat.Blue, 255); // 보합 방향 색
        }

        private void BuildDisplaySettings(RectTransform full) // 방·투자 화면의 공개 설정 진입과 공유 옵션
        {
            if (roomSaveLayer != null) // 방 HUD가 있는 게임에서 접근 버튼 등록
            {
                OrderButton(roomSaveLayer, "Open room display settings", "표시 설정", 1310, 16, 116, 46, ActiveRow, OpenDisplaySettings); // 채무 카드 오른쪽의 전용 설정 영역
            }
            var investmentButton = OrderButton(investmentWindow, "Open investment display settings", "표시 설정", 0, 0, 116, 36, Row, OpenDisplaySettings); // 확대 상태에서도 항상 접근하는 제목 줄 버튼
            var buttonRect = (RectTransform)investmentButton.transform; // 저장·최대화와 겹치지 않는 오른쪽 고정 조작
            buttonRect.anchorMin = Vector2.one; // 화면 위 오른쪽 최소 앵커
            buttonRect.anchorMax = Vector2.one; // 화면 위 오른쪽 최대 앵커
            buttonRect.pivot = Vector2.one; // 버튼 오른쪽 위를 배치에 사용
            buttonRect.anchoredPosition = new Vector2(-BrowserButtonWidth * (roomMonitor == null ? 1f : 2f) - 124f, -6f); // 파일 저장 버튼 왼쪽에 독립 영역 확보
            var shield = Block(full, "Display options overlay", 0, 0, 0, 0, new Color32(5, 10, 18, 226)); // 설정 창이 열린 동안 입력을 가리는 바탕
            shield.raycastTarget = true; // 설정 뒤의 주문과 방 조작의 포인터 입력 제한
            displayOverlay = shield.rectTransform; // 정중앙의 접근성 창을 담는 전체 표시 영역
            StretchDisplayArea(displayOverlay); // 장치 종횡비 전체의 클릭 영역 확보
            var panel = Block(displayOverlay, "Display options panel", 0, 0, 850, 728, Panel).rectTransform; // 언어까지 함께 표시하는 정중앙 설정 패널
            panel.anchorMin = new Vector2(0.5f, 0.5f); // 화면 중앙에 놓는 최소 앵커
            panel.anchorMax = panel.anchorMin; // 화면 크기와 관계없이 중앙에 유지
            panel.pivot = panel.anchorMin; // 패널 중심 기준점
            panel.anchoredPosition = Vector2.zero; // 중앙에 정확히 배치
            Label(panel, "Display options title", "표시 설정", 28, 22, 590, 56, 31, Foreground, bold: true); // 설정 창의 주 메뉴
            closeDisplaySettings = OrderButton(panel, "Close display options", "닫기", 704, 30, 116, 43, Row, () => HideDisplaySettings(restoreFocus: true)); // 설정을 적용한 채 이전 화면 복귀
            displayNavigation.Add(closeDisplaySettings); // 다른 화면으로 나가지 않는 키보드 순서
            colorModeButtons = BuildDisplayChoices(panel, "색각 보정", new[] { "일반", "적록 보정", "청황 보정" }, 108, SelectDisplayColor); // 색상 보정의 세 종류
            uiSizeButtons = BuildDisplayChoices(panel, "투자 화면 크기", Array.ConvertAll(uiSizeChoices, value => $"{value}%"), 184, SelectDisplayUiSize); // 본문에서 조작 가능한 네 확대율
            textSizeButtons = BuildDisplayChoices(panel, "글자 크기", Array.ConvertAll(textSizeChoices, value => $"{value}%"), 260, SelectDisplayTextSize); // 화면에 보이는 글자 확대 연결
            BuildAudioChoices(panel); // 효과음 볼륨과 독립 알림음 선택
            BuildMusicChoices(panel); // 효과음과 별개의 배경음 선택 추가
            displayNavigation.AddRange(BuildLanguageChoices(panel)); // 설정 안에 한국어·영어 키보드 순서 추가
            Label(panel, "Display zoom guidance", "확대한 투자 화면은 스크롤바로 이동합니다.\n긴 뉴스 본문은 본문 안에서 스크롤할 수 있습니다.", 28, 628, 793, 79, 17, Muted); // 언어 선택 뒤의 확대·뉴스 탐색 안내
            ConfigureDisplayNavigation(); // 설정 항목 사이에서만 방향키와 탭을 사용
            displayOverlay.gameObject.SetActive(false); // 명시한 조작 전까지 설정 화면 숨김
            ApplyDisplayAppearance(); // 기존 차트와 설명에 저장된 팔레트 및 글자 크기 연결
        }

        private Button[] BuildDisplayChoices(RectTransform panel, string title, string[] captions, int top, Action<int> select) // 제목 한 개와 짧은 선택 버튼의 공통 배치
        {
            Label(panel, title, title, 28, top, 215, 49, 20, Foreground, bold: true); // 각 옵션이 바꾸는 화면 속성
            var result = new Button[captions.Length]; // 선택 색으로 강조할 버튼 묶음
            for (var index = 0; index < captions.Length; index++) // 접근성의 실제 지원 선택 숫자만 구성
            {
                var selected = index; // 누른 버튼의 인덱스를 별도 보관
                result[index] = OrderButton(panel, title + " " + captions[index], captions[index], 252 + 143 * index, top, 134, 49, Row, () => select(selected)); // 쓸 수 있는 설정 조작
                displayNavigation.Add(result[index]); // 창 밖 조작 없이 같은 설정에서 순차 이동
            }
            return result; // 현재 저장한 옵션의 표시 갱신 대상
        }

        private void ConfigureDisplayNavigation() // 키보드 방향 탐색을 설정 창 내부로 고정
        {
            for (var index = 0; index < displayNavigation.Count; index++) // 순환할 표시 옵션과 닫기 조작 확인
            {
                var previous = displayNavigation[(index + displayNavigation.Count - 1) % displayNavigation.Count]; // 앞쪽 옵션에서 이동할 버튼
                var next = displayNavigation[(index + 1) % displayNavigation.Count]; // 다음 옵션에 해당하는 버튼
                var navigation = new Navigation // 설정 조작의 앞과 뒤를 명시하는 Unity 입력 구조
                {
                    mode = Navigation.Mode.Explicit, // 화면 밖 선택을 자동으로 찾지 않는 방향 탐색
                    selectOnLeft = previous, // 왼쪽 방향의 이전 항목
                    selectOnUp = previous, // 위쪽 방향의 이전 항목
                    selectOnRight = next, // 오른쪽 방향의 다음 항목
                    selectOnDown = next // 아래쪽 방향의 다음 항목
                }; // 명시한 방향 이동의 설정 완료
                displayNavigation[index].navigation = navigation; // 해당 옵션 버튼의 키보드 이동
            }
        }

        private void OpenDisplaySettings() // 시장을 멈춘 채 읽기 설정 열기
        {
            displayReturnFocus = EventSystem.current?.currentSelectedGameObject; // 닫기 이후의 직전 조작 위치
            displayOverlay.SetAsLastSibling(); // 파일 저장과 다른 선택 뒤가 아닌 최상단 표시
            displayOverlay.gameObject.SetActive(true); // 설정과 마우스 배경 차단 표시
            marketSession.SetSaveMenuPaused(true); // 값 확인 중 원치 않는 거래 시계 진행 방지
            RefreshDisplayChoices(); // 실제 적용되는 전역 옵션 값을 버튼으로 표시
            EventSystem.current?.SetSelectedGameObject(closeDisplaySettings.gameObject); // 언제나 도달하는 첫 키보드 항목
        }

        private void HideDisplaySettings(bool restoreFocus) // 표시 옵션에서 원래 게임 화면으로 복귀
        {
            if (displayOverlay == null || !displayOverlay.gameObject.activeSelf) // 아직 설정을 열지 않은 상태 확인
            {
                return; // 설정 영역의 비활성 화면 변경 생략
            }
            displayOverlay.gameObject.SetActive(false); // 시야를 가리던 설정 창 닫기
            marketSession.SetSaveMenuPaused(false); // 막아 두었던 장중 시간의 프레임 기준 재시작
            var selected = restoreFocus && displayReturnFocus != null && displayReturnFocus.activeInHierarchy ? displayReturnFocus : null; // 돌아갈 진입 조작이 여전히 보이는지 확인
            EventSystem.current?.SetSelectedGameObject(selected); // 닫은 창의 키보드 조작을 이전 버튼으로 복귀
            displayReturnFocus = null; // 다른 창에서 재사용하지 않는 선택 제거
        }

        private bool HandleDisplayInput() // 설정 창의 Esc와 Tab을 먼저 받아 배경 조작 제한
        {
            if (displayOverlay == null || !displayOverlay.gameObject.activeSelf) // 설정 입력을 받을 상태 확인
            {
                return false; // 닫힌 설정은 투자·방 키를 가로채지 않음
            }
            var keyboard = Keyboard.current; // 사용 중인 키보드 입력
            if (keyboard?.escapeKey.wasPressedThisFrame == true) // 설정 창의 닫기 단축키
            {
                HideDisplaySettings(restoreFocus: true); // 설정을 적용한 뒤 원래 조작으로 복귀
            }
            else if (keyboard?.tabKey.wasPressedThisFrame == true && EventSystem.current != null) // 설정 내부를 이동하는 탭과 시프트 조작
            {
                var input = EventSystem.current; // 키보드로 고를 다음 설정 대상
                var index = displayNavigation.FindIndex(button => button.gameObject == input.currentSelectedGameObject); // 기존 설정 버튼의 번호
                var direction = keyboard.shiftKey.isPressed ? -1 : 1; // 앞뒤 탭의 순서
                var next = (index + direction + displayNavigation.Count) % displayNavigation.Count; // 화면 밖으로 나가지 않는 순환
                input.SetSelectedGameObject(displayNavigation[next].gameObject); // 설정 창의 다음 조작에 초점 연결
            }
            return true; // 투자·방의 주문과 저장 단축키로 같은 입력 전달 방지
        }

        private void SelectDisplayColor(int index) // 선택한 색각 보정을 적용하고 저장
        {
            colorVisionMode = MarketPresentation.ReadColorMode(index); // 표시 요청의 안전한 값 확인
            PlayerPrefs.SetInt(ColorModeKey, (int)colorVisionMode); // 다음 앱 실행에서 쓸 전역 팔레트
            SetDisplayPalette(); // 실제 가격 및 방향 색 구성
            CommitDisplaySettings(); // 차트와 관련 금액에 최신 색 반영
        }

        private void SelectDisplayUiSize(int index) // 투자 창의 화면 확대율 적용 및 저장
        {
            investmentUiPercent = uiSizeChoices[index]; // 클릭한 네 배율 중 한 가지 선택
            PlayerPrefs.SetInt(UiSizeKey, investmentUiPercent); // 앱을 다시 열 때의 화면 배율
            LayoutInvestmentWindow(); // 확대가 필요한 창의 스크롤 범위 재계산
            CommitDisplaySettings(); // 현재 설정 선택과 모양 갱신
        }

        private void SelectDisplayTextSize(int index) // 인터페이스 글자 확대 및 저장
        {
            interfaceTextPercent = textSizeChoices[index]; // 사용자가 선택한 읽기 배율
            PlayerPrefs.SetInt(TextSizeKey, interfaceTextPercent); // 거래일과 독립하여 보관할 글자 설정
            CommitDisplaySettings(); // 새 글자 크기와 화면의 선택 상태 갱신
        }

        private void CommitDisplaySettings() // 다음 실행과 현재 세션에 같은 표시 환경 적용
        {
            PlayerPrefs.Save(); // 기기의 파일에 표시 설정 기록
            RefreshDisplayChoices(); // 어느 배율과 팔레트가 선택됐는지 강조
            ApplyDisplayAppearance(); // 실제 게임의 차트와 글자 및 범례 변경
            Refresh(); // 투자·정산·뉴스에 같은 표시 값을 적용
        }

        private void RefreshDisplayChoices() // 저장값과 현재 포커스를 구분하는 옵션 표시
        {
            HighlightDisplayChoice(colorModeButtons, (int)colorVisionMode); // 일반·적록·청황의 적용 상태
            HighlightDisplayChoice(uiSizeButtons, Array.IndexOf(uiSizeChoices, investmentUiPercent)); // 투자 화면 확대율의 적용 상태
            HighlightDisplayChoice(textSizeButtons, Array.IndexOf(textSizeChoices, interfaceTextPercent)); // 글자 확대율의 적용 상태
        }

        private static void HighlightDisplayChoice(Button[] buttons, int active) // 선택한 옵션의 색과 기호 표시
        {
            for (var index = 0; index < buttons.Length; index++) // 동등한 설정 선택지를 순회
            {
                buttons[index].image.color = index == active ? ActiveRow : Row; // 적용과 비적용의 시각 구분
                var label = buttons[index].GetComponentInChildren<Text>(); // 선택 여부를 읽는 텍스트
                label.text = (index == active ? "✓ " : string.Empty) + label.text.TrimStart('✓', ' '); // 색 외에 체크 기호로 실제 적용 명시
            }
        }

        private void ApplyDisplayAppearance() // 확대·차트 및 관련 UI의 방향 표시 갱신
        {
            displayLabels.RemoveAll(entry => entry.Label == null); // 재생성한 뉴스 목록의 이전 텍스트 제거
            foreach (var entry in displayLabels) // 현재 만들어진 모든 화면 레이블의 원래 크기 조회
            {
                ApplyDisplayText(entry.Label, entry.Size); // 해당 텍스트의 확대 또는 기존 크기 적용
            }
            chart.SetDirectionColors(risingTone, fallingTone, flatTone); // 기본 캔들 차트에 같은 방향색 적용
            comparisonFirst.SetDirectionColors(risingTone, fallingTone, flatTone); // 설치한 비교 차트의 첫 종목 색 변경
            comparisonSecond.SetDirectionColors(risingTone, fallingTone, flatTone); // 설치한 비교 차트의 다른 종목 색 변경
            risingLegend.color = risingTone; // 상승 화살표가 사용하는 현재 팔레트
            fallingLegend.color = fallingTone; // 하락 화살표가 사용하는 현재 팔레트
            flatLegend.color = flatTone; // 보합 기호의 현재 팔레트
            orderReceipt.color = risingTone; // 체결 완료 색을 팔레트와 통일
            if (roomCash != null) // 플레이어 방의 상태바가 있는 경우 확인
            {
                roomCash.color = risingTone; // 방에서 표시하는 공통 밝은 현금색
                roomDebt.color = fallingTone; // 방의 부채 강조색
            }
        }

        private void ApplyDisplayText(Text label, int baseSize) // 고정 영역의 확대와 기사 본문의 확정 글자 크기
        {
            var size = MarketPresentation.FontSize(baseSize, interfaceTextPercent); // 사용자가 선택한 최대 글자 크기
            var flowing = label == newsDetailBody; // 스크롤로 읽을 수 있는 실제 기사 본문
            label.resizeTextForBestFit = !flowing && size > baseSize; // 고정 영역은 잘리지 않는 범위로 확대
            label.resizeTextMinSize = Math.Max(1, baseSize - 3); // 숫자와 긴 버튼의 안전한 하한
            label.resizeTextMaxSize = size; // 사용자가 설정한 최대 읽기 크기
            label.fontSize = flowing ? size : baseSize; // 스크롤 본문만 확정 확대 글자 크기 반영
        }
    }
}
