using System; // 출처 검증과 뉴스 발생 시각
using System.Collections.Generic; // 읽기 전용 뉴스 일정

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

    public readonly struct MarketNews // 종목 뉴스와 분할 반영 설정
    {
        internal static IReadOnlyList<MarketNews> PrototypeSchedule { get; } = Array.AsReadOnly(new[] // 한 거래일의 재현 가능한 뉴스 예시
        {
            new MarketNews("DBEN", "동보에너지, 장기 공급계약 공시", MarketNewsSource.Disclosure, 3, 0.06d), // 09시 30분 공급계약 공시
            new MarketNews("GAON", "가온리츠, 주요 임대 계약 갱신", MarketNewsSource.EconomyArticle, 9, 0.05d), // 10시 30분 임대 계약 기사
            new MarketNews("NXGM", "넥시스게임즈, 신작 출시 연기 보도", MarketNewsSource.BreakingReport, 15, -0.08d), // 11시 30분 출시 일정 속보
            new MarketNews("DBEN", "동보에너지, 설비 중단설", MarketNewsSource.Community, 22, -0.10d), // 12시 40분 설비 루머
            new MarketNews("GAON", "가온리츠, 신규 자산 편입설", MarketNewsSource.Unknown, 28, 0.15d) // 13시 40분 출처 불명 뉴스
        });

        public string Ticker { get; } // 뉴스가 직접 영향을 주는 종목 코드
        public string Headline { get; } // 장중 뉴스 제목
        public MarketNewsSource Source { get; } // 뉴스의 출처 종류
        public string SourceName { get; } // 화면에 표시할 출처 이름
        public int ReliabilityPercent { get; } // 출처 정책의 신뢰도 수치
        public int PublishedTick { get; } // 뉴스 공개 틱 번호
        public TimeSpan PublishedTime => MarketEngine.SessionOpeningTime.Add(TimeSpan.FromMinutes(PublishedTick * MarketEngine.MinutesPerTick)); // 장중 뉴스 공개 시각
        internal int ImpactTicks { get; } // 다음 틱부터 분할 반영하는 기간
        private readonly double shock; // 모든 반영 틱의 수익률 충격 합계

        internal MarketNews(string ticker, string headline, MarketNewsSource source, int publishedTick, double shock) // 출처 규칙을 적용한 뉴스 생성
        {
            Ticker = ticker; // 영향을 받을 종목 코드 저장
            Headline = headline; // 뉴스 제목 저장
            Source = source; // 출처 종류 저장
            PublishedTick = publishedTick; // 발행 틱 저장
            this.shock = shock; // 뉴스의 전체 충격 저장
            (SourceName, ReliabilityPercent, ImpactTicks) = source switch // 기획서의 출처별 신뢰도와 반영 기간
            {
                MarketNewsSource.Disclosure => ("공시", 100, 1), // 공식 공시 정책
                MarketNewsSource.EconomyArticle => ("경제지 기사", 85, 2), // 경제지 기사 정책
                MarketNewsSource.BreakingReport => ("속보·단독", 65, 4), // 속보와 단독 보도 정책
                MarketNewsSource.Community => ("커뮤니티 루머", 40, 6), // 커뮤니티 루머 정책
                MarketNewsSource.Unknown => ("출처 불명", 25, 8), // 출처 불명 뉴스 정책
                _ => throw new ArgumentOutOfRangeException(nameof(source)) // 정의되지 않은 출처 거절
            };
        }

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
                return shock * (step == 1 ? 0.6d : 0.4d); // 첫 틱 60%와 다음 틱 40%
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
