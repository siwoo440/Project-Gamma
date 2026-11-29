using System; // 행동 조건과 공통 시각 정보
using System.Text; // 달력에 표시하는 게임 일정 구성
using UnityEngine; // 게임 생활 화면의 글자 정렬
using UnityEngine.UI; // 방 소품의 확인 및 우편 탐색 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 우편·식사·취침과 거래일 일정의 방 화면
    {
        private static readonly string[] RoomWeekdayNames = { "월", "화", "수", "목", "금" }; // 거래일 이름 표시 순서
        private bool roomMailPanelOpen; // 우편 화면에서만 문서 탐색 조작 허용
        private int roomMailIndex; // 현재 읽고 있는 문서 순번
        private Button roomMailOlder; // 이전 우편 보기
        private Button roomMailNewer; // 다음 우편 보기
        private Text roomSummary; // 남은 생활 시간과 방의 미확인 우편 수
        private Button roomInternetBanking; // 휴대폰에서 인터넷뱅킹을 여는 조작
        private Button phoneBankingSource; // 현재 휴대폰 화면의 원래 방 조작

        private int ReadRoomMailCount => campaign.RoomMail.Count - campaign.UnreadMailCount; // 다시 볼 수 있는 문서 수

        private void BuildRoomMailPaging(RectTransform card) // 읽은 문서의 이전과 다음 탐색 조작
        {
            roomMailOlder = OrderButton(card, "Older room mail", "이전 우편", 30, 284, 136, 39, Row, () => ChangeRoomMailPage(-1)); // 더 오래된 문서 열기
            roomMailNewer = OrderButton(card, "Newer room mail", "다음 우편", 176, 284, 136, 39, Row, () => ChangeRoomMailPage(1)); // 더 새로운 문서 열기
        }

        private void OpenRoomMailbox(Button source) // 현관 우편함의 읽기 및 보관 문서 조회
        {
            roomMailIndex = ReadRoomMailCount - 1; // 가장 최근에 읽은 문서로 진입
            OpenRoomPanel(source, "우편함", RoomMailText, "새 우편 읽기 · 10분", ReadRoomMailbox, () => campaign.CanReadRoomMail); // 미확인 문서가 있을 때의 실제 열람 비용
            roomMailPanelOpen = true; // 문서 이전과 다음 버튼 표시 상태
            RefreshRoomPanel(); // 보관 문서와 새 우편 상태 갱신
        }

        private void ReadRoomMailbox() // 새로 배달된 우편을 확인하고 최근 문서 표시
        {
            if (marketSession.RunRoomAction(campaign.TryReadRoomMail)) // 유효한 우편 확인 동작과 시계 진행
            {
                roomMailIndex = ReadRoomMailCount - 1; // 실제로 읽은 문서 중 최신 문서 표시
                RefreshRoomPanel(); // 달라진 문서 본문과 확인 버튼 안내
            }
        }

        private void ChangeRoomMailPage(int offset) // 보관 문서의 표시 순번 변경
        {
            var next = roomMailIndex + offset; // 열린 문서에서 이동할 순번
            if (next >= 0 && next < ReadRoomMailCount) // 확인한 문서의 이동 범위 검사
            {
                roomMailIndex = next; // 열람 중인 우편 순번 선택
                RefreshRoomPanel(); // 선택한 문서의 본문과 페이지 조작 표시
            }
        }

        private void RefreshRoomMailPaging() // 현재 문서 위치에 맞는 페이지 버튼 상태
        {
            var canPage = roomMailPanelOpen && ReadRoomMailCount > 1; // 읽을 수 있는 문서가 두 건 이상인 상태
            roomMailOlder.gameObject.SetActive(canPage); // 여러 문서에서 이전 탐색 표시
            roomMailNewer.gameObject.SetActive(canPage); // 여러 문서에서 다음 탐색 표시
            roomMailOlder.interactable = canPage && roomMailIndex > 0; // 첫 문서 이전으로 이동 제한
            roomMailNewer.interactable = canPage && roomMailIndex + 1 < ReadRoomMailCount; // 마지막 문서 다음으로 이동 제한
        }

        private string RoomMailText() // 현재 열람 문서의 수신일·종류·기한 표시
        {
            var status = campaign.UnreadMailCount == 0 ? "새 우편 없음" : $"새 우편 {campaign.UnreadMailCount}건"; // 읽지 않은 우편물의 실제 수
            if (campaign.UnreadMailCount > 0 && !campaign.IsComplete) // 확인 가능한 날짜에 남은 우편이 있는 상태
            {
                status += campaign.CanReadRoomMail ? $" · {RoomActionTiming(TradingCampaign.MailReadMinutes)}" : " · 자정 전 열람 시간이 부족합니다."; // 우편 확인 시각과 자정 전 제약 표시
            }
            if (roomMailIndex < 0) // 아직 읽은 문서가 없는 상태 확인
            {
                return status; // 수신 정보만 표시
            }
            var mail = campaign.RoomMail[roomMailIndex]; // 확인한 우편 중 선택한 문서 조회
            var details = mail.Kind switch // 문서 종류에 따른 발송 내용 선택
            {
                RoomMailKind.GuaranteeContract => $"보증 계약서\n보증 채무 {Won(mail.Amount)} · 월 이자율 {campaign.DifficultySettings.MonthlyInterestRate * 100m:0.0}%\n상환 기한 {mail.DueDay}거래일", // 시작 채무와 계약 기한 표시
                RoomMailKind.DebtDemand => $"강민호 명의 상환 독촉장\n채무 원금 {Won(mail.Amount)}\n상환 기한 {mail.DueDay}거래일", // 채권자의 도입부 독촉장
                RoomMailKind.InterestNotice => $"이자 고지서\n납부액 {Won(mail.Amount)} · {mail.DueDay}거래일까지", // 해당 거래월의 공식 이자 금액과 기한
                RoomMailKind.InterestReminder => $"납부 기간 시작 이틀 전 안내\n예상 이자 {Won(mail.Amount)} · {mail.DueDay}거래일까지", // 다음 거래월의 예상 금액과 기한
                RoomMailKind.AutoTransferFailed => $"자동이체 실패 · 현금 부족\n이자 {Won(mail.Amount)} · {mail.DueDay}거래일까지 직접 납부", // 현금을 확보한 뒤 직접 납부할 기한 안내
                _ => $"이자 연체 독촉장\n미납액 {Won(mail.Amount)} · 납부 기한 {mail.DueDay}거래일" // 연체 발생 시점의 독촉 안내
            };
            return $"{details}\n{mail.ArrivalDay}거래일 수신 · {roomMailIndex + 1}/{ReadRoomMailCount}\n\n{status}"; // 문서 본문과 현재 우편함 상태 연결
        }

        private void OpenRoomFridge(Button source) // 냉장고에서 실제 식료품과 식사 결과 확인
        {
            OpenRoomPanel(source, "냉장고", RoomFridgeText, "식사 · 20분", () => marketSession.RunRoomAction(campaign.TryEatMeal), () => campaign.CanEatMeal); // 재고와 당일 시각이 유효할 때 식사 실행
        }

        private string RoomFridgeText() // 재고·소요 시간·할인·미납 상태 안내
        {
            var stock = $"식료품 {campaign.GroceryDays}일분"; // 식사에 사용할 수 있는 남은 재료 표시
            if (campaign.MealEaten) // 당일 할인이 이미 적용된 상태 확인
            {
                var result = campaign.LastSettlement.Day == campaign.TradingDay && campaign.LastSettlement.LivingCostPaid == 0L ? " · 현금 부족으로 미납" : string.Empty; // 현금 부족 시 할인된 비용의 미납 상태 표시
                return $"{stock}\n오늘 식사를 마쳤습니다.\n오늘 생활비 {Won(campaign.EffectiveLivingCost)}{result}"; // 당일 실제 생활비와 현재 정산 결과
            }
            if (campaign.GroceryDays == 0) // 냉장고에 식사 재료가 없는 상태 확인
            {
                return $"{stock}\n식사할 식료품이 없습니다.\n생활비 절감 {Won(TradingCampaign.MealSavings)} · 소요 20분"; // 이용 조건과 식사 효과 표시
            }
            var availability = campaign.CanEatMeal ? RoomActionTiming(TradingCampaign.MealMinutes) : campaign.IsComplete ? "캠페인이 종료되었습니다." : "자정 전에 식사를 마칠 수 없습니다."; // 행동의 예상 완료 시점 또는 제한 사유
            return $"{stock}\n식사하면 오늘 생활비가 {Won(TradingCampaign.MealSavings)} 줄어듭니다.\n{availability}"; // 실행 직전 식사의 효과와 시간
        }

        private void OpenRoomNewspaper(Button source) // 신문 열람과 실제 공개 시점 연결
        {
            OpenRoomPanel(source, "신문", RoomNewspaperText, "신문 읽기 · 20분", () => marketSession.RunRoomAction(campaign.TryReadNewspaper), () => campaign.CanReadNewspaper); // 실제로 기다린 뒤 신문 공개
        }

        private string RoomNewspaperText() // 전일 시장 통계와 예정 기사 1건 표시
        {
            if (!campaign.NewspaperRead) // 해당 날짜에 신문을 이미 읽은 상태 확인
            {
                var timing = campaign.CanReadNewspaper ? RoomActionTiming(TradingCampaign.NewspaperMinutes) : campaign.IsComplete ? "캠페인이 종료되었습니다." : "자정 전에 열람을 마칠 수 없습니다."; // 신문 열람 예상 시간 또는 제한 사유
                return $"전일 시장 요약과 오늘 예정 기사 1건을 확인합니다.\n{timing}"; // 읽기 전 행동 효과 표시
            }
            var previous = campaign.PreviousMarketSummary; // 전 거래일에 실제로 집계한 시세 정보
            var average = $"{previous.AverageReturn:+0.00%;-0.00%;0.00%}"; // 동일한 상승과 하락을 보존하는 등락률 값
            var marketText = previous.Day == 0 ? MarketLocale.Text("ui.room.first_day_no_summary", "첫 거래일에는 전일 시장 기록이 없습니다.") : MarketLocale.Format("ui.room.newspaper_summary", $"{previous.Day}거래일 · 평균 {average}\n상승 {previous.AdvancingStocks}종목 · 하락 {previous.DecliningStocks}종목", ("day", previous.Day), ("average", average), ("advancing", previous.AdvancingStocks), ("declining", previous.DecliningStocks)); // 전 거래일 시장 요약의 실제 수치와 영어 문구 연결
            var headline = campaign.NewspaperPreview is MarketNews item ? LocalizedArticleTitle(item) : MarketLocale.Text("ui.room.no_scheduled_article", "예정 기사가 없습니다."); // 이미 확인한 기사에만 선택 언어 적용
            return $"{marketText}\n\n{MarketLocale.Text("ui.room.today_scheduled_article", "오늘 예정 기사")}\n{headline}"; // 시장 현황과 사전 공개 제목 구분
        }

        private void OpenRoomBed(Button source) // 폐장 시각과 정상 취침 후 09:00 기상 연결
        {
            OpenRoomPanel(source, "침대", RoomBedText, "취침", SleepFromRoomPanel, () => campaign.Phase == TradingPhase.Evening); // 폐장 이후 수동 취침과 다음 거래일 개장
        }

        private void SleepFromRoomPanel() // 취침 요청의 확인 화면 닫기와 다음 거래일 진입
        {
            CloseRoomPanel(); // 방에 키보드 포커스 복귀
            PlayEffect("sleep"); // 취침이 가능한 방 조작의 전환음
            marketSession.Sleep(); // 정상 취침 후 다음 거래일 시작
        }

        private string RoomBedText() // 취침 가능 조건과 다음 거래일 예상 개장 시각
        {
            if (campaign.IsComplete) // 최종 정산 이후인지 확인
            {
                return "캠페인이 종료되었습니다."; // 취침으로 이미 끝난 날짜 진행 차단
            }
            if (campaign.Phase == TradingPhase.Trading) // 아직 장이 열려 있는 상태 확인
            {
                return "취침 가능 시각은 15:30 이후입니다.\n24:00까지 취침하지 않으면 다음 거래일 10:00에 일어납니다."; // 폐장 및 강제 취침 경계 안내
            }
            var next = RoomWeekdayNames[(campaign.TradingWeekday + 1) % RoomWeekdayNames.Length]; // 주말을 압축한 다음 거래 요일
            return $"{campaign.TradingDay + 1}거래일 ({next}) 09:00에 일어납니다.\n24:00 자동 취침 시 다음 거래일 10:00에 일어납니다."; // 정상 취침과 자정 취침의 실제 시각
        }

        private void OpenRoomPhone(Button source) // 휴대폰 알림을 읽는 생활 시간과 납부 상태 연결
        {
            var checkedAlerts = false; // 현재 휴대폰 진입에서 알림을 확인한 상태
            OpenRoomPanel(source, "휴대폰", () => checkedAlerts ? RoomInterestSummary() : RoomActionTiming(TradingCampaign.PhoneMinutes), "알림 확인 · 10분", () => // 알림을 확인하기 전 시간 안내와 버튼
            {
                checkedAlerts = marketSession.RunRoomAction(() => campaign.TryAdvanceRoomAction(TradingCampaign.PhoneMinutes)); // 알림 읽기의 시간과 시장 진행
                RefreshRoomPanel(); // 확인 후 현재 날짜의 이자 납부 상태 표시
            }, () => !checkedAlerts && !campaign.IsComplete && campaign.GetRoomActionDuration(TradingCampaign.PhoneMinutes) < campaign.MinutesUntilMidnight); // 한 화면에서 반복 실행과 자정 중복 제한
            phoneBankingSource = source; // 휴대폰 화면에서만 온라인 업무 진입 표시
            RefreshPhoneBanking(); // 현재 등급과 남은 시간에 맞춘 인터넷뱅킹 표시
        }

        private void BuildRoomPhoneBanking(RectTransform card) // 휴대폰의 알림 읽기와 별도로 금융 입구 구성
        {
            roomInternetBanking = OrderButton(card, "Open internet banking", "인터넷뱅킹", 345, 280, 285, 42, ActiveRow, OpenPhoneBanking); // 등급이 열어 주는 온라인 금융 조작
            roomInternetBanking.gameObject.SetActive(false); // 휴대폰을 열기 전 은행 버튼 숨김
        }

        private void RefreshPhoneBanking() // 인터넷뱅킹의 실제 해금과 이용 시간 표시
        {
            itemPhoneEntry.gameObject.SetActive(phoneBankingSource != null); // 휴대폰에서만 정보 확인권 구매 조작
            itemPhoneEntry.interactable = campaign.InternetBankingUnlocked && !campaign.IsComplete; // D등급과 캠페인 진행 상태 확인
            itemPhoneEntry.GetComponentInChildren<Text>(true).text = campaign.InternetBankingUnlocked ? "정보 확인 서비스 구매" : "정보 확인 서비스 · D등급"; // 구입 경로와 해금 조건 표시
            roomInternetBanking.gameObject.SetActive(phoneBankingSource != null); // 휴대폰 패널에만 온라인 금융 버튼 표시
            roomInternetBanking.interactable = campaign.CanUseBanking(BankingChannel.Internet); // 방의 위치와 계좌 등급 확인
            roomInternetBanking.GetComponentInChildren<Text>(true).text = campaign.InternetBankingUnlocked ? "인터넷뱅킹 · 업무당 10분" : "인터넷뱅킹 · D등급 해금"; // 숨겨진 버튼에도 현재 등급의 이용 조건 표기
        }

        private void OpenPhoneBanking() // 휴대폰에서 인터넷뱅킹의 실제 업무 화면으로 이동
        {
            var source = phoneBankingSource; // 휴대폰 패널을 닫기 전 원래 방 버튼 저장
            CloseRoomPanel(); // 알림 확인 대화창 닫기
            OpenBanking(BankingChannel.Internet, source); // 방 안의 승인된 온라인 금융 화면 표시
        }

        private void OpenRoomCalendar(Button source) => OpenRoomPanel(source, "달력", RoomCalendarText); // 고정비와 이자 일정을 0분으로 확인

        private string RoomCalendarText() // 거래 주·월·이자 기한·마감 일정 표시
        {
            var schedule = new StringBuilder(); // 기존 거래 규칙의 현재 일정 문구
            schedule.AppendLine($"{campaign.TradingWeek}거래 주 · {RoomWeekdayNames[campaign.TradingWeekday]}요일 · {campaign.Month}개월차 {campaign.DayOfMonth}거래일"); // 가상 달력 기준의 오늘 위치
            schedule.AppendLine($"장 운영 09:00~15:30 · 생활비 정산 15:30"); // 시장과 자동 생활비 정산 시각
            schedule.AppendLine(RoomInterestSummary()); // 현재 월의 납부 금액과 기한
            schedule.Append($"캠페인 상환 기한 {campaign.LastTradingDay}거래일"); // 원금 상환의 최종 거래일 안내
            if (campaign.TomorrowPaperHeadline is MarketNews item) // 구매한 경제지로 내일 기사를 확인한 상태
            {
                var title = LocalizedArticleTitle(item); // 얻은 다음 거래일 기사의 선택 언어
                schedule.AppendLine().Append(MarketLocale.Format("ui.room.paper_headline", $"경제지 · {title}", ("title", title))); // 경제지의 실제 공개 제목 번역
            }
            AppendKnownRoomEvents(schedule); // 발행된 기사에서 확인한 후속 일정 추가
            return schedule.ToString(); // 달력의 읽기 전용 내용 반환
        }

        partial void AppendKnownRoomEvents(StringBuilder body); // 알려진 후속 기사 일정을 선택적으로 연결하는 달력 확장

        private string RoomInterestSummary() // HUD와 애플리케이션의 같은 납부 일자 안내
        {
            if (campaign.InterestPaid || campaign.InterestOverdue || campaign.InterestDeferredThisMonth) // 납부 또는 연체가 확정된 당월 상태 확인
            {
                return SettlementInterestText(); // 기존 정산과 동일한 납부·연체 안내 사용
            }
            if (campaign.AutoTransferFailedThisMonth) // 수동으로 납부할 수 있는 자동 출금 실패 확인
            {
                return MarketLocale.Format("ui.room.auto_failed_short", $"자동이체 실패 · {campaign.InterestDueTradingDay}거래일까지 납부", ("day", campaign.InterestDueTradingDay)); // 방 상태바에 표시할 짧은 금융 경고 번역
            }
            var amount = Won(campaign.MonthlyInterest); // 원화로 표시할 실제 이자 금액
            return MarketLocale.Format("ui.room.interest_due_short", $"이자 {amount} · {campaign.InterestDueTradingDay}거래일까지", ("amount", amount), ("day", campaign.InterestDueTradingDay)); // 동일한 납부 금액과 날짜의 한영 표시
        }

        private string RoomActionTiming(int minutes) // 행동 종료 시각과 시장·이자 기한 충돌 계산
        {
            minutes = campaign.GetRoomActionDuration(minutes); // 커피의 실제 장중 및 생활 시간 단축 적용
            var start = (int)campaign.TimeOfDay.TotalMinutes; // 현재 공유 캠페인 시각의 분
            var end = start + minutes; // 예정 행동을 마치는 당일 시각
            if (end >= 24 * 60) // 예정 종료가 자정에 닿는 경우 확인
            {
                return $"소요 {minutes}분 · 24:00 자동 취침"; // 자정 이후 자동 날짜 전환 안내
            }
            var overlapsClosing = start < MarketEngine.ClosingMinute && end >= MarketEngine.ClosingMinute; // 장중 출발과 폐장 경계 충돌 확인
            var closing = overlapsClosing ? " · 장 마감과 겹침" : string.Empty; // 행동 도중 주문 가능 시간 종료 표시
            var due = overlapsClosing && !campaign.InterestPaid && !campaign.InterestOverdue && !campaign.InterestDeferredThisMonth && campaign.InterestDueTradingDay == campaign.TradingDay ? " · 오늘 이자 납부 기한" : string.Empty; // 이번 달 납부 마지막 날까지 겹치는지 표시
            return $"소요 {minutes}분 · {TimeText(TimeSpan.FromMinutes(end))} 종료{closing}{due}"; // 현재 시각으로 계산한 행동 예상 안내
        }

        private void RefreshRoomSummary() // 방에 표시하는 생활 시각과 미확인 문서 수 갱신
        {
            var remaining = campaign.MinutesUntilMidnight; // 자정까지 남은 절대 게임 시간
            roomSummary.text = $"남은 시간 {remaining / 60}시간 {remaining % 60:00}분 · 새 우편 {campaign.UnreadMailCount}건"; // 남은 시간과 확인할 문서의 최신 수치
        }
    }
}
