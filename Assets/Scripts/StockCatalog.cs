using System; // 종목 목록을 읽기 전용으로 제공
using System.Collections.Generic; // 고정된 종목 정의 목록

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum StockUnlockRank // 종목 거래를 여는 투자 등급
    {
        E, // 처음 열린 세 종목
        D, // 태림반도체 해금
        C, // 셀리언바이오 해금
        B, // 아르카코인 해금과 수수료 우대
        A, // 한 틱 선행 뉴스와 추가 수수료 우대
        S // 최상위 투자자 칭호
    }

    internal readonly struct StockDefinition // 종목별 시세와 해금 데이터
    {
        internal StockQuote OpeningQuote { get; } // 첫날 기업명·티커·기준가
        internal string Industry { get; } // 종목 산업군
        internal double DailyVolatility { get; } // 일간 기본 변동성
        internal double EventSensitivity { get; } // 일반 뉴스의 가격 충격 배율
        internal double RumorSensitivity { get; } // 커뮤니티 또는 출처 불명 뉴스의 배율
        internal StockUnlockRank UnlockRank { get; } // 거래에 필요한 등급
        internal int PriceFloor => (OpeningQuote.Price + 19) / 20; // 기준가의 5% 원 단위 하한

        internal StockDefinition(string ticker, string name, string industry, int basePrice, double dailyVolatility, double eventSensitivity, double rumorSensitivity, StockUnlockRank unlockRank) // 한 종목의 규칙 저장
        {
            OpeningQuote = new StockQuote(ticker, name, basePrice); // 읽기 전용 기준가
            Industry = industry; // 종목 산업군
            DailyVolatility = dailyVolatility; // 일간 표준편차
            EventSensitivity = eventSensitivity; // 일반 이벤트 민감도
            RumorSensitivity = rumorSensitivity; // 루머 민감도
            UnlockRank = unlockRank; // 실제 주문 가능 등급
        }
    }

    internal static class StockCatalog // 여섯 종목과 해금 기준
    {
        internal static IReadOnlyList<StockDefinition> All { get; } = Array.AsReadOnly(new[] // 처음 열린 종목부터 해금 순서대로 등록
        {
            new StockDefinition("DBEN", "동보에너지", "정유·에너지", 35000, 0.03d, 1d, 1d, StockUnlockRank.E), // 중위험 에너지
            new StockDefinition("GAON", "가온리츠", "부동산", 25000, 0.015d, 1d, 0.65d, StockUnlockRank.E), // 저위험 리츠
            new StockDefinition("NXGM", "넥시스게임즈", "게임·엔터", 45000, 0.03d, 1.15d, 1.10d, StockUnlockRank.E), // 중위험 게임
            new StockDefinition("TRSC", "태림반도체", "반도체", 80000, 0.05d, 1.25d, 1.05d, StockUnlockRank.D), // 고위험 반도체
            new StockDefinition("CLBI", "셀리언바이오", "제약·바이오", 120000, 0.05d, 1.60d, 1.25d, StockUnlockRank.C), // 고위험 바이오
            new StockDefinition("ARCA", "아르카코인", "암호화폐", 50000, 0.08d, 1.45d, 2d, StockUnlockRank.B) // 초고위험 암호화폐
        });

        internal static StockUnlockRank EarnedRank(long profit) => profit switch // 누적 실현 손익에 대한 종목 해금 문턱
        {
            >= 200000000L => StockUnlockRank.S, // 누적 실현 수익 2억 원
            >= 100000000L => StockUnlockRank.A, // 누적 실현 수익 1억 원
            >= 50000000L => StockUnlockRank.B, // 누적 실현 수익 5천만 원
            >= 20000000L => StockUnlockRank.C, // 누적 실현 수익 2천만 원
            >= 5000000L => StockUnlockRank.D, // 누적 실현 수익 5백만 원
            _ => StockUnlockRank.E // 초기 등급
        };
    }
}
