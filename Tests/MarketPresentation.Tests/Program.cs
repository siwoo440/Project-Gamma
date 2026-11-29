using System; // 화면 위치 검증과 오류 출력
using ProjectGamma.Market; // 게임 창 배율과 색약 보정 계산

internal static class Program // 렌더링 없이 실제 레이아웃 계산 검증
{
    private static void Main() // 해상도·비율·배율과 색상 프리셋의 전체 조합 확인
    {
        var total = 0; // 실행한 창 배치의 개수
        foreach (var width in new[] { 1280, 1920, 2560, 3840 }) // 기획서의 네 해상도 폭
        {
            foreach (var (horizontal, vertical) in new[] { (16, 9), (16, 10), (21, 9) }) // 기획서의 세 가지 가로세로 비율
            {
                var height = Math.Max(720, (int)Math.Round(width * (double)vertical / horizontal)); // 720p 미만 지원 밖 조합 대신 최소 높이의 동일 비율 창
                var screenWidth = (int)Math.Round(height * (double)horizontal / vertical); // 실제 대상의 동일 종횡비 화면 너비
                var canvasScale = MarketPresentation.CanvasScale(screenWidth, height); // 현재 CanvasScaler Expand 규칙과 공통 배율
                var canvasWidth = screenWidth / canvasScale; // Unity 캔버스의 가로 논리 단위
                var canvasHeight = height / canvasScale; // Unity 캔버스의 세로 논리 단위
                foreach (var scale in new[] { 75, 100, 125, 150 }) // 표시 설정의 네 UI 배율
                {
                    foreach (var maximized in new[] { false, true }) // 기본 창과 최대화 창 모두 확인
                    {
                        var layout = MarketPresentation.Layout(canvasWidth, canvasHeight, maximized, scale); // 제품이 직접 사용하는 창 배치 경로
                        Require(layout.WindowWidth <= canvasWidth + 0.01 && layout.WindowHeight <= canvasHeight + 0.01 && layout.WindowWidth > 450 && layout.VisibleHeight > 300, "투자 창 또는 제목 조작의 화면 경계"); // 투자 창과 제목 줄이 화면 밖으로 나가지 않는 조건
                        Require(layout.ContentWidth - layout.VisibleWidth <= layout.HorizontalOverflow + 0.01 && layout.ContentHeight - layout.VisibleHeight <= layout.VerticalOverflow + 0.01, "콘텐츠의 전체 범위를 스크롤로 도달 가능"); // 화면에서 벗어나는 영역의 스크롤 여유
                        Require(layout.HorizontalOverflow <= 0.01 || layout.ShowHorizontal, "가로 초과 영역의 조작 가능 여부"); // 확대 창의 물리적 가로 탐색
                        Require(layout.VerticalOverflow <= 0.01 || layout.ShowVertical, "세로 초과 영역의 조작 가능 여부"); // 확대 창의 물리적 세로 탐색
                        Require(scale > 100 || !layout.ShowHorizontal && !layout.ShowVertical, "기본 배율이나 축소 창에는 필요 없는 스크롤 없음"); // 기본 정상 레이아웃 보존
                        VerifyAccessibleRegion(layout, 1068, 665, 314, 52); // 주문·다음 거래일 조작이 있는 대시보드 오른쪽 아래
                        VerifyAccessibleRegion(layout, 580, 319, 650, 166); // 길게 읽는 뉴스 원문 영역
                        VerifyAccessibleRegion(layout, 330, 170, 730, 482); // 마감 정산의 가용 표시 영역
                        VerifyAccessibleRegion(layout, 778, 644, 254, 52); // 마감을 확인하고 저녁 생활로 가는 버튼
                        foreach (var textSize in new[] { 100, 125, 150 }) // 세 글자 크기에서 표시 범위와 확대 수치 확인
                        {
                            Require(MarketPresentation.FontSize(20, textSize) == textSize / 5 && MarketPresentation.FontSize(16, textSize) >= 16, "글자 크기의 실제 배율"); // 최소 정상 크기와 정확한 확대 설정
                            total++; // UI와 글자 배율을 모두 반영한 조합 수 누적
                        }
                    }
                }
            }
        }
        foreach (var mode in Enum.GetValues<MarketColorVisionMode>()) // 일반·적록·청황 팔레트 확인
        {
            var palette = MarketPresentation.Palette(mode); // 실제 가격 방향 표시의 색
            Require(palette.Rising != palette.Falling && Contrast(palette.Rising) >= 4.5 && Contrast(palette.Falling) >= 4.5, "어두운 패널에서 상승·하락의 명암 대비"); // 화면에서 읽을 수 있는 전경과 배경 대비
        }
        Require(MarketPresentation.ReadColorMode(99) == MarketColorVisionMode.Standard && MarketPresentation.ReadUiSize(-5) == 100 && MarketPresentation.ReadTextSize(90) == 100, "외부 환경설정의 잘못된 값 복구"); // 손상되거나 이전 버전의 설정 처리
        Console.WriteLine($"투자·뉴스·정산 배치 288조합 및 색각 프리셋 3종 검증 통과 · 실제 {total:N0}개 계산"); // 실제 계산한 범위의 개수 기록
    }

    private static void VerifyAccessibleRegion(InvestmentWindowLayout layout, double x, double y, double width, double height) // 줌과 스크롤로 도달하는 기존 게임 영역의 경계 확인
    {
        var right = (x + width) * layout.ContentScale; // 화면 왼쪽부터 본 좌표의 오른쪽 끝
        var bottom = (y + height) * layout.ContentScale; // 화면 위쪽부터 본 좌표의 아래쪽 끝
        Require(width * layout.ContentScale <= layout.VisibleWidth + 0.01 && height * layout.ContentScale <= layout.VisibleHeight + 0.01, "도달한 화면에서 핵심 영역을 한 번에 읽을 수 없음"); // 조작이나 읽기 영역의 가로세로 크기 확인
        Require(right <= layout.VisibleWidth + layout.HorizontalOverflow + 0.01 && bottom <= layout.VisibleHeight + layout.VerticalOverflow + 0.01, "주문·뉴스·정산 주요 영역의 스크롤 도달 실패"); // 확대 조작 뒤 핵심 화면까지 접근하는 거리 확인
    }

    private static double Contrast((byte Red, byte Green, byte Blue) rgb) // 표준 sRGB의 어두운 대시보드 대비 계산
    {
        var foreground = Luminance(rgb); // 장중 방향 신호의 선형 밝기
        var background = Luminance((17, 29, 44)); // 카드의 실제 기본 바탕 밝기
        return (foreground + 0.05) / (background + 0.05); // WCAG 상대 밝기 대비
    }

    private static double Luminance((byte Red, byte Green, byte Blue) rgb) => 0.2126 * Linear(rgb.Red) + 0.7152 * Linear(rgb.Green) + 0.0722 * Linear(rgb.Blue); // sRGB 색의 상대 밝기

    private static double Linear(byte component) // 감마를 보정한 채널 밝기
    {
        var value = component / 255d; // 0~1 범위의 채널 값
        return value <= 0.04045d ? value / 12.92d : Math.Pow((value + 0.055d) / 1.055d, 2.4d); // sRGB 표준의 선형 변환
    }

    private static void Require(bool condition, string failure) // 가짜 화면 대신 실제 계산 조건의 실패를 알려 주는 함수
    {
        if (!condition) // 검증한 화면 조건이 맞지 않는 경우
        {
            throw new InvalidOperationException(failure); // 틀린 경계·배율·팔레트 설명
        }
    }
}
