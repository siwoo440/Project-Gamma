using UnityEngine; // 플레이어 방 영역과 원본 프리팹 연결
using UnityEngine.EventSystems; // 화면 전환 후 키보드 선택 위치
using UnityEngine.UI; // 게임 상태와 방의 이동 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장과 방이 공유하는 화면 상태
    {
        [SerializeField] private RectTransform roomArtwork; // 드라이브 스프라이트를 배치한 방 프리팹
        private static readonly Color32 RoomBar = new Color32(15, 26, 39, 255); // 방의 상태바 배경
        private static readonly Color32 RoomAmber = new Color32(252, 184, 48, 255); // 장중 상태와 이동 버튼 강조색
        private RectTransform marketFrame; // 기존 투자·정산 화면
        private RectTransform roomFrame; // 플레이어 방 화면 전체 영역
        private bool showingRoom = true; // 방에서 시작하는 화면 상태
        private Text roomDay; // 현재 거래일 표시
        private Text roomClock; // 실제 게임 내 시각 표시
        private Text roomMarketState; // 현재 장 운영 상태
        private Image roomMarketChip; // 장 상태에 따라 바뀌는 배경
        private Text roomCash; // 계좌의 실제 보유 현금
        private Text roomDebt; // 채무 원금
        private Text roomInterest; // 첫 달 이자 납부 안내
        private Button enterMarket; // 기존 투자 화면 진입 버튼

        private void BuildPlayerRoom(RectTransform full, RectTransform dashboard) // 방 배경과 공유 HUD 구성
        {
            if (roomArtwork == null) // 방 아트 연결이 빠진 씬인지 확인
            {
                showingRoom = false; // 아트가 없는 씬의 기존 투자 화면 유지
                Debug.LogWarning("플레이어 방 프리팹이 연결되지 않았습니다.", this); // 씬 설정 누락 안내
                return; // 이동 버튼과 방 화면 생성 생략
            }

            marketFrame = dashboard; // 방에서 되돌아갈 투자 화면 저장
            roomFrame = new GameObject("Player room", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>(); // 16대9 방 영역과 화면 밖 소품 가림
            roomFrame.SetParent(full, false); // 투자 화면과 같은 캔버스 사용
            roomFrame.sizeDelta = dashboard.sizeDelta; // 같은 기준 해상도로 방 배치
            var artwork = Instantiate(roomArtwork, roomFrame, false); // 별도 소품으로 조립한 방 프리팹 표시
            artwork.name = roomArtwork.name; // 실행 중에도 방 프리팹 이름 식별
            BuildRoomHud(); // 방 상태바의 실시간 정보 영역 구성
            OrderButton(marketFrame, "Return to player room", "방 보기", 372, 51, 98, 41, ActiveRow, () => ShowRoom(true)); // 투자 화면에서 방으로 이동
            roomFrame.gameObject.SetActive(showingRoom); // 현재 플레이어 방 표시 상태 적용
            marketFrame.gameObject.SetActive(!showingRoom); // 기존 투자 화면과 번갈아 표시
        }

        private void BuildRoomHud() // 상단 시장 상태와 하단 이동 표시 구성
        {
            Block(roomFrame, "Room header", 0, 0, 1440, 78, RoomBar); // 방의 상단 네이비 영역
            Block(roomFrame, "Room header line", 0, 76, 1440, 2, Border); // 상태바 아래 경계
            var dayCard = RoomHudCard("Room day card", 14, 150); // 게임 날짜 상자
            roomDay = Label(dayCard, "Room trading day", "", 0, 0, 150, 50, 27, Foreground, TextAnchor.MiddleCenter, true); // 현재 거래일 연결 대상
            var clockCard = RoomHudCard("Room clock card", 177, 150); // 게임 시각 상자
            roomClock = Label(clockCard, "Room clock", "", 0, 0, 150, 50, 27, Foreground, TextAnchor.MiddleCenter, true); // 현재 장중 시각 연결 대상
            roomMarketChip = Block(roomFrame, "Room market chip", 340, 14, 133, 50, RoomAmber); // 장중 또는 마감 상태 상자
            roomMarketState = Label(roomMarketChip.rectTransform, "Room market state", "", 0, 0, 133, 50, 25, RoomBar, TextAnchor.MiddleCenter, true); // 장 상태 연결 대상
            Block(roomFrame, "Room header divider", 491, 17, 2, 44, Border); // 시장 시각과 재무 정보 구분선
            roomCash = RoomBalance("Room cash", "보유 현금", 512, 440, CandlestickGraphic.Rising); // 최신 보유 현금 표시
            roomDebt = RoomBalance("Room debt", "채무 잔액", 968, 458, CandlestickGraphic.Falling); // 채무 잔액 표시
            Block(roomFrame, "Room footer", 0, 752, 1440, 58, RoomBar); // 방의 하단 상태바
            Block(roomFrame, "Room footer line", 0, 752, 1440, 2, Border); // 방과 상태바 사이 경계선
            roomInterest = Label(roomFrame, "Room interest", "", 24, 758, 1046, 42, 20, Foreground); // 실제 월 이자와 납부 상태 표시
            enterMarket = OrderButton(roomFrame, "Open investment screen", "투자 화면 열기", 1178, 761, 248, 40, ActiveRow, () => ShowRoom(false)); // 방의 프로토타입 이동 버튼
        }

        private RectTransform RoomHudCard(string name, float x, float width) // 시안과 같은 얇은 테두리의 상태 상자
        {
            Block(roomFrame, name + " border", x, 14, width, 50, Border); // 카드의 네이비 외곽선
            return Block(roomFrame, name, x + 1, 15, width - 2, 48, Row).rectTransform; // 카드 안쪽의 값 배치 기준
        }

        private Text RoomBalance(string name, string title, float x, float width, Color amountColor) // 실시간 계좌 수치 상자
        {
            var card = RoomHudCard(name + " card", x, width); // 재무 정보 배경과 외곽선
            Label(card, name + " caption", title, 15, 0, 154, 48, 22, Foreground, bold: true); // 해당 금액의 의미
            return Label(card, name, "", 159, 0, width - 176, 48, 27, amountColor, TextAnchor.MiddleRight, true); // 실시간 금액 표시
        }

        private void ShowRoom(bool show) // 한 시장 세션 안에서 방과 투자 화면 전환
        {
            var input = EventSystem.current; // 화면의 현재 선택 관리자
            input?.SetSelectedGameObject(null); // 숨겨질 화면의 조작 대상 초기화
            showingRoom = show; // 전환할 화면 저장
            ResetOrderIntent(); // 화면 이동 전의 주문 확인 상태 해제
            marketFrame.gameObject.SetActive(!show); // 투자 화면 표시 상태 반영
            roomFrame.gameObject.SetActive(show); // 방 화면 표시 상태 반영
            Refresh(); // 같은 계좌와 시각의 최신 표시 가져오기
            var focus = show ? enterMarket.gameObject : stockRows[selectedIndex].gameObject; // 현재 화면의 키보드 선택 대상
            input?.SetSelectedGameObject(focus); // 화면 전환 후에도 키보드 탐색 유지
        }

        private void FocusRoomEntry() // 방에서 키보드로 투자 화면을 선택
        {
            var input = EventSystem.current; // 현재 화면 입력 관리자
            if (input != null && input.currentSelectedGameObject == null) // 초기 진입 또는 빈 곳 클릭으로 선택이 없는 상태 확인
            {
                input.SetSelectedGameObject(enterMarket.gameObject); // 투자 화면 열기 버튼에 선택 연결
            }
        }

        private void RefreshRoomHud() // 시장 엔진과 동일한 방의 상태 정보 표시
        {
            if (roomFrame == null) // 방 프리팹이 포함되지 않은 씬인지 확인
            {
                return; // 방 상태 텍스트 접근 생략
            }
            roomDay.text = $"{campaign.TradingDay}일차"; // 현재 캠페인 거래일 표시
            roomClock.text = TimeText(engine.MarketTime); // 실시간 게임 시각 표시
            roomMarketState.text = engine.IsOpen ? "장중" : "장 마감"; // 실제 장 운영 상태
            roomMarketChip.color = engine.IsOpen ? RoomAmber : ActiveRow; // 장중과 마감의 시각 구분
            roomMarketState.color = engine.IsOpen ? RoomBar : Foreground; // 상태 배경과 글자 대비 유지
            roomCash.text = Won(account.Cash); // 최신 계좌 현금 표시
            roomDebt.text = Won(campaign.DebtBalance); // 같은 캠페인의 채무 원금 표시
            roomInterest.text = SettlementInterestText(); // 정산 화면과 일치하는 납부 안내
        }
    }
}
