using System; // 출처 검증과 뉴스 발생 시각
using System.Collections.Generic; // 읽기 전용 뉴스 일정
using System.Linq; // 뉴스 대상의 내용 비교

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum MarketNewsSource // 시장 뉴스의 출처 종류
    {
        Disclosure, // 기업 공식 공시
        EconomyArticle, // 경제지 일반 기사
        BreakingReport, // 속보 또는 단독 보도
        Community, // 커뮤니티 루머
        Unknown // 확인되지 않은 출처
    }

    public enum MarketNewsImpactPhase // 공개한 뉴스의 시세 반영 단계
    {
        Waiting, // 발행 틱에서 가격 반영 대기
        Applying, // 여러 구간에 걸친 가격 반영 중
        Finished // 마지막 가격 충격까지 반영 완료
    }

    internal readonly struct MarketNewsReference // 같은 ID를 가진 기사 중 한 건의 공개 시점
    {
        internal string Id { get; } // 작성 데이터의 기사 ID
        internal int Day { get; } // 실제 공개 거래일
        internal int Tick { get; } // 날짜 안의 공개 틱

        internal MarketNewsReference(string id, int day, int tick) // 선행 기사의 시간과 식별자 연결
        {
            Id = id; // 관련 기사 ID 저장
            Day = day; // 공개 날짜 저장
            Tick = tick; // 공개 틱 저장
        }

        internal bool Matches(MarketNews item) => Id == item.Id && Day == item.TradingDay && Tick == item.PublishedTick; // 실제로 공개된 원본 대조
    }

    public readonly struct MarketNews : IEquatable<MarketNews> // 종목 뉴스와 분할 반영 설정
    {
        public string Id { get; } // 원본 뉴스·이벤트의 식별자
        public string Ticker { get; } // 화면에서 선택할 단일 종목 코드
        public string TargetLabel { get; } // 종목 또는 산업군·시장 이름
        public IReadOnlyList<string> TargetTickers { get; } // 실제 영향을 받는 모든 종목 코드
        public string Headline { get; } // 장중 뉴스 제목
        public string Body { get; } // 뉴스의 상세 내용
        public int TradingDay { get; } // 기사와 일정의 실제 공개일
        public int FollowUpDay { get; } // 예정된 결과 발표의 거래일 또는 없음
        public string FollowUpTitle { get; } // 결과를 가린 발표 예정 일정 제목
        internal MarketNewsReference Predecessor { get; } // 이미 공개된 선행 기사의 식별 정보
        public string CorrectionOfId { get; } // 사실무근으로 판명된 원본 기사의 식별자
        public int CorrectionOfTick { get; } // 같은 날 반복 기사와 구분하는 원본의 공개 시각
        public bool IsCorrection => CorrectionOfId != null; // 시장 참여자가 볼 수 있는 확인 뉴스 구분
        public MarketNewsSource Source { get; } // 뉴스의 출처 종류
        internal MarketNewsSource ImpactSource { get; } // 원본 충격과 같은 종목별 민감도를 적용할 출처
        internal bool IsTrue { get; } // 확인 뉴스가 나오기 전에는 공개하지 않는 진위
        public string SourceName { get; } // 화면에 표시할 출처 이름
        public int ReliabilityPercent { get; } // 출처 정책의 신뢰도 수치
        public int PublishedTick { get; } // 뉴스 공개 틱 번호
        public int FirstImpactTick => PublishedTick + 1; // 헤드라인 발행 뒤 가격이 처음 바뀌는 틱
        public int LastImpactTick => PublishedTick + ImpactTicks; // 분할한 충격이 모두 반영되는 마지막 틱
        public TimeSpan PublishedTime => SessionTime(PublishedTick); // 장중 뉴스 공개 시각
        public TimeSpan FirstImpactTime => SessionTime(FirstImpactTick); // 최초 반영 틱의 장중 시각
        public TimeSpan LastImpactTime => SessionTime(LastImpactTick); // 마지막 반영 틱의 장중 시각
        internal int ReportedDirection => Math.Sign(shock); // 뉴스가 공개한 가격 충격의 방향
        internal int ImpactTicks { get; } // 다음 틱부터 분할 반영하는 기간
        internal bool IsMarketWide { get; } // 개별 종목의 발생 상한에서 제외할 시장 이벤트
        private readonly double shock; // 모든 반영 틱의 수익률 충격 합계
        private readonly string confirmationHeadline; // 아직 공개하지 않은 확인 공시 제목
        private readonly string confirmationBody; // 아직 공개하지 않은 확인 공시 내용

        internal MarketNews(string ticker, string headline, MarketNewsSource source, int publishedTick, double shock) // 단일 종목 뉴스 생성
            : this(null, ticker, Array.AsReadOnly(new[] { ticker }), headline, string.Empty, source, publishedTick, shock) // 기존 종목별 뉴스의 출처 규칙 사용
        {
        }

        internal MarketNews(string id, string targetLabel, IReadOnlyList<string> targetTickers, string headline, string body, MarketNewsSource source, int publishedTick, double shock, int impactTicks = 0, bool isMarketWide = false, bool isTrue = true, string correctionOfId = null, int correctionOfTick = 0, MarketNewsSource? impactSource = null, int tradingDay = 1, int followUpDay = 0, string followUpTitle = null, MarketNewsReference predecessor = default, string confirmationHeadline = null, string confirmationBody = null) // 기사와 정정 및 연속 이벤트 정보 연결
        {
            Id = id; // 원본 데이터 식별자 저장
            Ticker = targetTickers.Count == 1 ? targetTickers[0] : string.Empty; // 클릭할 단일 종목 선택
            TargetLabel = targetLabel; // 뉴스 대상의 표시 이름 저장
            TargetTickers = targetTickers; // 영향을 받을 읽기 전용 종목 목록 저장
            IsMarketWide = isMarketWide; // 시장 전체 범위 여부 저장
            Headline = headline; // 뉴스 제목 저장
            Body = body; // 뉴스 본문 저장
            TradingDay = tradingDay; // 공개 거래일 저장
            FollowUpDay = followUpDay; // 공개할 결과 발표의 예정일 저장
            FollowUpTitle = followUpTitle; // 아직 공개하지 않을 결과 대신 일정 제목 저장
            Predecessor = predecessor; // 구체적인 선행 기사의 공개 시점 저장
            CorrectionOfId = correctionOfId; // 확인 기사에서만 원본 ID 저장
            CorrectionOfTick = correctionOfTick; // 확인할 원본의 실제 발행 틱 저장
            Source = source; // 출처 종류 저장
            ImpactSource = impactSource ?? source; // 확인 뉴스는 원본과 같은 가격 민감도 적용
            IsTrue = isTrue; // 발표 시점에 감춰진 사실 여부 저장
            PublishedTick = publishedTick; // 발행 틱 저장
            this.shock = shock; // 뉴스의 전체 충격 저장
            this.confirmationHeadline = confirmationHeadline ?? string.Empty; // 원본에 공개하지 않는 정정 제목 저장
            this.confirmationBody = confirmationBody ?? string.Empty; // 원본에 공개하지 않는 정정 본문 저장
            var profile = GetSourceProfile(source); // 출처별 신뢰도와 반영 기간 조회
            SourceName = profile.Name; // 뉴스 출처의 표시 이름 저장
            ReliabilityPercent = profile.Reliability; // 출처의 기본 신뢰도 저장
            ImpactTicks = impactTicks == 0 ? profile.ImpactTicks : impactTicks; // 데이터에 지정한 기간 우선 적용
        }

        internal bool Affects(string ticker) // 대상 범위에 종목이 포함되는지 확인
        {
            if (TargetTickers == null) // 초기값 뉴스의 대상 존재 여부 확인
            {
                return false; // 초기값 뉴스의 가격 충격 없음
            }
            foreach (var target in TargetTickers) // 실제 대상 종목 순회
            {
                if (target == ticker) // 주가 계산 중인 종목과 대상 비교
                {
                    return true; // 가격 충격의 적용 대상 확인
                }
            }
            return false; // 가격에 영향을 주지 않는 종목
        }

        public MarketNewsImpactPhase GetImpactPhase(int tick) => tick < FirstImpactTick ? MarketNewsImpactPhase.Waiting : tick < LastImpactTick ? MarketNewsImpactPhase.Applying : MarketNewsImpactPhase.Finished; // UI와 가격 이동이 공유하는 반영 단계

        private static TimeSpan SessionTime(int tick) => MarketEngine.SessionOpeningTime.Add(TimeSpan.FromMinutes(tick * MarketEngine.MinutesPerTick)); // 틱 번호를 장중 분으로 환산

        internal MarketNews CreateCorrection(int tick, double multiplier) // 잘못된 정보의 원충격을 되돌리는 공식 확인 기사 작성
        {
            var headline = string.IsNullOrEmpty(confirmationHeadline) ? $"사실무근 · {TargetLabel} 보도 정정" : confirmationHeadline; // 기존 데이터와 작성한 정정 제목을 공통 형식으로 표시
            var body = string.IsNullOrEmpty(confirmationBody) ? $"앞서 공개된 ‘{Headline}’ 내용은 사실이 아닌 것으로 확인됐다." : confirmationBody; // 선택 본문 또는 기존 원본 기반 안내 사용
            return new MarketNews($"CONFIRM_{Id}_{PublishedTick}", TargetLabel, TargetTickers, headline, body, MarketNewsSource.Disclosure, tick, -shock * multiplier, isMarketWide: IsMarketWide, correctionOfId: Id, correctionOfTick: PublishedTick, impactSource: ImpactSource, tradingDay: TradingDay, predecessor: new MarketNewsReference(Id, TradingDay, PublishedTick)); // 같은 날짜의 원본에 연결된 역충격 공시 생성
        }

        public bool Equals(MarketNews other) // 데이터 파일을 별도로 읽어도 같은 뉴스인지 비교
        {
            return Id == other.Id && TargetLabel == other.TargetLabel && Headline == other.Headline && Body == other.Body // 원문과 대상 이름 비교
                && confirmationHeadline == other.confirmationHeadline && confirmationBody == other.confirmationBody // 같은 원문에 연결된 실제 확인 문구 비교
                && Source == other.Source && PublishedTick == other.PublishedTick && ImpactTicks == other.ImpactTicks && shock.Equals(other.shock) // 발행 시각과 가격 반영 규칙 비교
                && IsTrue == other.IsTrue && ImpactSource == other.ImpactSource && CorrectionOfId == other.CorrectionOfId && CorrectionOfTick == other.CorrectionOfTick // 시드별 진위와 원본 관계 비교
                && TradingDay == other.TradingDay && FollowUpDay == other.FollowUpDay && FollowUpTitle == other.FollowUpTitle // 공개 날짜와 발표 일정 비교
                && Predecessor.Id == other.Predecessor.Id && Predecessor.Day == other.Predecessor.Day && Predecessor.Tick == other.Predecessor.Tick // 실제 선행 기사 연결 비교
                && IsMarketWide == other.IsMarketWide && (ReferenceEquals(TargetTickers, other.TargetTickers) // 동일한 대상 목록 참조와 시장 범위 확인
                    || (TargetTickers != null && other.TargetTickers != null && TargetTickers.SequenceEqual(other.TargetTickers))); // 별도 목록의 실제 대상 코드 순서 비교
        }

        public override bool Equals(object obj) => obj is MarketNews other && Equals(other); // 객체 비교에서도 뉴스 값 기준 적용

        public override int GetHashCode() => HashCode.Combine(Id, TargetLabel, Headline, Body, Source, PublishedTick, shock, ImpactTicks); // 원문과 공개·충격 설정을 사용한 해시

        internal static (string Name, int Reliability, int ImpactTicks) GetSourceProfile(MarketNewsSource source) => source switch // 기획서의 출처별 신뢰도와 반영 기간
        {
            MarketNewsSource.Disclosure => ("공시", 100, 1), // 공식 공시 정책
            MarketNewsSource.EconomyArticle => ("경제지 기사", 85, 2), // 경제지 기사 정책
            MarketNewsSource.BreakingReport => ("속보·단독", 65, 4), // 속보와 단독 보도 정책
            MarketNewsSource.Community => ("커뮤니티 루머", 40, 6), // 커뮤니티 루머 정책
            MarketNewsSource.Unknown => ("출처 불명", 25, 8), // 출처 불명 뉴스 정책
            _ => throw new ArgumentOutOfRangeException(nameof(source)) // 정의되지 않은 출처 거절
        };

        internal double GetReturnAt(int tick) // 지정한 시장 틱의 추가 수익률 계산
        {
            var step = tick - PublishedTick; // 공개 시점으로부터 흐른 틱
            if (step < 1 || step > ImpactTicks) // 공개 직후와 반영 종료 이후 확인
            {
                return 0d; // 반영 구간 밖의 가격 충격 없음
            }
            if (ImpactTicks == 1) // 다음 틱 한 번에 반영하는 출처 확인
            {
                return shock; // 공시 충격의 전체 반영
            }
            if (ImpactTicks == 2) // 두 틱의 충격이 감쇠하도록 분배
            {
                return shock * (step == 1 ? 0.6d : 0.4d); // 두 틱에서 앞선 충격을 더 크게 유지할 60%와 40%
            }
            if (step == 1) // 긴 반영 기간의 첫 틱 확인
            {
                return shock * 0.4d; // 첫 반영 틱에 전체 충격의 40% 반영
            }

            var remainingSteps = ImpactTicks - 1; // 첫 틱을 뺀 나머지 반영 구간
            var totalWeight = remainingSteps * (remainingSteps + 1) / 2d; // 잔여 선형 감쇠 가중치 합계
            var weight = (ImpactTicks - step + 1) / totalWeight; // 나머지 충격의 해당 틱 비율
            return shock * 0.6d * weight; // 잔여 충격 60%의 분할 반영
        }
    }
}
