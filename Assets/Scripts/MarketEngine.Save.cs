using System; // 시장 상태의 날짜와 시드 검증
using System.IO; // 시장 재현 입력의 저장 파일 읽기

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal readonly struct MarketReplayData // 진행 중인 캠페인에 고정된 시장 원본
    {
        internal string News { get; } // 캠페인을 시작할 때 읽은 뉴스 데이터
        internal string Events { get; } // 해당 캠페인의 일반 이벤트 데이터
        internal string Chains { get; } // 해당 캠페인의 연속 이벤트 데이터

        internal MarketReplayData(string news, string events, string chains) // 일정 생성에 사용할 세 데이터의 원본 보관
        {
            News = news; // 뉴스 상세와 신뢰도 원본 기록
            Events = events; // 이벤트 대상과 시각 원본 기록
            Chains = chains; // 후속 발표 일정을 만든 원본 기록
        }

        internal MarketNewsTimeline CreateTimeline(int seed, Action<string> warn = null) // 새 게임과 저장 파일에 같은 일정 생성 방식 사용
        {
            var definitions = MarketNewsData.Parse(News, Events, warn); // 최초 캠페인 시점의 실제 뉴스와 이벤트 읽기
            return new MarketNewsTimeline(seed, definitions, MarketNewsData.ParseChains(Chains, definitions, warn)); // 같은 시드와 기사 발생 규칙 적용
        }

        internal void Write(BinaryWriter writer) // 최신 패치와 별개로 시작 당시 규칙 저장
        {
            WriteOptional(writer, News); // 원본 뉴스 또는 없던 데이터 표시
            WriteOptional(writer, Events); // 당시 이벤트 원본 데이터 기록
            WriteOptional(writer, Chains); // 후속 발표에 사용할 연속 이벤트 원본
        }

        internal static MarketReplayData Read(BinaryReader reader) => new MarketReplayData(ReadOptional(reader), ReadOptional(reader), ReadOptional(reader)); // 저장에 포함된 캠페인의 작성 데이터 복구

        private static void WriteOptional(BinaryWriter writer, string value) // 제작 데이터의 파일 존재 상태를 함께 기록
        {
            writer.Write(value != null); // 실제 원본이 포함되었는지 기록
            if (value != null) // 파일 본문이 있는 경우 확인
            {
                writer.Write(value); // 당시 배포된 데이터 본문 저장
            }
        }

        private static string ReadOptional(BinaryReader reader) => reader.ReadBoolean() ? reader.ReadString() : null; // 최초 게임의 데이터 존재 여부와 원본 복구
    }

    public sealed partial class MarketEngine // 진행 중 시장의 난수와 가격을 처음 시드로 재현
    {
        private readonly int? replaySeed; // 데이터가 고정된 실제 캠페인의 마스터 시드
        private readonly MarketReplayData replayData; // 시장을 재현할 게임 시작 당시 데이터

        private MarketEngine(int seed, (MarketReplayData Source, Action<string> Warn) bundle, CampaignDifficulty difficulty) : this(seed, bundle.Source, difficulty, bundle.Warn) // 처음 열 때 실제 파일과 데이터 진단을 함께 연결
        {
        }

        private MarketEngine(int seed, MarketReplayData source, CampaignDifficulty difficulty, Action<string> warn = null) : this(new Random(seed), newsTimeline: source.CreateTimeline(seed, warn), difficulty: difficulty) // 저장 시드와 변경 전 시장으로 초기화
        {
            replaySeed = seed; // 신규 캠페인에 배정한 원래 시장 시드
            replayData = source; // 모든 미래 거래일에 사용할 경제 기사 원본
        }

        internal void WriteMarketSave(BinaryWriter writer) // 진행 시각과 게임 시작 시드 및 원본 저장
        {
            writer.Write(replaySeed ?? throw new InvalidOperationException("실제 게임 시드로 시작한 캠페인만 저장할 수 있습니다.")); // 도메인 테스트의 사용자 정의 난수 제외
            replayData.Write(writer); // 같은 시드에서 뉴스 일정과 시세를 보존할 고정 데이터
            writer.Write(TradingDay); // 당시 거래일
            writer.Write(TickCount); // 당일 시세에 실제 반영된 틱 수
            writer.Write(remainingSeconds); // 다음 틱에 걸린 중간 프레임 경과량
        }

        internal static MarketEngine ReadMarketSave(BinaryReader reader, CampaignDifficulty difficulty = CampaignDifficulty.Normal) // 저장 시드에서 현재 거래일과 틱까지 재현
        {
            var seed = reader.ReadInt32(); // 최초로 사용한 캠페인 난수 시드 복구
            var source = MarketReplayData.Read(reader); // 시작 시점의 동일한 시장 데이터 복구
            var day = reader.ReadInt32(); // 복구할 시장 날짜의 범위 검사
            var ticks = reader.ReadInt32(); // 복구할 당일 시세 단계
            var remainder = reader.ReadDouble(); // 마지막 틱 이후 경과한 프레임 시간
            if (day < 1 || day > TradingCampaign.TradingDayLimit || ticks < 0 || ticks > TicksPerSession || !(remainder >= 0d && remainder < SecondsPerTick)) // 유효한 날짜·시세·프레임 시간 검사
            {
                throw new InvalidDataException("저장한 거래일이나 시장 시각을 읽을 수 없습니다."); // 잘못된 입력이 현재 시장을 변경하지 않도록 보호
            }
            var engine = new MarketEngine(seed, source, difficulty); // 최초 가격과 같은 뉴스 일정의 시장 새로 구성
            while (engine.TradingDay < day) // 아직 저장된 날짜까지 도달하지 않은 경우
            {
                engine.AdvanceGameMinutes(ClosingMinute - OpeningMinute); // 실제 가격·캔들·발행 기사를 동일한 시장으로 계산
                engine.TryOpenNextTradingDay(); // 기존 종가로 다음 시장의 시가와 일정 준비
            }
            engine.AdvanceGameMinutes(ticks * MinutesPerTick); // 당일의 같은 시세와 아카이브 틱까지 복원
            engine.remainingSeconds = remainder; // 다음 프레임에 재개할 틱 사이의 게임 시각 복구
            return engine; // 모든 이전 시세와 앞으로의 난수가 복구된 시장 반환
        }

        internal MarketNews? FindSavedPreview(int day, string id, int tick) // 현재 또는 예정 날짜의 신문 기사 미리보기 복구
        {
            if (day < TradingDay || day > TradingCampaign.TradingDayLimit) // 아직 함께 복구할 수 있는 뉴스 날짜 확인
            {
                return null; // 저장된 캠페인의 재현 범위를 벗어나는 기사 제외
            }
            var entries = PeekNewsSchedule(day); // 저장할 때 조회한 예정 기사도 같은 시드로 복구
            foreach (var item in entries) // 그날 발생한 미공개와 공개 기사 모두 확인
            {
                if (item.Id == id && item.PublishedTick == tick) // 저장 시점에 읽은 같은 기사를 확인
                {
                    return item; // 복구 후에도 당시 읽었던 제목과 본문 사용
                }
            }
            return null; // 저장에 연결된 원본이 없을 때 빈 미리보기
        }
    }
}
