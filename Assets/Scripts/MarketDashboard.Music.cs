using UnityEngine; // 장면 배경음과 무배속 전환 재생기
using UnityEngine.UI; // 배경음 크기 선택 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 실제 화면과 시장 상태에 따른 배경음
    {
        private const string MusicVolumeKey = "ProjectGamma.Audio.Music"; // 게임을 다시 실행해도 적용되는 배경음 크기
        private const float MusicFadeSeconds = .55f; // 두 배경음 사이를 전환하는 시간
        private AudioSource musicCurrent; // 새로 선택한 활성 트랙의 재생기
        private AudioSource musicPrevious; // 전환 중 볼륨이 줄어드는 이전 트랙
        private AudioSource musicCuePlayer; // 결산 확정만 알리는 엔딩 시작음
        private string musicTrack; // 화면을 다시 그릴 때 재시작하지 않는 트랙 식별자
        private float musicFade; // 이전 트랙에서 현재 트랙으로 전환한 비율
        private float musicPauseUntil; // 엔딩 시작음이 끝난 후 배경음 시작 시점
        private TradingCampaign musicCampaign; // 이어하기에서 엔딩 큐의 중복 판단을 분리할 캠페인
        private CampaignOutcome musicOutcome; // 이미 시작음을 재생한 최종 결산 번호
        private int musicLevel; // 배경음과 엔딩 시작음의 현재 음량 옵션
        private Button[] musicLevelButtons; // 음량 설정 선택을 강조하는 버튼 모음

        private void PrepareMusic() // 설정과 배경음 재생기 세 개를 현재 화면에 준비
        {
            musicLevel = Mathf.Clamp(PlayerPrefs.GetInt(MusicVolumeKey, 2), 0, SoundLevels.Length - 1); // 저장한 음량이나 기본 70% 읽기
            musicCurrent = CreateAudioSource("Background music A"); // 현재 장면의 배경음 출력기
            musicPrevious = CreateAudioSource("Background music B"); // 두 장면 사이의 겹치는 배경음 출력기
            musicCuePlayer = CreateAudioSource("Ending music cue"); // 결말 결과의 한 번 재생 출력기
        }

        private void BuildMusicChoices(RectTransform panel) // 효과음과 독립된 배경음 설정 배치
        {
            musicLevelButtons = BuildDisplayChoices(panel, "배경음", new[] { "끔", "35%", "70%", "100%" }, 488, SelectMusicLevel); // 효과음 아래 배경음의 네 단계 선택
            HighlightDisplayChoice(musicLevelButtons, musicLevel); // 처음 화면에 저장된 선택을 강조
        }

        private void SelectMusicLevel(int index) // 배경음 크기를 선택하고 설정 파일에 저장
        {
            musicLevel = Mathf.Clamp(index, 0, SoundLevels.Length - 1); // 허용된 재생 배율만 사용
            PlayerPrefs.SetInt(MusicVolumeKey, musicLevel); // 앱 전역의 배경음 옵션 기록
            PlayerPrefs.Save(); // 다음 실행에도 바뀐 값을 적용
            HighlightDisplayChoice(musicLevelButtons, musicLevel); // 실제 음량 단계에 맞는 선택 표시
        }

        private void RefreshMusicAudio() // 플레이어가 보고 있는 장면과 공개 시장의 배경음 유지
        {
            if (musicCurrent == null) // 씬을 조립할 때 첫 프레임이 준비됐는지 확인
            {
                return; // 오디오 출력기가 없는 경우 장면 갱신 생략
            }
            if (musicCampaign != campaign) // 처음 실행하거나 저장한 캠페인이 바뀐 경우 확인
            {
                musicCampaign = campaign; // 현재 캠페인의 결과 알림에 연결
                musicOutcome = CampaignOutcome.InProgress; // 각 게임의 엔딩 시작음을 독립 처리
                musicPauseUntil = 0f; // 다른 게임의 음악 대기 상태 초기화
            }

            var outcome = campaign.Result.Outcome; // 시장 장면에 이미 공개한 최종 결산 결과
            if (outcome != CampaignOutcome.InProgress && musicOutcome != outcome) // 유지되는 화면을 다시 그릴 때 엔딩 큐 중복 방지
            {
                musicOutcome = outcome; // 이번 캠페인의 최종 큐 이미 선택 상태
                StartEndingCue(outcome); // 정상 청산, 조기 청산, 최고 투자자, 파산, 만기 중 실제 결말 재생
            }

            if (Time.unscaledTime >= musicPauseUntil) // 엔딩 시작음이 끝나면 결말의 반복 배경음 시작
            {
                var track = SelectBackgroundTrack(outcome); // 화면과 실제 공개 시장에 해당하는 재생 경로
                if (musicTrack != track) // 현재 트랙의 긴 반복 구간을 중간에 다시 시작하지 않음
                {
                    CrossfadeMusic(track); // 원하는 장면의 곡으로 점차 전환
                }
            }

            var level = SoundLevels[musicLevel] * .76f; // 효과음과 함께 들을 때 배경음의 기본 상대 크기
            musicFade = Mathf.MoveTowards(musicFade, 1f, Time.unscaledDeltaTime / MusicFadeSeconds); // 시간 배속과 독립된 전환 진행값
            musicCurrent.volume = level * musicFade; // 새 곡 음량 점차 증가
            musicPrevious.volume = level * (1f - musicFade); // 앞 장면의 곡 음량 점차 감소
            musicCuePlayer.volume = level; // 배경음과 함께 사용하는 엔딩 시작음 설정
            if (musicFade >= 1f && musicPrevious.isPlaying) // 이전 트랙 없이 새 장면을 충분히 들을 수 있는 시점
            {
                musicPrevious.Stop(); // 조용해진 이전 파일의 스트리밍 중단
            }
        }

        private string SelectBackgroundTrack(CampaignOutcome outcome) // 장면 전환과 공개 이후의 시장 분위기에 따른 곡 선택
        {
            if (outcome != CampaignOutcome.InProgress) // 금액과 날짜의 최종 결과가 확정된 장면 확인
            {
                return outcome == CampaignOutcome.Bankruptcy || outcome == CampaignOutcome.Maturity ? "bgm_ending_reflective" : "bgm_ending_success"; // 성공과 실패 각각의 엔딩 반복 곡
            }
            if (saveOverlay != null && saveOverlay.gameObject.activeSelf) // 진행 이어하기와 저장을 고르는 공통 게임 메뉴
            {
                return "bgm_title"; // 메뉴의 공통 테마곡
            }
            if (showingRoom) // 실제 플레이어 방 또는 외출 정보창 확인
            {
                return campaign.TimeOfDay.TotalHours >= 18d ? "bgm_room_night" : "bgm_room_day"; // 방에 표시되는 시간대별 변주
            }
            if (!engine.IsOpen) // 장 마감 이후 투자 화면에 표시되는 당일 정산
            {
                return "bgm_settlement"; // 마감 화면의 짧은 브릿지
            }

            for (var index = engine.PublishedNews.Count - 1; index >= 0; index--) // 최신 공개 시장 전체 소식 조사
            {
                var article = engine.PublishedNews[index]; // 플레이어와 같은 공개 범위의 기사
                if (!article.IsMarketWide || article.ReportedDirection == 0 || engine.TickCount <= article.PublishedTick) // 미공개 정보와 공개 바로 그 틱을 제외
                {
                    continue; // 이전에 알려진 시장 사건 확인
                }
                return article.ReportedDirection > 0 ? "bgm_market_bull" : campaign.TradingDay % 2 == 0 ? "bgm_market_crisis_low" : "bgm_market_crisis_pulse"; // 공개 뒤 한 틱을 기다린 시장 국면 전환
            }
            return campaign.TradingDay % 3 == 0 ? "bgm_market_patience" : campaign.TradingDay % 3 == 1 ? "bgm_market_focus" : "bgm_market_balance"; // 장중 반복 피로를 줄인 거래일별 평시 변주
        }

        private void CrossfadeMusic(string track) // 현재 음악을 이전으로 옮기고 새 장면 음원 재생
        {
            var next = musicPrevious; // 겹쳐 재생할 반대쪽 출력기
            next.Stop(); // 같은 출력기를 쓰던 이전 파일 중단
            next.clip = Resources.Load<AudioClip>("GammaAudio/Music/" + track); // Unity가 스트리밍으로 가져올 트랙
            next.volume = 0f; // 새 트랙이 서서히 들리도록 시작 음량 지정
            next.loop = track != "bgm_settlement"; // 짧은 정산곡은 한 번만 재생
            if (next.clip != null) // 빌드에 실제 파일이 들어 있는지 확인
            {
                next.Play(); // 새 장면의 재생 시작
            }
            musicPrevious = musicCurrent; // 앞선 장면의 곡을 자연스럽게 끝낼 출력기
            musicCurrent = next; // 선택한 새 곡의 출력기를 활성 위치로 이동
            musicTrack = track; // 같은 장면의 다음 프레임에서 재시작 방지
            musicFade = 0f; // 두 음원의 크기를 섞기 시작하는 지점
        }

        private void StartEndingCue(CampaignOutcome outcome) // 게임의 다섯 결산 결과에 맞는 엔딩 시작음을 한 번 재생
        {
            var id = outcome switch // 캠페인 결말별로 분리한 시작 음원
            {
                CampaignOutcome.Repaid => "cue_repaid", // 일반 청산
                CampaignOutcome.RepaidEarly => "cue_repaid_early", // 조기 청산
                CampaignOutcome.TopInvestor => "cue_top_investor", // 최고의 투자자
                CampaignOutcome.Bankruptcy => "cue_bankruptcy", // 파산
                _ => "cue_maturity" // 상환 기한 만기
            };
            var cue = Resources.Load<AudioClip>("GammaAudio/Music/" + id); // 선택한 결말의 Unity 음원 로드
            if (cue == null) // 배경음까지 지연할 실제로 재생할 시작음이 있는지 확인
            {
                return; // 직접 결말 배경음으로 진행
            }
            musicCurrent.Stop(); // 엔딩 순간에는 시장과 생활 음악 종료
            musicPrevious.Stop(); // 전환 중이던 이전 장면 소리도 정지
            musicTrack = null; // 시작음 이후 결말 배경음 새로 선택
            musicCuePlayer.clip = cue; // 이번 결말을 대표하는 시작음 지정
            musicCuePlayer.Play(); // 엔딩에 처음 도달한 시점의 짧은 소리 재생
            musicPauseUntil = Time.unscaledTime + cue.length; // 시작음이 끝난 이후 고른 배경음 진행
        }
    }
}
