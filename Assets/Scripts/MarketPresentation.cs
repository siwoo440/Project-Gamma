using System; // 창 크기와 확대 비율의 경계 계산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal enum MarketColorVisionMode // 차트 방향과 상태의 표시 팔레트
    {
        Standard, // 일반 상승 녹색과 하락 적색
        RedGreen, // 적록 색각 보정을 위한 파랑과 주황
        BlueYellow // 청황 색각 보정을 위한 분홍과 청록
    }

    internal readonly struct InvestmentWindowLayout // 창과 실제로 드러나는 콘텐츠 영역
    {
        internal float WindowWidth { get; } // 제목 줄과 테두리를 포함한 너비
        internal float WindowHeight { get; } // 제목 줄과 테두리를 포함한 높이
        internal float ContentScale { get; } // 전체 투자 캔버스에 적용하는 단일 배율
        internal float VisibleWidth { get; } // 스크롤바를 제외한 본문 너비
        internal float VisibleHeight { get; } // 스크롤바를 제외한 본문 높이
        internal bool ShowHorizontal { get; } // 화면 밖 가로 콘텐츠의 이동 조작
        internal bool ShowVertical { get; } // 화면 밖 세로 콘텐츠의 이동 조작
        internal float ContentWidth => MarketPresentation.DesignWidth * ContentScale; // 줌을 곱한 실제 투자 내용 너비
        internal float ContentHeight => MarketPresentation.DesignHeight * ContentScale; // 줌을 곱한 실제 투자 내용 높이
        internal float HorizontalOverflow => Math.Max(0f, ContentWidth - VisibleWidth); // 가로 스크롤의 전체 이동 범위
        internal float VerticalOverflow => Math.Max(0f, ContentHeight - VisibleHeight); // 세로 스크롤의 전체 이동 범위

        internal InvestmentWindowLayout(float width, float height, float scale, bool horizontal, bool vertical) // 실제 창과 안쪽 스크롤 여백 계산
        {
            WindowWidth = width; // 최대화 또는 일반 창의 가로 치수
            WindowHeight = height; // 최대화 또는 일반 창의 세로 치수
            ContentScale = scale; // 확대율을 포함한 본문 배율
            ShowHorizontal = horizontal; // 가로 스크롤 조작 표시
            ShowVertical = vertical; // 세로 스크롤 조작 표시
            VisibleWidth = width - MarketPresentation.FrameWidth - (vertical ? MarketPresentation.ScrollbarWidth : 0f); // 제목 아래 세로 스크롤 여백을 뺀 본문
            VisibleHeight = height - MarketPresentation.FrameHeight - (horizontal ? MarketPresentation.ScrollbarWidth : 0f); // 제목과 가로 스크롤 여백을 뺀 본문
        }
    }

    internal static class MarketPresentation // 실제 게임과 헤드리스 검증에서 공유하는 표시 설정
    {
        internal const float DesignWidth = 1440f; // 방과 투자 화면의 원본 너비
        internal const float DesignHeight = 810f; // 방과 투자 화면의 원본 높이
        internal const float TitleHeight = 48f; // 브라우저 형태 창의 조작 줄 높이
        internal const float FrameWidth = 2f; // 투자 창 양쪽 테두리 너비
        internal const float FrameHeight = TitleHeight + 1f; // 제목 줄과 아래 테두리 높이
        internal const float ScrollbarWidth = 18f; // 확대 상태에서 마우스로 집는 스크롤 트랙 폭
        private const float RoundingMargin = 0.002f; // 기본 비율에서 부동소수점으로 생기는 미세한 초과 허용

        internal static float CanvasScale(float pixelWidth, float pixelHeight) => Math.Min(pixelWidth / DesignWidth, pixelHeight / DesignHeight); // Unity CanvasScaler Expand와 같은 화면 배율

        internal static int ReadUiSize(int value) => value is 75 or 100 or 125 or 150 ? value : 100; // 잘못된 저장 배율의 초기값 복구

        internal static int ReadTextSize(int value) => value is 100 or 125 or 150 ? value : 100; // 지원하지 않는 글자 크기 초기화

        internal static MarketColorVisionMode ReadColorMode(int value) => value is 1 or 2 ? (MarketColorVisionMode)value : MarketColorVisionMode.Standard; // 저장값의 허용된 색각 보정 모드

        internal static int FontSize(int size, int percentage) => (int)Math.Round(size * ReadTextSize(percentage) / 100d, MidpointRounding.AwayFromZero); // 실제 읽기에 적용할 글자 설정값

        internal static ((byte Red, byte Green, byte Blue) Rising, (byte Red, byte Green, byte Blue) Falling, (byte Red, byte Green, byte Blue) Flat) Palette(MarketColorVisionMode mode) => mode switch // 색채 대비와 기호를 함께 쓰는 팔레트
        {
            MarketColorVisionMode.RedGreen => ((104, 190, 255), (255, 174, 88), (187, 195, 209)), // 적록 보정의 상승 파랑과 하락 주황
            MarketColorVisionMode.BlueYellow => ((247, 154, 220), (89, 226, 191), (199, 204, 215)), // 청황 보정의 상승 분홍과 하락 청록
            _ => ((62, 218, 165), (255, 113, 123), (163, 183, 203)) // 기존 일반 녹색과 적색
        }; // 지원 팔레트 종료

        internal static InvestmentWindowLayout Layout(float canvasWidth, float canvasHeight, bool maximized, int uiPercent) // 현재 캔버스와 확대율에서 투자 창 위치와 스크롤 계산
        {
            var width = canvasWidth > 0f ? canvasWidth : DesignWidth; // 캔버스 생성 전에는 기준 너비 사용
            var height = canvasHeight > 0f ? canvasHeight : DesignHeight; // 첫 프레임의 높이 미설정 처리
            var maxWidth = maximized ? width : width - 96f; // 일반 창 뒤에 남길 방 여백
            var maxHeight = maximized ? height : height - 64f; // 일반 창 위아래의 여백
            var fit = Math.Min((maxWidth - FrameWidth) / DesignWidth, (maxHeight - FrameHeight) / DesignHeight); // UI 전체를 놓는 원래 맞춤 배율
            var baseline = maximized ? fit : Math.Min(0.9f, fit); // 기존 최대화와 일반 창 비율 보존
            var scale = Math.Max(0.01f, baseline) * ReadUiSize(uiPercent) / 100f; // 클리핑 없는 기본 및 스크롤 가능한 확대 배율
            var contentWidth = DesignWidth * scale; // 스크롤 대상의 전체 너비
            var contentHeight = DesignHeight * scale; // 스크롤 대상의 전체 높이
            var windowWidth = maximized ? width : Math.Min(maxWidth, contentWidth + FrameWidth); // 화면 안쪽에서 확대 가능한 일반 창
            var windowHeight = maximized ? height : Math.Min(maxHeight, contentHeight + FrameHeight); // 화면 안쪽에서 확대 가능한 일반 창 높이
            var viewportWidth = windowWidth - FrameWidth; // 스크롤바 전 가로 본문 영역
            var viewportHeight = windowHeight - FrameHeight; // 스크롤바 전 세로 본문 영역
            var vertical = contentHeight > viewportHeight + RoundingMargin; // 세로로 넘치는 콘텐츠 여부
            var horizontal = contentWidth > viewportWidth - (vertical ? ScrollbarWidth : 0f) + RoundingMargin; // 세로 바가 필요한 경우의 가로 공간 감소 포함
            vertical |= horizontal && contentHeight > viewportHeight - ScrollbarWidth + RoundingMargin; // 가로 바가 차지한 세로 영역까지 반영
            horizontal |= vertical && contentWidth > viewportWidth - ScrollbarWidth + RoundingMargin; // 두 막대의 교차 여백을 한 번 더 확인
            return new InvestmentWindowLayout(windowWidth, windowHeight, scale, horizontal, vertical); // Unity 창과 회귀 검사에 같은 결과 사용
        }
    }
}
