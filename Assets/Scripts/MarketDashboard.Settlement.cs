using System; // 고정 마감 시각 표기
using UnityEngine; // 정산 영역과 값의 색상
using UnityEngine.EventSystems; // 화면 전환 시 키보드 선택 위치
using UnityEngine.UI; // 정산 텍스트와 거래일 이동 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장 화면의 거래일과 정산 영역
    {
        private Text tradingDay; // 현재 거래일과 데모 한도
        private Text debtBalance; // 현재 채무 원금
        private Text netAssets; // 채무를 반영한 순자산
        private RectTransform settlementPanel; // 마감 후에만 표시하는 정산 화면
        private Text settlementTitle; // 일일 정산 또는 최종 거래일 제목
        private Text settlementDate; // 정산 기준 거래일
        private Text marketChange; // 비용 차감 전 당일 평가액 변동
        private Text livingCostPaid; // 당일 생활비 지출 또는 부족 상태
        private Text interestPaid; // 당일 이자 납부 금액
        private Text dailyChange; // 비용을 반영한 일일 손익
        private Text closingValue; // 정산 후 총평가액
        private Text interestStatus; // 납부 기간과 이자 상태 안내
        private Button payInterest; // 첫 달 이자 납부 버튼
        private Button marketPhaseAction; // 개장 대기 또는 차트와 정산 전환
        private Text marketPhaseCaption; // 투자 화면에서 현재 가능한 동작 이름
        private Button eveningAction; // 정산 이후 저녁 또는 다음 아침 이동
        private bool showingSettlement; // 차트와 별도로 선택한 정산 보기

        private void BuildCampaignHeader(RectTransform frame) // 거래일·채무·순자산 헤더 배치
        {
            Label(frame, "Trading day caption", "거래일", 487, 40, 155, 24, 15, Muted); // 거래일 값 설명
            tradingDay = Label(frame, "Trading day", "", 487, 67, 155, 38, 25, Foreground, bold: true); // 프로토타입의 현재 거래일
            Label(frame, "Debt balance caption", "채무 잔액", 667, 40, 205, 24, 15, Muted); // 상환 대상 원금 설명
            debtBalance = Label(frame, "Debt balance", "", 667, 67, 205, 38, 25, Foreground, bold: true); // 시작 채무 원금 표시
            Label(frame, "Net assets caption", "순자산", 894, 40, 220, 24, 15, Muted); // 채무 차감 후 자산 설명
            netAssets = Label(frame, "Net assets", "", 894, 67, 220, 38, 25, Foreground, bold: true); // 장중 시가에 따른 순자산
        }

        private void BuildSettlementPanel(RectTransform frame) // 장 마감 정산 화면 구성
        {
            marketPhaseAction = OrderButton(frame, "Market phase action", "", 262, 87, 188, 38, ActiveRow, UseMarketPhaseAction); // 차트 위에서 개장 또는 정산 조회
            marketPhaseCaption = marketPhaseAction.GetComponentInChildren<Text>(); // 현재 단계에 맞는 동작 표시
            settlementPanel = Block(frame, "Daily settlement", 330, 170, 730, 568, Panel).rectTransform; // 장중 차트와 동일한 중앙 영역
            settlementTitle = Label(settlementPanel, "Settlement title", "일일 정산", 28, 20, 665, 49, 31, Foreground, bold: true); // 마감 후 정산 제목
            settlementDate = Label(settlementPanel, "Settlement date", "", 28, 70, 674, 30, 17, Muted); // 정산 대상 거래일
            Block(settlementPanel, "Settlement header divider", 28, 115, 674, 1, Border); // 정산 제목과 계정 행 구분선
            marketChange = SettlementValue("Settlement market change", "시장 손익", 132); // 비용 차감 전 자산 변화
            livingCostPaid = SettlementValue("Settlement living cost", "생활비", 178); // 생활비 지출 내역
            interestPaid = SettlementValue("Settlement interest cost", "이자 납부액", 224); // 이자 지출 내역
            dailyChange = SettlementValue("Settlement daily change", "일일 순변동", 270); // 실제 비용 지출 후 변화
            Block(settlementPanel, "Settlement balance divider", 28, 321, 674, 1, Border); // 정산 최종 자산 구분선
            closingValue = SettlementValue("Settlement closing value", "정산 후 총평가액", 333); // 당일 정산 반영 후 자산
            interestStatus = Label(settlementPanel, "Interest status", "", 28, 397, 674, 38, 16, Muted); // 지급 여부와 납부 기한 표시
            payInterest = OrderButton(settlementPanel, "Pay interest", "이자 납부", 28, 474, 228, 52, Row, () => campaign.TryPayInterest()); // 은행 연결 전의 임시 이자 납부
            eveningAction = OrderButton(settlementPanel, "Evening routine", "저녁 생활", 448, 474, 254, 52, ActiveRow, ContinueToEvening); // 정산 확인 후 방 생활로 이동
        }

        private Text SettlementValue(string name, string caption, float top) // 정산 항목 이름과 값 표시
        {
            Label(settlementPanel, name + " caption", caption, 28, top, 265, 39, 18, Muted); // 정산 항목의 이름
            return Label(settlementPanel, name, "", 306, top, 396, 39, 22, Foreground, TextAnchor.MiddleRight, true); // 오른쪽 정렬 금액
        }

        private void UseMarketPhaseAction() // 투자 화면의 현재 단계에 맞는 동작 선택
        {
            if (campaign.Phase == TradingPhase.Morning) // 아침의 남은 준비 시간 확인
            {
                marketSession.WaitForOpening(); // 창을 유지한 채 09시 개장
                return; // 차트와 정산을 전환하지 않음
            }
            showingSettlement = !showingSettlement; // 마감한 날의 차트와 정산 전환
            RefreshSettlement(); // 두 패널의 표시 상태 갱신
        }

        private void ContinueToEvening() // 정산 확인 후 생활 시간 동작
        {
            if (roomMonitor != null) // 저녁 행동이 있는 방 확인
            {
                ShowRoom(true); // 현재 저녁 시각에 방으로 이동
            }
            else // 별도 방 프리팹이 없는 투자 씬
            {
                campaign.TrySleep(); // 시장만 있는 씬에서 다음 아침 진행
            }
        }

        private void RefreshSettlement() // 거래일 상태와 마감 결과 갱신
        {
            tradingDay.text = $"{campaign.TradingDay:D2} / {TradingCampaign.TradingDayLimit}"; // 거래일 진행 정도 표시
            debtBalance.text = Won(campaign.DebtBalance); // 현재 채무 원금 표시
            netAssets.text = SignedWon(campaign.NetAssets); // 종가 또는 현재가 기준 순자산 표시
            var input = EventSystem.current; // 현재 화면의 클릭과 키보드 선택 관리자
            var phase = campaign.Phase; // 현재 거래일의 아침·장중·저녁 상태
            var canSettle = phase == TradingPhase.Evening || phase == TradingPhase.Complete; // 당일 정산 조회 가능 여부
            showingSettlement &= canSettle; // 새 아침이나 장중에는 차트 먼저 표시
            if (phase == TradingPhase.Trading && input?.currentSelectedGameObject == marketPhaseAction.gameObject) // 개장 후 숨겨질 버튼의 키보드 선택 확인
            {
                input.SetSelectedGameObject(stockRows[selectedIndex].gameObject); // 선택 종목으로 키보드 포커스 이동
            }
            marketPhaseAction.gameObject.SetActive(phase != TradingPhase.Trading); // 장중에 불필요한 단계 버튼 숨김
            marketPhaseCaption.text = canSettle ? (showingSettlement ? "차트 보기" : "일일 정산") : "개장까지 대기"; // 현재 가능한 동작 안내
            stockChartPanel.gameObject.SetActive(!showingSettlement); // 기본 투자 화면에 차트 유지
            settlementPanel.gameObject.SetActive(showingSettlement); // 사용자가 정산을 선택했을 때만 표시
            if (!showingSettlement) // 차트를 보고 있는 상태 확인
            {
                return; // 숨겨진 정산 값 갱신 생략
            }

            var closing = campaign.LastSettlement; // 이번 거래일의 실제 정산 결과
            var hasLivingCost = closing.LivingCostPaid > 0; // 생활비 차감 성공 여부
            settlementTitle.text = campaign.IsComplete ? "20거래일 완료" : "일일 정산"; // 마지막 거래일의 종료 표시
            settlementDate.text = $"{closing.Day}거래일 · {TimeText(TimeSpan.FromMinutes(MarketEngine.ClosingMinute))} 마감"; // 현재 생활 시각과 분리한 마감 시각
            marketChange.text = SignedWon(closing.MarketChange); // 장중 시장 손익 표시
            livingCostPaid.text = hasLivingCost ? SignedWon(-closing.LivingCostPaid) : "미납 · 현금 부족"; // 생활비 차감 또는 실패 상태 표시
            livingCostPaid.color = hasLivingCost ? Foreground : CandlestickGraphic.Falling; // 차감하지 못한 생활비 강조
            interestPaid.text = SignedWon(-closing.InterestPaid); // 당일 이자 지출 표시
            dailyChange.text = SignedWon(closing.DailyChange); // 지출을 포함한 당일 순변동 표시
            dailyChange.color = closing.DailyChange < 0 ? CandlestickGraphic.Falling : Foreground; // 일일 자산 감소 강조
            closingValue.text = Won(closing.ClosingValue); // 비용 반영 후 확정 총평가액 표시
            interestStatus.text = SettlementInterestText(); // 첫 달 이자 상태와 기한 표시
            if (campaign.InterestPaid && input?.currentSelectedGameObject == payInterest.gameObject) // 키보드 포커스가 납부 버튼에 남은 상태 확인
            {
                var next = campaign.IsComplete ? marketPhaseAction : eveningAction; // 종료 시 차트 전환, 일반 정산에서는 저녁 행동 선택
                input.SetSelectedGameObject(next.gameObject); // 납부 후에도 유효한 버튼에 키보드 선택 유지
            }
            payInterest.gameObject.SetActive(campaign.InterestPaymentAvailable); // 납부 가능한 날짜의 이자 버튼 표시
            payInterest.interactable = account.Cash >= campaign.MonthlyInterest; // 현금으로 낼 수 있는 이자만 허용
            eveningAction.gameObject.SetActive(!campaign.IsComplete); // 마지막 거래일에 종료 상태 유지
            eveningAction.GetComponentInChildren<Text>().text = roomMonitor == null ? "다음 아침" : "저녁 생활"; // 방 연결에 맞는 저녁 조작 안내
        }

        private string SettlementInterestText() // 첫 달 이자의 현재 상태 문구
        {
            if (campaign.InterestPaid) // 이번 달 고지서의 납부 여부 확인
            {
                return "첫 달 이자 납부 완료"; // 월 이자 완납 상태
            }
            if (campaign.InterestOverdue) // 첫 달 납부 기간 종료 여부 확인
            {
                return $"첫 달 이자 {Won(campaign.MonthlyInterest)} 미납 · 납부 기간 종료"; // 납부하지 않고 기간이 지난 상태
            }
            if (account.Cash < campaign.MonthlyInterest) // 이자 납부에 필요한 현금 확인
            {
                return $"월 이자 {Won(campaign.MonthlyInterest)} · 현금 부족 · {TradingCampaign.InterestDueDay}거래일 정산까지 납부"; // 현금 부족과 납부 기한 안내
            }

            return $"월 이자 {Won(campaign.MonthlyInterest)} · {TradingCampaign.InterestDueDay}거래일 정산까지 납부"; // 지출할 이자와 납부할 수 있는 마지막 날 안내
        }

        private static string SignedWon(long amount) // 변화 방향을 포함한 원화 금액
        {
            if (amount < 0) // 자산 감소 또는 지출 확인
            {
                return "−" + Won(-amount); // 감소 부호와 절대 금액 표시
            }
            return amount > 0 ? "+" + Won(amount) : Won(0); // 증가 부호와 0원 표시
        }
    }
}
