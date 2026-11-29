using System; // 금융 콜백과 원금 단위 계산
using System.Globalization; // 일정한 원화 숫자 형식
using UnityEngine; // 방의 금융 조작 영역과 입력 UI
using UnityEngine.EventSystems; // 금융 대화창과 호출 위치의 키보드 포커스
using UnityEngine.InputSystem; // 금융 대화창 닫기 조작
using UnityEngine.UI; // 요청 금액과 납부 상태 표시

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 은행 창구와 인터넷뱅킹 공통 화면
    {
        private RectTransform repaymentOverlay; // 금융 창의 방 입력 차단 영역
        private Button repaymentOpen; // 투자 화면에서 금융 경로로 가는 버튼
        private Button repaymentClose; // 금융 패널 이전 화면 복귀
        private Button repaymentConfirm; // 원금 상환 요청 버튼
        private Button bankingInterestButton; // 당월 이자 수납 요청 버튼
        private Button bankingSource; // 금융 화면을 연 이전 조작 위치
        private BankingChannel? activeBankingChannel; // 현재 입력 중인 창구 또는 인터넷 구분
        private Text bankingTitle; // 현재 금융 경로의 제목
        private Text bankingInterestStatus; // 이자 고지서와 납부 상태
        private Text bankingFeedback; // 가장 최근 금융 업무 처리 결과
        private Text repaymentBalanceText; // 가용 현금과 남은 원금
        private Text repaymentStatus; // 원금 입력의 가능 여부와 예상 결과
        private InputField repaymentAmount; // 원 단위로 요청할 상환액
        private bool showingDebtRepayment => activeBankingChannel.HasValue; // 방에서 금융 패널을 열었는지 확인

        private void BuildDebtRepayment(RectTransform frame) // 투자 화면에 실제 금융 경로 진입 버튼 배치
        {
            repaymentOpen = OrderButton(frame, "Open debt repayment", "금융 업무", 363, 112, 104, 25, ActiveRow, OpenBankingFromInvestment); // 투자 헤더에서 방의 금융 경로로 이동
        }

        private void BuildRoomBanking() // 실제 방문과 온라인 업무에 사용하는 공통 패널 구성
        {
            var shield = Block(roomFrame, "Banking overlay", 0, 78, 1440, 674, new Color32(4, 9, 17, 216)); // 금융 업무 중 다른 방 조작 차단
            shield.raycastTarget = true; // 패널 밖의 클릭이 뒤쪽 조작으로 전달되지 않도록 설정
            repaymentOverlay = shield.rectTransform; // 위치에 따라 열고 닫을 금융 화면
            var panel = Block(repaymentOverlay, "Banking panel", 350, 95, 740, 484, Panel).rectTransform; // 이자와 원금 입력 카드
            bankingTitle = Label(panel, "Banking title", "", 28, 18, 680, 56, 31, Foreground, bold: true); // 은행 창구 또는 인터넷뱅킹 제목
            repaymentBalanceText = Label(panel, "Banking balances", "", 28, 77, 680, 34, 20, Muted); // 현재 거래에 사용할 현금과 원금
            Block(panel, "Interest divider", 28, 121, 684, 1, Border); // 계좌 잔액과 이자 영역 경계
            bankingInterestStatus = Label(panel, "Banking interest status", "", 28, 128, 440, 62, 18, Foreground); // 현재 이자 고지서와 납부 조건
            bankingInterestButton = OrderButton(panel, "Collect interest", "이자 납부", 472, 137, 240, 44, ActiveRow, SubmitInterestPayment); // 실제 금융 경로로 이자 납부
            Block(panel, "Principal divider", 28, 204, 684, 1, Border); // 이자와 원금 업무 영역 경계
            Label(panel, "Repayment amount caption", "원금 상환액 (원)", 28, 225, 145, 45, 18, Foreground); // 상환 입력의 원화 단위 안내
            var box = Block(panel, "Debt repayment amount", 177, 225, 314, 45, Background); // 원화 금액의 입력 배경
            box.raycastTarget = true; // 클릭으로 상환액 입력창 선택 허용
            var amountText = Label(box.rectTransform, "Debt repayment amount text", "", 11, 0, 292, 45, 22, Foreground); // 정수 상환액 표시
            repaymentAmount = box.gameObject.AddComponent<InputField>(); // 기본 Unity 정수 입력창 사용
            repaymentAmount.targetGraphic = box; // 입력의 선택 강조를 배경에 연결
            repaymentAmount.textComponent = amountText; // 입력한 숫자의 화면 표시 연결
            repaymentAmount.contentType = InputField.ContentType.IntegerNumber; // 상환액을 원 단위 정수로 제한
            repaymentAmount.characterLimit = 19; // 원화 정수의 최대 글자 수
            repaymentAmount.onValueChanged.AddListener(_ => RefreshRepaymentAmount()); // 금액 편집과 처리가능 여부 갱신
            OrderButton(panel, "Maximum debt repayment", "가능한 최대", 502, 225, 210, 45, Row, SelectMaximumRepayment); // 가용 현금으로 가능한 최대 원금 선택
            repaymentStatus = Label(panel, "Debt repayment status", "", 28, 282, 684, 46, 17, Accent); // 입력 규칙 또는 상환 후 원금
            bankingFeedback = Label(panel, "Banking feedback", "", 28, 332, 684, 31, 17, Muted); // 최근 금융 요청의 결과 표시
            repaymentClose = OrderButton(panel, "Close banking", "닫기", 28, 394, 280, 52, Row, CloseDebtRepayment); // 소비 없이 이전 방 화면으로 복귀
            repaymentConfirm = OrderButton(panel, "Confirm debt repayment", "원금 상환", 432, 394, 280, 52, BuyButton, ConfirmDebtRepayment); // 선택한 원금을 현재 금융 경로로 상환
            BindLocaleKey(repaymentConfirm.GetComponentInChildren<Text>(true), "ui.finance.repay_principal"); // 정산 항목과 구분하는 상환 조작의 정확한 번역
            repaymentOverlay.gameObject.SetActive(false); // 은행 방문이나 인터넷뱅킹을 열기 전 금융 화면 숨김
        }

        private void OpenBankingFromInvestment() // 투자 헤더 또는 정산에서 방의 허용된 금융 경로 안내
        {
            if (roomFrame == null || campaign.IsComplete) // 접근 가능한 방과 금융 업무 종료 상태 확인
            {
                return; // 현재 투자 화면 유지
            }
            ShowRoom(true); // 투자 화면을 닫고 금융 업무가 가능한 방으로 이동
            if (campaign.CanUseBanking(BankingChannel.Internet)) // 방에서 실제로 인터넷뱅킹을 사용할 수 있는지 확인
            {
                OpenBanking(BankingChannel.Internet, roomMonitor); // 해금된 인터넷뱅킹으로 이동
                return; // 외출 장소 목록은 열지 않음
            }
            OpenOutingList(roomDoor); // 영업시간과 왕복 비용을 먼저 보는 방문 경로
        }

        private void OpenBanking(BankingChannel channel, Button source) // 실제 장소와 등급이 맞는 금융 경로 열기
        {
            if (!showingRoom || !campaign.CanUseBanking(channel)) // 투자 창 또는 이용할 수 없는 금융 경로 확인
            {
                return; // 현재 방이나 외출 화면 유지
            }
            activeBankingChannel = channel; // 조회와 지급에 사용할 금융 경로 저장
            bankingSource = source; // 닫은 뒤 돌아갈 방이나 창구의 조작 위치
            roomHoveredObject = null; // 금융 화면 아래 방 소품의 포인터 상태 제거
            roomControlsInput.interactable = false; // 금융 화면 뒤의 방 키보드 조작 제한
            roomControlsInput.blocksRaycasts = false; // 금융 화면 뒤의 방 클릭 조작 제한
            outingControlsInput.interactable = false; // 은행 방문 뒤의 귀가와 장소 조작 제한
            outingControlsInput.blocksRaycasts = false; // 은행 방문 화면으로 포인터 전달 방지
            repaymentOverlay.gameObject.SetActive(true); // 방에 배치한 실제 금융 화면 표시
            repaymentOverlay.SetAsLastSibling(); // 현재 위치의 방과 외출 화면 위에 배치
            bankingTitle.text = channel == BankingChannel.Bank ? "은행 창구" : "인터넷뱅킹 · 업무당 10분"; // 금융 경로와 온라인 업무의 비용 안내
            repaymentAmount.SetTextWithoutNotify(Math.Min(campaign.DebtBalance, TradingCampaign.RepaymentUnit).ToString(CultureInfo.InvariantCulture)); // 최초 원금 입력에 상환 한 단위 제시
            bankingFeedback.text = string.Empty; // 이전 금융 업무 결과 초기화
            RefreshDebtRepayment(); // 가용 현금과 최신 고지서 및 처리 조건 표시
            EventSystem.current?.SetSelectedGameObject(repaymentClose.gameObject); // 즉시 결제를 피하는 초기 키보드 선택
        }

        private bool TryHandleBankingInput() // 금융 화면과 하위 방 단축키 사이의 조작 분리
        {
            if (!showingDebtRepayment) // 활성화된 금융 화면 확인
            {
                return false; // 다음 외출이나 방 입력 처리 가능
            }
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true && !repaymentAmount.isFocused) // 숫자 편집을 끝낸 상태의 닫기 조작 확인
            {
                CloseDebtRepayment(); // 금융 감면이나 출금 없이 이전 위치 복귀
            }
            var input = EventSystem.current; // 금융 조작의 현재 UI 선택 관리자
            var selected = input?.currentSelectedGameObject?.GetComponent<Selectable>(); // 커서 또는 키보드의 현재 조작 대상
            if (showingDebtRepayment && (selected == null || !selected.IsInteractable() || !selected.transform.IsChildOf(repaymentOverlay))) // 닫힌 버튼이나 다른 화면으로 이동한 선택 확인
            {
                input?.SetSelectedGameObject(repaymentClose.gameObject); // 활성 금융 화면의 안전한 닫기 위치 복구
            }
            return true; // 현재 금융 화면 아래의 방 단축키 차단
        }

        private void SubmitInterestPayment() // 현재 금융 경로에서 창구 또는 온라인으로 이자 수납
        {
            if (activeBankingChannel is not BankingChannel channel) // 실제 금융 패널의 업무 경로 확인
            {
                return; // 경로가 없는 이자 요청 처리 생략
            }
            var paid = RunBankingAction(() => campaign.TryPayInterest(channel)); // 금액 처리 및 온라인 비용의 프레임 기준 갱신
            if (showingDebtRepayment) // 업무 시간 동안 최종 결산이 형성되었는지 확인
            {
                bankingFeedback.text = paid ? "이번 달 이자를 납부했습니다." : "이자 납부를 완료하지 못했습니다."; // 실제 고지서 처리 결과 전달
                RefreshDebtRepayment(); // 남은 채무 및 닫힌 이자 버튼 정리
            }
        }

        private void ConfirmDebtRepayment() // 원화 금액을 검증하고 현재 금융 경로로 상환
        {
            if (activeBankingChannel is not BankingChannel channel || !long.TryParse(repaymentAmount.text, out var amount)) // 열린 경로 및 정수 원화 형식 검사
            {
                return; // 금액이나 경로가 없는 요청 생략
            }
            var paid = RunBankingAction(() => campaign.TryRepayDebt(channel, amount)); // 시간과 잔고를 재검증하여 실제 상환 요청
            if (paid && campaign.IsComplete) // 원금 완납으로 결산이 확정된 상태 확인
            {
                ShowRoom(false); // 투자 창에 최종 결산 표시
                return; // 닫힌 금융 화면의 결과 문구 갱신 생략
            }
            if (showingDebtRepayment) // 외출 및 투자 화면의 변화 여부 확인
            {
                var payment = Won(amount); // 상환한 실제 금액의 원화 표시
                bankingFeedback.text = paid ? MarketLocale.Format("ui.finance.repayment_complete", $"원금 {payment}을 상환했습니다.", ("amount", payment)) : "입력한 금액을 상환하지 못했습니다."; // 실제 금융 업무 처리 결과의 한영 표시
                RefreshDebtRepayment(); // 남은 채무와 가용 현금 갱신
            }
        }

        private bool RunBankingAction(Func<bool> action) // 납부 결과와 별개로 흐른 업무 시간을 프레임에 반영
        {
            var before = campaign.TimeOfDay; // 처리 전의 공통 게임 시각
            var paid = false; // 금융 요청의 실제 결제 결과
            marketSession.RunRoomAction(() => // 게임 시계와 현실 프레임의 중복 경과 동기화
            {
                paid = action(); // 승인된 요청의 실제 결과 저장
                return paid || campaign.TimeOfDay != before; // 현금 부족이어도 소요된 시간은 반영
            });
            return paid; // 실제 금융 수납 성공 여부 전달
        }

        private void SelectMaximumRepayment() // 예약금을 제외하고 가능한 원금 최대액을 입력
        {
            var available = account.Cash; // 현재 요청에 사용할 수 있는 가용 현금
            var maximum = available >= campaign.DebtBalance ? campaign.DebtBalance : available - available % TradingCampaign.RepaymentUnit; // 전액 또는 유효한 부분 상환액
            repaymentAmount.text = maximum.ToString(CultureInfo.InvariantCulture); // 자동 선택한 금액을 확인 전 입력창에 표시
        }

        private void CloseDebtRepayment() // 금융 업무 종료와 이전 위치의 조작 복구
        {
            activeBankingChannel = null; // 처리할 금융 경로 초기화
            repaymentOverlay.gameObject.SetActive(false); // 금액 입력과 방의 금융 차단막 숨김
            var roomAvailable = showingRoom && !outingsOverlay.gameObject.activeSelf && !roomPanel.gameObject.activeSelf; // 선택할 수 있는 방 조작 상태
            roomControlsInput.interactable = roomAvailable; // 이전 방 키보드 조작 복구
            roomControlsInput.blocksRaycasts = roomAvailable; // 이전 방 포인터 조작 복구
            outingControlsInput.interactable = true; // 방문 장소의 귀가와 기타 업무 조작 복구
            outingControlsInput.blocksRaycasts = true; // 방문 장소 버튼 클릭 복구
            var target = bankingSource != null && bankingSource.IsInteractable() && bankingSource.gameObject.activeInHierarchy ? bankingSource : roomMonitor; // 금융을 열었던 버튼 또는 기본 방 위치
            EventSystem.current?.SetSelectedGameObject(target.gameObject); // 이전 조작 위치로 키보드 선택 이동
            bankingSource = null; // 다음 금융 요청에 앞선 참조 해제
        }

        private void RefreshDebtRepayment() // 현재 금융 경로와 잔고 상태를 표시
        {
            repaymentOpen.gameObject.SetActive(!campaign.IsComplete && roomFrame != null); // 실제 금융 경로로 안내할 수 있는 게임에 버튼 표시
            if (activeBankingChannel is not BankingChannel channel) // 실제 금융 화면을 연 상태인지 확인
            {
                return; // 숨겨진 금융 정보의 화면 갱신 생략
            }
            if (campaign.IsComplete) // 시장이나 상환으로 캠페인이 종료된 상태 확인
            {
                CloseDebtRepayment(); // 완료된 정산에서 금융 입력 제거
                return; // 더 이상 금융 업무 요청 제한
            }
            var available = campaign.CanUseBanking(channel); // 시각 변경 이후에도 업무가 가능한지 확인
            var closed = channel == BankingChannel.Bank ? "은행 영업시간이 끝났습니다." : "자정 전에 업무를 끝낼 수 없습니다."; // 두 경로마다 다른 이용 제한 이유
            bankingInterestStatus.text = available ? SettlementInterestText() : closed; // 현재 고지서 또는 운영 시간 안내
            bankingInterestButton.interactable = campaign.CanPayInterest(channel); // 지급 가능한 고지서에만 요청 허용
            bankingInterestButton.GetComponentInChildren<Text>().text = account.Cash < campaign.MonthlyInterest && !campaign.InterestPaid ? "강제 매도로 납부" : "이자 납부"; // 수동 수납에서 발생할 수 있는 자산 처분 안내
            RefreshRepaymentAmount(); // 가장 최근 시각과 잔고의 원금 확인
        }

        private void RefreshRepaymentAmount() // 현재 경로에서 실행할 원금 상환액의 검증
        {
            var debt = Won(campaign.DebtBalance); // 현재 남은 원화 채무
            var cash = Won(account.Cash); // 상환에 사용할 실제 원화 현금
            repaymentBalanceText.text = MarketLocale.Format("ui.finance.repayment_balances", $"남은 원금 {debt}    가용 현금 {cash}", ("debt", debt), ("cash", cash)); // 상환 전 채무와 잔액의 선택 언어
            var parsed = long.TryParse(repaymentAmount.text, out var amount); // 입력한 원화 정수 검증
            var valid = parsed && activeBankingChannel is BankingChannel channel && campaign.CanRepayDebt(channel, amount); // 실제 경로·원금·가용 현금 확인
            repaymentConfirm.interactable = valid; // 유효한 금액과 경로에서만 실제 상환 가능
            var nextDebt = Won(campaign.DebtBalance - amount); // 유효한 상환 직후의 예상 채무 원금
            var unit = Won(TradingCampaign.RepaymentUnit); // 한 번에 입력할 실제 원화 상환 단위
            repaymentStatus.text = valid ? MarketLocale.Format("ui.finance.repayment_after", $"상환 후 원금 {nextDebt}", ("debt", nextDebt)) : MarketLocale.Format("ui.finance.repayment_increments", $"가용 현금과 남은 채무 범위에서 {unit} 단위로 입력하세요.", ("unit", unit)); // 예상 원금과 상환 가능 조건의 한영 표시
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
                BankruptcyReason.UnpaidInterest => MarketLocale.Text("ui.ending.interest_unpaid", "이자 3개월 연속 미납"), // 월 납부 고지서의 연속 연체 원인
                BankruptcyReason.UnpaidLivingCosts => MarketLocale.Text("ui.ending.living_unpaid", "생활비 3거래일 연속 미납"), // 생계 비용 부족 원인
                _ => MarketLocale.Text("ui.ending.net_assets_low", "순자산이 파산 기준 이하로 3거래일 지속"), // 평가액과 원금 차이의 파산 원인
            },
            CampaignOutcome.Maturity => MarketLocale.Format("ui.ending.principal_outstanding", $"만기 미상환 원금 {Won(campaign.Result.DebtBalance)}", ("amount", Won(campaign.Result.DebtBalance))), // 기한 뒤 잔여 원금 안내
            _ => MarketLocale.Format("ui.ending.repayment_date", $"{campaign.Result.Day}거래일에 채무 전액 상환", ("day", campaign.Result.Day)), // 원금을 마지막으로 갚은 날짜 표시
        };
    }
}
