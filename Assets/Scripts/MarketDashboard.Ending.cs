using System; // 결말 자료와 실제 정산 코드 대응
using UnityEngine; // 결말 일러스트와 서사 자료 읽기
using UnityEngine.EventSystems; // 엔딩 화면과 기존 정산 사이의 키보드 선택
using UnityEngine.InputSystem; // 에필로그의 닫기 조작
using UnityEngine.UI; // 엔딩 일러스트와 텍스트 표시

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 최종 정산의 에필로그 조작과 화면
    {
        [Serializable] // Unity에서 읽는 엔딩 원본 레코드
        private sealed class EndingText // 다섯 결과 중 하나의 언어별 텍스트
        {
            public string runtimeReference; // 완료된 캠페인에 해당하는 실제 결과 식별자
            public string titleKo; // 정산 뒤 표시하는 한국어 제목
            public string bodyKo; // 원본 에필로그에 남겨 둔 한국어 변수 문구
            public string titleEn; // 정산 뒤 표시하는 영어 제목
            public string bodyEn; // 같은 결말의 영어 에필로그 원문
        }

        [Serializable] // 배열 형태의 원본을 Unity가 읽는 자료 모음
        private sealed class EndingTexts // 에필로그 모음의 JSON 루트
        {
            public EndingText[] endings; // 모든 결말의 제목과 본문
        }

        private RectTransform endingOverlay; // 최종 결말을 읽는 모달 컨테이너
        private Button endingEntry; // 최종 정산 제목 옆의 에필로그 진입
        private Button endingClose; // 같은 정산을 다시 보는 닫기 버튼
        private RawImage endingArt; // 시나리오 하나마다 다른 실제 일러스트
        private Text endingHeading; // 확정한 결말의 제목
        private Text endingMessage; // 저장된 성과와 일치하는 에필로그
        private EndingTexts endingTexts; // 에필로그를 처음 열 때 불러온 원본

        private void BuildEndingOverlay(RectTransform full) // 위·아래 해상도에 가운데를 유지하는 결말 카드
        {
            endingEntry = OrderButton(settlementPanel, "Open ending epilogue", "에필로그 보기", 505, 26, 194, 47, ActiveRow, OpenEndingEpilogue); // 실제 최종 결산에서만 보이는 진입 조작
            endingEntry.gameObject.SetActive(false); // 일반 거래일에 결말 문서를 미리 표시하지 않음
            var shade = Block(full, "Ending epilogue overlay", 0, 0, 0, 0, new Color32(5, 9, 17, 230)); // 결말을 읽는 동안 정산 화면 입력 차단
            shade.raycastTarget = true; // 뒷면의 주문과 화면 전환 클릭 방지
            endingOverlay = shade.rectTransform; // 장치 종횡비 전체를 가리는 엔딩 컨테이너
            StretchDisplayArea(endingOverlay); // 다른 모달과 동일한 화면 비율 채우기
            var panel = Block(endingOverlay, "Ending epilogue card", 0, 0, 1120, 530, Panel).rectTransform; // 1440×810 기준의 정중앙 카드
            panel.anchorMin = new Vector2(.5f, .5f); // 화면 중심 최소 기준점
            panel.anchorMax = panel.anchorMin; // 고정 폭과 높이의 중심 유지
            panel.pivot = panel.anchorMin; // 가로세로 중앙을 자리 기준으로 사용
            panel.anchoredPosition = Vector2.zero; // 화면 정중앙에 정확히 배치
            endingHeading = Label(panel, "Ending epilogue title", "", 28, 17, 874, 56, 33, Foreground, bold: true); // 해당 결말 콘텐츠의 제목 영역
            endingArt = Place<RawImage>(panel, "Ending illustration", 28, 95, 640, 360); // 16대9 원본의 비례를 유지하는 정지 일러스트
            endingArt.raycastTarget = false; // 일러스트에서 뒤쪽 동작 의도치 않게 차단하지 않도록 제외
            endingMessage = Label(panel, "Ending epilogue body", "", 691, 96, 400, 360, 20, Foreground, TextAnchor.UpperLeft); // 읽는 동안 실제 결과와 연결된 문장
            endingClose = OrderButton(panel, "Close ending epilogue", "정산으로", 930, 469, 161, 43, Row, CloseEndingEpilogue); // 시장 최종 정산으로 돌아가는 유일한 조작
            endingOverlay.gameObject.SetActive(false); // 사용자가 에필로그를 열기 전 기본 장면 유지
        }

        private void OpenEndingEpilogue() // 이미 확정된 실제 결과로 일러스트와 에필로그 선택
        {
            if (!campaign.IsComplete) // 모달이 지는 기존 상태에서 캠페인 종료 확인
            {
                return; // 해당 게임의 결말 미확정 상태
            }
            if (endingTexts == null) // 에필로그를 처음으로 열 때 데이터 파일 읽기
            {
                var asset = Resources.Load<TextAsset>("GammaEnding/epilogues"); // 게임 빌드에 포함한 서사 원본
                endingTexts = asset == null ? new EndingTexts() : JsonUtility.FromJson<EndingTexts>(asset.text); // 장면의 모든 결과에 재사용할 원본 해석
            }
            var result = campaign.Result; // 상환이나 마감에서 고정한 진짜 결말 값
            var reference = result.Outcome.ToString(); // 원본 에필로그 식별자와 일치할 코드
            var document = endingTexts.endings == null ? null : Array.Find(endingTexts.endings, row => row.runtimeReference == reference); // 같은 결말의 서사만 표시
            endingArt.texture = Resources.Load<Texture2D>("GammaEnding/" + EndingArtKey(result.Outcome)); // 정지 화면의 일러스트 선택
            var title = MarketLocale.IsEnglish ? document?.titleEn : document?.titleKo; // 현재 언어의 결말 원본 제목 조회
            var body = MarketLocale.IsEnglish ? document?.bodyEn : document?.bodyKo; // 같은 결말의 선택 언어 에필로그 조회
            endingHeading.text = title ?? CampaignOutcomeTitle(); // 종료 유형과 내용이 일치하는 제목
            endingMessage.text = body == null ? CampaignOutcomeDetail() : FormatEnding(body, result); // 실제 반영된 숫자와 현재 언어로 에필로그 표시
            endingOverlay.gameObject.SetActive(true); // 최종 거래 기록 위에 선택한 에필로그 표시
            endingOverlay.SetAsLastSibling(); // 마감 화면 뒤에 가려지지 않고 가장 앞에 표시
            EventSystem.current?.SetSelectedGameObject(endingClose.gameObject); // 방향이나 확인 키로 이전 화면 접근
        }

        private static string FormatEnding(string source, CampaignResult result) // 문서에 지정된 변수를 고정한 결산으로 치환
        {
            var player = MarketLocale.IsEnglish ? "Lee Jae-woo" : "이재우"; // 서사 원본에 지정한 주인공 이름 표기
            return source.Replace("{playerName}", player).Replace("{endingDay}", result.Day.ToString()).Replace("{remainingDebt}", Won(result.DebtBalance)).Replace("{netAssets}", SignedWon(result.NetAssets)); // 플레이어 이름·기한·채무·순자산 값 사용
        }

        private static string EndingArtKey(CampaignOutcome result) => result switch // 엔딩 코드와 일러스트 파일의 대응
        {
            CampaignOutcome.Repaid => "repaid", // 정상 청산 삽화
            CampaignOutcome.RepaidEarly => "repaid_early", // 조기 청산 삽화
            CampaignOutcome.TopInvestor => "top_investor", // 최고의 투자자 삽화
            CampaignOutcome.Bankruptcy => "bankruptcy", // 파산 삽화
            _ => "maturity" // 상환 기한 종료 삽화
        };

        private void CloseEndingEpilogue() // 기록을 변경하지 않고 같은 최종 결산 화면으로 돌아가기
        {
            endingOverlay.gameObject.SetActive(false); // 읽기 모달만 닫기
            EventSystem.current?.SetSelectedGameObject(endingEntry.gameObject); // 엔딩을 열었던 최종 정산 조작 복원
        }

        private bool HandleEndingInput() // 엔딩과 뒤쪽 시장에 같은 키가 전달되지 않도록 처리
        {
            if (endingOverlay == null || !endingOverlay.gameObject.activeSelf) // 현재 에필로그가 열려 있는지 확인
            {
                return false; // 기본 게임 조작 유지
            }
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) // 닫기 단축 입력을 한 번 확인
            {
                CloseEndingEpilogue(); // 같은 엔딩의 최종 결산으로 복원
            }
            return true; // 모달이 열린 프레임은 뒤쪽 투자·방 조작을 소비
        }
    }
}
