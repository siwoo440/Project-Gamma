using System; // 고정 마감 시각 표기
using UnityEngine; // 정산 영역과 값의 색상
using UnityEngine.EventSystems; // 화면 전환 시 키보드 선택 위치
using UnityEngine.UI; // 정산 텍스트와 거래일 이동 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장 화면의 거래일과 정산 영역
    {
        private Text tradingDay; // 현재 거래일과 데모 한도
        private Text totalAssets; // 가용 현금과 예약금 및 주식을 합친 총평가액
        private Text debtBalance; // 현재 채무 원금
        private Text netAssets; // 채무를 반영한 순자산
        private RectTransform settlementPanel; // 마감 후에만 표시하는 정산 화면
        private Text settlementTitle; // 일일 정산 또는 최종 거래일 제목
        private Text settlementDate; // 정산 기준 거래일
        private Text marketChange; // 비용 차감 전 당일 평가액 변동
        private Text livingCostPaid; // 당일 생활비 지출 또는 부족 상태
        private Text interestPaid; // 당일 이자 납부 금액
        private Text forcedSaleLoss; // 낮은 강제 체결가와 매도 비용에 따른 평가액 감소
        private Text principalPaid; // 시장 손익과 분리한 당일 원금 상환액
        private Text campaignResultText; // 최종 엔딩 원인과 투자 기록
        private Text itemPurchasesPaid; // 당일 물품 결제 비용 표시
        private Text dailyChange; // 비용을 반영한 일일 손익
        private Text closingValue; // 정산 후 총평가액
        private Text interestStatus; // 납부 기간과 이자 상태 안내
        private Button payInterest; // 첫 달 이자 납부 버튼
        private Button marketPhaseAction; // 마감 차트와 정산 전환
        private Text marketPhaseCaption; // 투자 화면에서 현재 가능한 동작 이름
        private Button eveningAction; // 정산 이후 저녁 또는 다음 거래일 이동
        private bool showingSettlement; // 차트와 별도로 선택한 정산 보기
        private bool resultAnnounced; // 종료 후 한 차례 기본 정산 전환 기록

        private void BuildCampaignHeader(RectTransform frame) // 거래일·채무·순자산 헤더 배치
        {
            Label(frame, "Trading day caption", "거래일", 478, 40, 110, 24, 15, Muted); // 거래일 값 설명
            tradingDay = Label(frame, "Trading day", "", 478, 67, 110, 38, 23, Foreground, bold: true); // 프로토타입의 현재 거래일
            Label(frame, "Total assets caption", "총평가액", 600, 40, 177, 24, 15, Muted); // 계좌 전체의 시가 합계 설명
            totalAssets = Label(frame, "Total assets", "", 600, 67, 177, 38, 23, Foreground, bold: true); // 실시간 총평가액 표시
            Label(frame, "Debt balance caption", "채무 잔액", 789, 40, 174, 24, 15, Muted); // 상환 대상 원금 설명
            debtBalance = Label(frame, "Debt balance", "", 789, 67, 174, 38, 23, Foreground, bold: true); // 시작 채무 원금 표시
            Label(frame, "Net assets caption", "순자산", 975, 40, 187, 24, 15, Muted); // 채무 차감 후 자산 설명
            netAssets = Label(frame, "Net assets", "", 975, 67, 187, 38, 23, Foreground, bold: true); // 장중 시가에 따른 순자산
        }

        private void BuildSettlementPanel(RectTransform frame) // 장 마감 정산 화면 구성
        {
            marketPhaseAction = OrderButton(frame, "Market phase action", "", 263, 112, 94, 25, ActiveRow, ToggleSettlement); // 차트 위에서 정산 조회
            marketPhaseCaption = marketPhaseAction.GetComponentInChildren<Text>(); // 현재 단계에 맞는 동작 표시
            settlementPanel = Block(frame, "Daily settlement", 330, 170, 730, 568, Panel).rectTransform; // 장중 차트와 동일한 중앙 영역
            settlementTitle = Label(settlementPanel, "Settlement title", "일일 정산", 28, 20, 665, 49, 31, Foreground, bold: true); // 마감 후 정산 제목
            settlementDate = Label(settlementPanel, "Settlement date", "", 28, 70, 674, 30, 17, Muted); // 정산 대상 거래일
            Block(settlementPanel, "Settlement header divider", 28, 115, 674, 1, Border); // 정산 제목과 계정 행 구분선
            marketChange = SettlementValue("Settlement market change", "시장 손익", 117); // 비용 차감 전 자산 변화
            livingCostPaid = SettlementValue("Settlement living cost", "생활비", 154); // 생활비 지출 내역
            interestPaid = SettlementValue("Settlement interest cost", "이자 납부액", 191); // 이자 지출 내역
            forcedSaleLoss = SettlementValue("Settlement forced sale loss", "강제 매도 비용", 228); // 거래 페널티와 수수료 표시
            principalPaid = SettlementValue("Settlement principal paid", "원금 상환액", 265); // 원금을 줄인 출금 표시
            itemPurchasesPaid = SettlementValue("Settlement item purchases", "아이템 구매", 298); // 시장 손익과 다른 생활 구매비
            dailyChange = SettlementValue("Settlement daily change", "일일 순변동", 330); // 실제 비용과 원금 상환 후 변화
            Block(settlementPanel, "Settlement balance divider", 28, 371, 674, 1, Border); // 정산 최종 자산 구분선
            closingValue = SettlementValue("Settlement closing value", "정산 후 총평가액", 374); // 당일 정산 반영 후 자산
            interestStatus = Label(settlementPanel, "Interest status", "", 28, 425, 674, 39, 16, Muted); // 지급 여부와 납부 기한 표시
            campaignResultText = Label(settlementPanel, "Campaign result", "", 28, 411, 674, 120, 19, Foreground); // 종료 원인과 최종 투자 기록
            payInterest = OrderButton(settlementPanel, "Pay interest", "납부 경로", 28, 474, 228, 52, Row, OpenBankingFromInvestment); // 투자 정산에서 실제 이자 수납 경로로 이동
            eveningAction = OrderButton(settlementPanel, "Evening routine", "저녁 생활", 448, 474, 254, 52, ActiveRow, ContinueToEvening); // 정산 확인 후 방 생활로 이동
        }

        private Text SettlementValue(string name, string caption, float top) // 정산 항목 이름과 값 표시
        {
            Label(settlementPanel, name + " caption", caption, 28, top, 265, 39, 18, Muted); // 정산 항목의 이름
            return Label(settlementPanel, name, "", 306, top, 396, 39, 22, Foreground, TextAnchor.MiddleRight, true); // 오른쪽 정렬 금액
        }

        private void ToggleSettlement() // 차트와 정산 화면 전환
        {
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
                marketSession.Sleep(); // 시장만 있는 씬에서 다음 날 개장
            }
        }

        private void RefreshSettlement() // 거래일 상태와 마감 결과 갱신
        {
            tradingDay.text = $"{campaign.TradingDay:D2} / {campaign.LastTradingDay}"; // 개설 조건의 마지막 거래일까지 진행 정도 표시
            totalAssets.text = Won(account.TotalValue); // 포트폴리오·정산과 일치하는 현재 총평가액
            debtBalance.text = Won(campaign.DebtBalance); // 현재 채무 원금 표시
            netAssets.text = SignedWon(campaign.NetAssets); // 좁은 헤더에서 순자산의 부호 표시
            netAssets.color = campaign.NetAssets < 0 ? fallingTone : Foreground; // 좁은 상태 표시와 보정 색의 일치
            var input = EventSystem.current; // 현재 화면의 클릭과 키보드 선택 관리자
            var canSettle = !engine.IsOpen; // 정산 결과가 있는 상태 확인
            showingSettlement &= canSettle; // 새 거래일에는 차트 먼저 표시
            if (campaign.IsComplete && !resultAnnounced) // 이 거래일에 캠페인 종료를 처음 인식한 상태
            {
                showingSettlement = true; // 완료 결과를 먼저 보여 준 뒤 차트 전환 허용
                resultAnnounced = true; // 이후 시세 조회 중 강제 정산 전환 방지
            }
            if (!canSettle && input?.currentSelectedGameObject == eveningAction.gameObject) // 방이 없는 씬에서 다음 날을 선택한 경우
            {
                input.SetSelectedGameObject(stockRows[selectedIndex].gameObject); // 선택 종목으로 키보드 포커스 이동
            }
            marketPhaseAction.gameObject.SetActive(canSettle); // 정산 결과가 있는 날의 전환 버튼 표시
            marketPhaseCaption.text = showingSettlement ? "차트 보기" : "일일 정산"; // 선택 가능한 다른 화면 표시
            stockChartPanel.gameObject.SetActive(!showingSettlement); // 기본 투자 화면에 차트 유지
            settlementPanel.gameObject.SetActive(showingSettlement); // 사용자가 정산을 선택했을 때만 표시
            if (!showingSettlement) // 차트를 보고 있는 상태 확인
            {
                return; // 숨겨진 정산 값 갱신 생략
            }

            var closing = campaign.LastSettlement; // 이번 거래일의 실제 정산 결과
            var hasLivingCost = closing.LivingCostPaid > 0; // 생활비 차감 성공 여부
            settlementTitle.text = campaign.IsComplete ? CampaignOutcomeTitle() : "일일 정산"; // 청산·파산·만기에 맞춘 제목
            var closeTime = campaign.IsComplete ? campaign.TimeOfDay : TimeSpan.FromMinutes(MarketEngine.ClosingMinute); // 장중 성공도 실제 종료 시각으로 표시
            settlementDate.text = $"{closing.Day}거래일 · {TimeText(closeTime)} {(campaign.IsComplete ? "종료" : "마감")}"; // 결과 유형과 정산 시각 표시
            marketChange.text = DirectionWon(closing.MarketChange); // 장중 시장 손익 표시
            marketChange.color = closing.MarketChange < 0 ? fallingTone : closing.MarketChange > 0 ? risingTone : Foreground; // 손익 화살표에 같은 보정 색 추가
            livingCostPaid.text = hasLivingCost ? SignedWon(-closing.LivingCostPaid) : closeTime.TotalMinutes < MarketEngine.ClosingMinute ? "정산 전 종료" : "미납 · 현금 부족"; // 생활비 차감 결과 또는 장중 종료 표시
            livingCostPaid.color = hasLivingCost ? Foreground : fallingTone; // 차감하지 못한 생활비 강조
            interestPaid.text = SignedWon(-closing.InterestPaid); // 당일 이자 지출 표시
            forcedSaleLoss.text = SignedWon(-closing.ForcedSaleLoss); // 강제 매도의 실제 평가액 손실 표시
            forcedSaleLoss.color = closing.ForcedSaleLoss > 0 ? fallingTone : Foreground; // 강제 매도로 생긴 지출 강조
            principalPaid.text = SignedWon(-closing.PrincipalPaid); // 이자와 분리하여 차감한 원금 표시
            itemPurchasesPaid.text = SignedWon(-closing.ItemPurchases); // 계좌에서 결제한 당일 아이템 구매비
            dailyChange.text = DirectionWon(closing.DailyChange); // 지출을 포함한 당일 순변동 표시
            dailyChange.color = closing.DailyChange < 0 ? fallingTone : closing.DailyChange > 0 ? risingTone : Foreground; // 일일 자산 감소 강조
            closingValue.text = Won(closing.ClosingValue); // 비용 반영 후 확정 총평가액 표시
            interestStatus.text = closing.RescueGrant > 0 ? $"파산 위기 구제금 {SignedWon(closing.RescueGrant)}\n{SettlementInterestText()}" : SettlementInterestText(); // 당일 구제금과 월 이자 상태 표시
            interestStatus.enabled = !campaign.IsComplete; // 최종 결과에서는 당월 납부 안내 숨김
            campaignResultText.enabled = campaign.IsComplete; // 캠페인 최종 결산 정보 표시
            endingEntry.gameObject.SetActive(campaign.IsComplete); // 확정 결과에서만 해당 에필로그에 접근
            if (campaign.IsComplete) // 최종 결산이 확정된 상태 확인
            {
                var result = campaign.Result; // 이후 차트를 보더라도 고정된 결산 기록
                var detail = CampaignOutcomeDetail(); // 마지막 거래일의 설명과 실제 종료 사유
                var assets = SignedWon(result.NetAssets); // 최종 자산의 원화 금액
                var trades = $"{result.TradeCount:N0}"; // 실제 체결 기록의 개수
                var profit = Won(result.MaximumProfit); // 실제 최고 수익
                var loss = SignedWon(result.MaximumLoss); // 실제 최대 손실
                campaignResultText.text = MarketLocale.Format("ui.ending.rollup", $"{detail}\n최종 순자산 {assets}    거래 {trades}건\n최대 이익 {profit}    최대 손실 {loss}", ("detail", detail), ("assets", assets), ("trades", trades), ("profit", profit), ("loss", loss)); // 실제 결과와 거래 성과의 한영 요약
            }
            if (campaign.InterestPaid && input?.currentSelectedGameObject == payInterest.gameObject) // 키보드 포커스가 납부 버튼에 남은 상태 확인
            {
                var next = campaign.IsComplete ? marketPhaseAction : eveningAction; // 종료 시 차트 전환, 일반 정산에서는 저녁 행동 선택
                input.SetSelectedGameObject(next.gameObject); // 납부 후에도 유효한 버튼에 키보드 선택 유지
            }
            payInterest.gameObject.SetActive(campaign.InterestPaymentAvailable && roomFrame != null); // 아직 미납이고 금융 경로가 있는 경우에 표시
            payInterest.GetComponentInChildren<Text>(true).text = campaign.InternetBankingUnlocked ? "인터넷뱅킹" : "은행 방문"; // 숨겨진 버튼에도 현재 등급의 이자 납부 경로 표기
            eveningAction.gameObject.SetActive(!campaign.IsComplete); // 마지막 거래일에 종료 상태 유지
            eveningAction.GetComponentInChildren<Text>(true).text = roomMonitor == null ? "다음 거래일" : "저녁 생활"; // 완료 후 숨겨진 버튼에도 방 복귀 문구 표기
        }

        private string SettlementInterestText() // 이번 달 이자 고지서 상태 문구
        {
            if (campaign.InterestDeferredThisMonth) // 은행에서 당월 이자를 정상 이월한 상태
            {
                return "이번 달 이자 · 다음 달로 이월"; // 현재 달의 재결제 또는 연체 대신 이월 안내
            }
            if (campaign.InterestPaid) // 이번 달 고지서의 납부 여부 확인
            {
                return MarketLocale.Format("ui.finance.month_paid", $"{campaign.Month}개월차 이자 납부 완료", ("month", campaign.Month)); // 실제로 납부한 달의 표시 언어
            }
            if (campaign.InterestOverdue) // 첫 달 납부 기간 종료 여부 확인
            {
                var unpaid = Won(campaign.MonthlyInterest); // 아직 내지 않은 실제 고지서의 금액
                return MarketLocale.Format("ui.finance.month_overdue", $"{campaign.Month}개월차 이자 연체 {campaign.ConsecutiveOverdue}회 · 미납 {unpaid}", ("month", campaign.Month), ("count", campaign.ConsecutiveOverdue), ("amount", unpaid)); // 미납 원화와 실제 연체 횟수 번역
            }
            if (campaign.AutoTransferFailedThisMonth) // 현금 부족으로 자동이체가 건너뛴 고지서 확인
            {
                return MarketLocale.Format("ui.finance.auto_failed_due", $"자동이체 실패 · 현금 부족 · {campaign.InterestDueTradingDay}거래일까지 직접 납부", ("day", campaign.InterestDueTradingDay)); // 자동 납부 실패와 실제 납부 기한 번역
            }
            if (account.Cash < campaign.MonthlyInterest) // 이자 납부에 필요한 현금 확인
            {
                var payment = Won(campaign.MonthlyInterest); // 실제 월 이자 원화 금액의 같은 표기
                var discount = $"{MarketAccount.ForcedSaleDiscount * 100m:0}"; // 강제 매도에 사용하는 실제 할인율
                return MarketLocale.Format("ui.finance.interest_forced_after_reservations", $"월 이자 {payment} · 매수 준비금 반환 후 부족분은 {discount}% 낮게 매도", ("amount", payment), ("discount", discount)); // 충당 절차와 할인율의 한영 안내
            }

            var amount = Won(campaign.MonthlyInterest); // 실제로 납부할 고지서 원화 금액
            return MarketLocale.Format("ui.finance.interest_due", $"월 이자 {amount} · {campaign.InterestDueTradingDay}거래일까지 납부", ("amount", amount), ("day", campaign.InterestDueTradingDay)); // 기존 월 이자와 마지막 납부일을 같은 값으로 번역
        }

        private static string DirectionWon(long amount) => (amount > 0 ? "▲ " : amount < 0 ? "▼ " : "— ") + SignedWon(amount); // 색 없이 전달하는 방향 기호와 금액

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
