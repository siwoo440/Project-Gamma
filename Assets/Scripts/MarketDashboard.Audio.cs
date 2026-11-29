using System; // 소리 알림의 시장 변화 판단
using System.Collections.Generic; // 불러온 효과음 파일 공유
using UnityEngine; // 게임 장면 효과음과 환경 설정
using UnityEngine.UI; // 효과음 선택 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 시장과 생활 화면의 효과음
    {
        private const string SoundLevelKey = "ProjectGamma.Audio.Effects"; // 앱을 다시 실행해도 유지하는 효과음 크기
        private const string SoundAlertsKey = "ProjectGamma.Audio.Alerts"; // 일반 뉴스와 경고의 알림음 설정
        private readonly Dictionary<string, AudioClip> soundClips = new Dictionary<string, AudioClip>(); // 재사용하는 효과음 파일 모음
        private AudioSource soundPlayer; // 같은 UI에서 재생하는 효과음 출력기
        private TradingCampaign soundCampaign; // 저장 로드에서 이전 거래음이 재생되지 않도록 하는 캠페인
        private int soundTradeCount; // 재생한 실제 체결 원장 길이
        private int soundNewsCount; // 현재까지 확인한 공개 기사 수
        private int soundMailCount; // 마지막 알림 이후 우편함의 문서 수
        private int soundEquipmentCount; // 마지막 알림 이후 도착한 장비 수
        private int soundTradingDay; // 마지막 소리 갱신의 거래일
        private int soundSettlementDay; // 정산 효과음을 재생한 거래일
        private long soundInterest; // 이전 갱신의 누적 이자 납부액
        private MarketNews? soundEarlyArticle; // 이미 울린 다음 한 틱 뉴스
        private StockUnlockRank soundRank; // 이전 갱신의 계좌 등급
        private bool soundInRoom; // 이전 표시 화면의 방 여부
        private bool soundAway; // 직전 갱신의 외출 여부
        private bool soundWarned; // 이전 갱신의 파산 경고 상태
        private int soundPriceTick; // 가격 알림을 판단한 마지막 시장 틱
        private int soundLevel; // 네 단계의 효과음 위치
        private bool soundAlerts; // 선택한 뉴스·가격·위험 알림음 여부
        private Button[] soundLevelButtons; // 선택된 효과음 크기 표시
        private Button[] soundAlertButtons; // 알림음 켜기·끄기 선택 표시
        private static readonly float[] SoundLevels = { 0f, .35f, .70f, 1f }; // 끔, 낮음, 기본, 최대의 출력 배율

        private void PrepareAudio() // 화면 소유 객체에 효과음 출력기와 저장 설정 연결
        {
            soundLevel = Mathf.Clamp(PlayerPrefs.GetInt(SoundLevelKey, 2), 0, SoundLevels.Length - 1); // 저장한 음량 또는 기본 70% 선택
            soundAlerts = PlayerPrefs.GetInt(SoundAlertsKey, 1) == 1; // 설치 직후 알림음 켜짐 상태
            soundPlayer = CreateAudioSource("Game effects"); // 대시보드와 함께 삭제되는 효과음 자식 생성
        }

        private AudioSource CreateAudioSource(string name) // 배경음과 효과음이 공유하는 장면 내 평면 출력기
        {
            var output = new GameObject(name, typeof(AudioSource)); // Unity 음원 재생용 하위 객체
            output.transform.SetParent(canvas.transform, false); // 현재 캔버스의 수명과 재생 여부에 연결
            var source = output.GetComponent<AudioSource>(); // 출력기의 공통 설정 조회
            source.playOnAwake = false; // 아직 정하지 않은 음원의 자동 재생 차단
            source.spatialBlend = 0f; // 방과 주식 화면 모두 거리에 무관한 평면 재생
            return source; // 같은 화면에서 쓸 음원 출력기 전달
        }

        private void PlayEffect(string id, bool alert = false) // 플레이어가 설정한 음량과 알림 조건에서만 효과음 시작
        {
            if (soundPlayer == null || soundLevel == 0 || alert && !soundAlerts) // 소리를 낼 수 있는 현재 설정 확인
            {
                return; // 음소거 또는 알림 미사용 상태
            }
            if (!soundClips.TryGetValue(id, out var clip)) // 처음 요청한 효과음 확인
            {
                clip = Resources.Load<AudioClip>("GammaAudio/Sfx/" + id); // Unity에서 임포트한 WAV 효과음 불러오기
                soundClips.Add(id, clip); // 같은 클릭과 체결에서 반복 파일 읽기 방지
            }
            if (clip != null) // 임포트한 음원이 있는 경우 확인
            {
                soundPlayer.PlayOneShot(clip, SoundLevels[soundLevel]); // 다른 효과음을 끊지 않고 한 번 재생
            }
        }

        private void RefreshEffectAudio() // 해당 프레임에 실제 기록된 신규 거래와 화면 전환의 소리 갱신
        {
            if (soundPlayer == null) // 화면이 아직 완성되지 않은 상태 확인
            {
                return; // 카탈로그와 출력 초기화가 끝난 프레임까지 대기
            }

            var early = campaign.GetEarlyNewsAlert(); // A등급에 표시 가능한 다음 뉴스만 사용
            var warned = campaign.ConsecutiveOverdue >= 2 || campaign.LivingCostMissedStreak >= 2; // 실제 미납을 기반으로 하는 파산 위험
            var equipmentCount = CountInstalledAudioEquipment(); // 실제로 도착하여 설치한 장비 수
            if (soundCampaign == campaign) // 같은 캠페인에서 일어난 변경만 알림
            {
                PlayTradeEffects(); // 새로 완료된 시장가·지정가·예약·강제 거래 알림
                PlayNewsEffects(early); // 공개 기사와 해금된 선행 기사만 알림
                PlayEffectIf(soundInRoom != showingRoom, showingRoom ? "monitor_off" : "monitor_on"); // 방과 투자 창의 모니터 전환
                PlayEffectIf(soundAway != campaign.IsAwayFromRoom, campaign.IsAwayFromRoom ? "door_open" : "door_close"); // 출발과 귀가의 문 전환
                PlayEffectIf(soundTradingDay != campaign.TradingDay, "wake_up"); // 실제 다음 날 기상
                PlayEffectIf(soundSettlementDay != campaign.LastSettlement.Day, "settlement_paper"); // 현재 거래일의 첫 정산 알림
                PlayEffectIf(soundRank < account.Rank, "rank_up"); // 실제 거래 후 등급 상승 알림
                PlayEffectIf(soundInterest < campaign.TotalInterestPaid, "interest_paid"); // 입금된 이자만 확인 알림
                PlayEffectIf(!soundWarned && warned, "bankruptcy_warning", alert: true); // 연속 미납 최초 위험 알림
                PlayEffectIf(soundMailCount < campaign.RoomMail.Count, "mail_arrival", alert: true); // 실제 우편의 수신 알림
                PlayEffectIf(soundEquipmentCount < equipmentCount, "parcel_arrival", alert: true); // 실제로 도착한 장비 알림
                PlayPriceEffect(); // 플레이 화면에 이미 표시한 급등·급락 알림
            }

            soundCampaign = campaign; // 다른 저장에서 넘어온 첫 화면의 기준 갱신
            soundTradeCount = account.TradeHistory.Count; // 현재 실제 체결 원장 위치
            soundNewsCount = engine.NewsHistory.Count; // 공개 기사 길이를 다음 읽기 시작점으로 사용
            soundMailCount = campaign.RoomMail.Count; // 이전 우편 재생을 막는 읽기 위치
            soundEquipmentCount = equipmentCount; // 이전에 설치한 장비의 중복 재생 방지
            soundTradingDay = campaign.TradingDay; // 외출과 강제 취침을 포함한 현재 날짜
            soundSettlementDay = campaign.LastSettlement.Day; // 가장 최근에 발생한 정산 날짜
            soundInterest = campaign.TotalInterestPaid; // 실제 계좌에서 누적 납부한 금액
            soundEarlyArticle = early; // 다음 한 틱 기사 중복 알림 차단
            soundRank = account.Rank; // 수수료와 종목 해금에 적용한 현재 등급
            soundInRoom = showingRoom; // 현재 투자를 표시하는 모니터 상태
            soundAway = campaign.IsAwayFromRoom; // 시장이 진행되는 외출 상태 보존
            soundWarned = warned; // 경고가 해제된 뒤 새 위험이 생겼는지 비교할 상태
            soundPriceTick = engine.TickCount; // 같은 캔들 반복 프레임의 가격 알림 방지
        }

        private void PlayTradeEffects() // 체결 출처, 주문 방향, 실현 손익으로 효과음 선택
        {
            for (var index = soundTradeCount; index < account.TradeHistory.Count; index++) // 직전 갱신 뒤 원장에 추가된 거래 확인
            {
                var trade = account.TradeHistory[index]; // 실제 자산이 움직인 새 체결 한 건
                var id = trade.Kind == MarketTradeKind.ForcedSale ? "forced_sale" : trade.Side == OrderSide.Buy ? "buy_fill" : trade.RealizedProfit > 0L ? "sell_profit" : trade.RealizedProfit < 0L ? "sell_loss" : "sell_flat"; // 강제 체결과 일반 매도 손익의 효과음
                PlayEffect(id); // 체결 원장과 같은 결과 재생
            }
        }

        private void PlayNewsEffects(MarketNews? early) // 사용자에게 공개된 기사에서 효과음 중요도 선택
        {
            for (var index = soundNewsCount; index < engine.NewsHistory.Count; index++) // 실제 발행 시각이 지난 기사 순회
            {
                var article = engine.NewsHistory[index]; // 화면에서 이미 열람할 수 있는 기사
                var id = article.IsCorrection ? "news_correction" : article.IsMarketWide && article.ReportedDirection < 0 ? "news_crisis" : article.Source == MarketNewsSource.Disclosure ? "news_important" : "news_normal"; // 기사 종류에 따른 소리
                PlayEffect(id, alert: true); // 알림음 설정에 따른 공개 기사 알림
            }
            if (early.HasValue && !Nullable.Equals(early, soundEarlyArticle)) // 현재 등급에서 이전과 다른 선행 기사 확인
            {
                PlayEffect("news_early", alert: true); // 공개 뉴스와 별도로 선행 정보 알림
            }
        }

        private int CountInstalledAudioEquipment() // 매매 정보와 관계없이 실제 방에 설치한 장비 수 계산
        {
            var count = 0; // 현재 캠페인의 장비 배송 완료 수
            foreach (var item in ItemCatalog.Items) // 게임이 관리하는 모든 아이템 확인
            {
                if (item.IsEquipment && campaign.HasEquipment(item.Id)) // 실제 배송을 마친 장비인지 확인
                {
                    count++; // 이미 배송된 장비 수 증가
                }
            }
            return count; // 이전 프레임의 배송 완료 수와 비교할 결과
        }

        private void PlayEffectIf(bool condition, string id, bool alert = false) // 조건 변화가 있었을 때에만 소리 요청
        {
            if (condition) // 이전 표시 상태와 다른 게임 결과 확인
            {
                PlayEffect(id, alert); // 실제 증가 또는 전환의 효과음 재생
            }
        }

        private void PlayPriceEffect() // 선택한 종목에서 이미 반영된 급등과 급락만 알림
        {
            if (showingRoom || engine.TickCount <= soundPriceTick) // 차트의 신규 틱이 표시된 경우 확인
            {
                return; // 같은 봉의 반복 표시나 방에 있는 동안 알림 제외
            }
            var candles = engine.GetCandles(selectedIndex); // 현재 선택 종목의 실제 가격 이력
            if (candles.Count == 0) // 개장 직후 아직 시작 가격만 있는 상태 확인
            {
                return; // 계산할 완성 봉 없음
            }
            var latest = candles[candles.Count - 1]; // 현재 화면의 가장 최근 봉
            var move = (latest.Close - latest.Open) / (double)latest.Open; // 이미 시장에 반영된 구간 수익률
            if (Math.Abs(move) >= .05d) // 한 봉에서 5% 이상 움직인 경우 확인
            {
                PlayEffect(move > 0d ? "price_surge" : "price_drop", alert: true); // 확정 상승과 하락에 맞는 별도 알림
            }
        }

        private void BuildAudioChoices(RectTransform panel) // 표시 설정 안의 음량과 알림음 선택 구성
        {
            soundLevelButtons = BuildDisplayChoices(panel, "효과음", new[] { "끔", "35%", "70%", "100%" }, 340, SelectSoundLevel); // 네 효과음 배율 선택
            soundAlertButtons = BuildDisplayChoices(panel, "알림음", new[] { "끔", "켬" }, 414, SelectSoundAlert); // 뉴스와 가격 경고의 별도 선택
            RefreshSoundChoices(); // 불러온 옵션의 선택 표시
        }

        private void SelectSoundLevel(int index) // 새 효과음 크기를 즉시 반영하고 저장
        {
            var wasMuted = soundLevel == 0; // 이전 크기로 클릭 소리가 나지 않은 음소거 상태
            soundLevel = Mathf.Clamp(index, 0, SoundLevels.Length - 1); // 안전한 범위의 옵션 선택
            PlayerPrefs.SetInt(SoundLevelKey, soundLevel); // 다음 앱 실행으로 이어지는 효과음 선택 저장
            PlayerPrefs.Save(); // 변경한 설정을 별도 게임 저장 없이 기록
            PlayEffectIf(wasMuted, "ui_click"); // 소리를 처음 켠 선택만 즉시 미리 듣기
            RefreshSoundChoices(); // 현재 음량 버튼 강조
        }

        private void SelectSoundAlert(int index) // 뉴스와 위험 경고 소리를 켜거나 끄는 설정
        {
            soundAlerts = index == 1; // 선택한 두 상태 중 켜짐 판단
            PlayerPrefs.SetInt(SoundAlertsKey, index); // 다음 앱 실행으로 이어지는 알림음 설정 저장
            PlayerPrefs.Save(); // 변경한 설정을 디스크에 즉시 반영
            RefreshSoundChoices(); // 현재 알림음 버튼 강조
        }

        private void RefreshSoundChoices() // 저장 설정과 선택 버튼의 표시 상태 동기화
        {
            HighlightDisplayChoice(soundLevelButtons, soundLevel); // 실제 출력 음량을 표시
            HighlightDisplayChoice(soundAlertButtons, soundAlerts ? 1 : 0); // 실제 알림 설정을 표시
        }
    }
}
