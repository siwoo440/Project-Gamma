using System; // 원금 상환 단위와 가용 잔고 비교
using System.Globalization; // 정수 원화 입력의 일관된 숫자 형식
using UnityEngine; // 상환 확인창과 입력 영역
using UnityEngine.EventSystems; // 대화창의 키보드 포커스
using UnityEngine.UI; // 상환 금액 입력과 확인 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 투자 창의 원금 상환과 결과 표시
    {
        private RectTransform repaymentOverlay; // 원금 상환 확인창의 전체 차단 영역
        private Button repaymentOpen; // 채무 원금 상환을 여는 버튼
        private Button repaymentConfirm; // 입력한 원금을 상환하는 버튼
        private Text repaymentBalanceText; // 보유 현금과 아직 남은 원금
        private Text repaymentStatus; // 원금 단위와 잔고 검증 결과
        private InputField repaymentAmount; // 상환할 원 단위 금액 입력
        private bool showingDebtRepayment; // 상환 대화창이 열린 상태

        private void BuildDebtRepayment(RectTransform frame) // 장중과 마감 후에 접근할 상환 화면 배치
        {
            repaymentOpen = OrderButton(frame, "Open debt repayment", "채무 상환", 363, 112, 104, 25, ActiveRow, OpenDebtRepayment); // 투자 헤더에서 원금 상환 열기
            var shield = Block(frame, "Debt repayment overlay", 0, 0, frame.sizeDelta.x, frame.sizeDelta.y, new Color32(4, 9, 17, 182)); // 확인을 기다리는 동안 배경 화면 차단
            shield.raycastTarget = true; // 배경에 있는 주문 버튼으로 클릭 전달 방지
            repaymentOverlay = shield.rectTransform; // 입력 패널과 배경을 함께 숨길 참조
            repaymentOverlay.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true; // 단독 대화창에 입력 허용
            var panel = Block(repaymentOverlay, "Debt repayment panel", 420, 240, 600, 330, Panel).rectTransform; // 원금 상환 입력 영역
            Label(panel, "Debt repayment title", "채무 원금 상환", 25, 16, 550, 43, 27, Foreground, bold: true); // 이자 납부와 구분한 원금 제목
            repaymentBalanceText = Label(panel, "Repayment balances", "", 25, 61, 550, 35, 18, Muted); // 보유 현금과 현재 원금 표시
            Label(panel, "Repayment amount caption", "상환액 (원)", 25, 110, 125, 40, 18, Foreground); // 입력 금액의 단위 안내
            var box = Block(panel, "Debt repayment amount", 151, 110, 240, 42, Background); // 원화 금액의 입력 배경
            box.raycastTarget = true; // 클릭으로 입력창을 선택하도록 설정
            var amountText = Label(box.rectTransform, "Debt repayment amount text", "", 11, 0, 218, 42, 21, Foreground); // 현재 입력한 원금 표시
            repaymentAmount = box.gameObject.AddComponent<InputField>(); // 기본 Unity 정수 입력창 사용
            repaymentAmount.targetGraphic = box; // 입력에 적용할 선택 배경
            repaymentAmount.textComponent = amountText; // 키보드 입력의 화면 표기 연결
            repaymentAmount.contentType = InputField.ContentType.IntegerNumber; // 상환액을 원 단위 정수로 제한
            repaymentAmount.characterLimit = 19; // 가용 원화 자료형에 맞춘 최대 글자 수
            repaymentAmount.onValueChanged.AddListener(_ => RefreshRepaymentAmount()); // 입력 직후 실제 상환 가능 여부 표시
            OrderButton(panel, "Maximum debt repayment", "가능한 최대", 401, 110, 174, 42, Row, SelectMaximumRepayment); // 현재 가용 현금으로 선택할 최대 금액
            repaymentStatus = Label(panel, "Debt repayment status", "", 25, 169, 550, 55, 17, Accent); // 상환 조건이나 상환 뒤 잔액 안내
            OrderButton(panel, "Cancel debt repayment", "취소", 25, 251, 255, 46, Row, CloseDebtRepayment); // 상환 없이 투자 화면 복귀
            repaymentConfirm = OrderButton(panel, "Confirm debt repayment", "상환", 320, 251, 255, 46, BuyButton, ConfirmDebtRepayment); // 현재 금액으로 채무 원금 차감
            repaymentOverlay.gameObject.SetActive(false); // 최초 투자 화면은 상환창을 숨김
        }

        private void OpenDebtRepayment() // 게임 안에서 원금 상환 금액 입력 시작
        {
            if (campaign.IsComplete) // 종료한 캠페인에서 채무 변경 차단
            {
                return; // 현재 결산을 유지
            }
            showingDebtRepayment = true; // 키보드 입력과 닫기 처리에 상태 공유
            orderBackgroundInput.interactable = false; // 배경의 종목·거래 조작 일시 중단
            repaymentOverlay.SetAsLastSibling(); // 입력과 확인이 다른 투자 화면 위에 표시
            repaymentOverlay.gameObject.SetActive(true); // 원금 입력창 표시
            repaymentAmount.SetTextWithoutNotify(Math.Min(campaign.DebtBalance, TradingCampaign.RepaymentUnit).ToString(CultureInfo.InvariantCulture)); // 최초 입력에 상환 한 단위 제시
            RefreshRepaymentAmount(); // 가용 현금과 원금에 맞는 상태 반영
            EventSystem.current?.SetSelectedGameObject(repaymentAmount.gameObject); // 금액 입력에 키보드 포커스 연결
        }

        private void SelectMaximumRepayment() // 예약금과 단위를 고려한 최대 상환액 선택
        {
            var available = account.Cash; // 지금 사용할 수 있는 현금
            var maximum = available >= campaign.DebtBalance ? campaign.DebtBalance : available - available % TradingCampaign.RepaymentUnit; // 전액 상환 또는 가장 큰 부분 상환액
            repaymentAmount.text = maximum.ToString(CultureInfo.InvariantCulture); // 확인을 기다리는 입력 금액 설정
        }

        private void ConfirmDebtRepayment() // 최종 검증 후 실제 상환 요청
        {
            if (long.TryParse(repaymentAmount.text, out var amount) && campaign.TryRepayDebt(amount)) // 원화 값 파싱과 계좌 상환 검증
            {
                if (showingDebtRepayment) // 결과 갱신에서 창을 먼저 닫았는지 확인
                {
                    CloseDebtRepayment(); // 정산 또는 일반 투자 화면으로 복귀
                }
            }
        }

        private void CloseDebtRepayment() // 원금 상환 대화창 종료와 배경 입력 복구
        {
            showingDebtRepayment = false; // 투자 창 기본 키보드 조작으로 돌아가기
            repaymentOverlay.gameObject.SetActive(false); // 원금 상환 입력과 배경 차단 해제
            orderBackgroundInput.interactable = !confirmingOrder && !showingReservationList && !showingAccount; // 다른 화면이 열려 있지 않을 때 배경 입력 활성화
            EventSystem.current?.SetSelectedGameObject((campaign.IsComplete ? marketPhaseAction : repaymentOpen).gameObject); // 종료 후에는 결과 전환 버튼에 포커스 부여
        }

        private void RefreshDebtRepayment() // 결과 확정과 현금 변동을 상환 조작에 적용
        {
            repaymentOpen.gameObject.SetActive(!campaign.IsComplete); // 끝난 캠페인에서 상환 입구 숨김
            if (showingDebtRepayment) // 원금 입력 화면이 현재 열린 상태 확인
            {
                if (campaign.IsComplete) // 상환 완료 또는 정산 중 끝난 게임 확인
                {
                    CloseDebtRepayment(); // 확정 결과를 가리는 상환창 닫기
                    return; // 남은 채무에 대한 입출력 갱신 생략
                }
                RefreshRepaymentAmount(); // 게임 시계와 계좌 결과를 최신 상환 조건에 반영
            }
        }

        private void RefreshRepaymentAmount() // 보유 현금과 원금에 맞춘 금액 검사
        {
            repaymentBalanceText.text = $"남은 원금 {Won(campaign.DebtBalance)}    가용 현금 {Won(account.Cash)}"; // 차감 전 계좌와 채무 상태 표시
            var valid = long.TryParse(repaymentAmount.text, out var amount) && campaign.CanRepayDebt(amount); // 원금 범위와 10만 원 단위 확인
            repaymentConfirm.interactable = valid; // 유효한 금액에서만 원금 상환 허용
            repaymentStatus.text = valid ? $"상환 후 원금 {Won(campaign.DebtBalance - amount)}" : $"가용 현금과 남은 채무 범위 내에서 {Won(TradingCampaign.RepaymentUnit)} 단위로 입력하세요."; // 유효한 상환 결과 또는 입력 조건 표시
        }

        private string CampaignOutcomeTitle() => campaign.Result.Outcome switch // 결산 화면의 결과 제목 선택
        {
            CampaignOutcome.Repaid => "청산", // 기한 내 원금 완납
            CampaignOutcome.RepaidEarly => "조기 청산", // 126일 안에 원금 완납
            CampaignOutcome.TopInvestor => "최고의 투자자", // 높은 순자산과 원금 완납
            CampaignOutcome.Bankruptcy => "파산", // 연속 미납이나 자산 기준으로 실패
            CampaignOutcome.Maturity => "만기", // 거래일 한도에서 상환 실패
            _ => "일일 정산" // 종료가 확정되지 않았을 때의 기본 제목
        };

        private string CampaignOutcomeDetail() => campaign.Result.Outcome switch // 결산의 성공 또는 실패 원인 표시
        {
            CampaignOutcome.Bankruptcy => campaign.Result.Reason switch // 파산 조건을 실제 결과와 연결
            {
                BankruptcyReason.UnpaidInterest => "이자 3개월 연속 미납", // 월 납부 고지서의 연속 연체 원인
                BankruptcyReason.UnpaidLivingCosts => "생활비 3거래일 연속 미납", // 생계 비용 부족 원인
                _ => "순자산이 파산 기준 이하로 3거래일 지속", // 평가액과 원금 차이의 파산 원인
            },
            CampaignOutcome.Maturity => $"만기 미상환 원금 {Won(campaign.Result.DebtBalance)}", // 기한 뒤 잔여 원금 안내
            _ => $"{campaign.Result.Day}거래일에 채무 전액 상환", // 원금을 마지막으로 갚은 날짜 표시
        };
    }
}
