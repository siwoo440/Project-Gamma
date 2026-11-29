using System; // 고정 문화권 숫자와 통계 계산
using System.IO; // 결과 폴더와 UTF-8 파일 출력
using System.Linq; // 종목별, 월별, 시드별 통계 순회
using System.Text; // 한글 요약과 CSV의 UTF-8 저장
using ProjectGamma.Market; // 실제 상장 종목의 위험도 설정

internal static partial class MarketAudit // 시장 검증의 집계표와 재현 자료
{
    private static void WriteAudit(string directory, AuditRun[] runs, string newsHash, string eventsHash, string chainsHash) // 요약·시드별 시세·월별 기사·공개 순서 파일 생성
    {
        Directory.CreateDirectory(directory); // 사용자가 지정한 결과 폴더 확보
        using var summary = Writer(directory, "market-audit.md"); // GDD 기준과 수치를 함께 볼 요약
        using var prices = Writer(directory, "market-audit-prices.csv"); // 측정한 시드별 종목 가격과 위반 건수
        using var stocks = Writer(directory, "market-audit-stocks.csv"); // 종목별 연간 수익률과 극값 범위 비율
        using var months = Writer(directory, "market-audit-months.csv"); // 월별 공개 기사의 분모와 강도
        using var timeline = Writer(directory, "market-audit-chronology.csv"); // 시드별 정정·후속 발표·위기 검증
        summary.WriteLine("---\n# 13.3–13.6 시장 검증"); // 검증한 기획서 범위 제목
        summary.WriteLine($"\n보통 난이도 {runs.Length:N0}회, 시드 {runs[0].Seed}–{runs[runs.Length - 1].Seed}, 회당 {TradingCampaign.TradingDayLimit}거래일 × {MarketEngine.TicksPerSession}틱. 실제 시장 엔진만 만기까지 실행했다."); // 조기 종료를 배제한 시장 모집단 설명
        summary.WriteLine($"\n- news.json SHA-256 `{newsHash}`\n- events.json SHA-256 `{eventsHash}`\n- event_chains.json SHA-256 `{chainsHash}`"); // 재현 시 사용한 설치 뉴스 데이터의 원본 식별값
        summary.WriteLine("\n---\n## 13.3–13.4 종목 수익률과 가격 범위"); // 가격 검증 구간 제목
        summary.WriteLine("\n연 수익률은 252거래일 종가÷첫 시가−1이다. 배당과 액면분할은 이 시장 실행 경로에 구현되어 있지 않아 가격 수익률을 표시한다. 이동 범위는 시가와 모든 10분봉의 극값으로 계산했다."); // 관측 수익률 정의와 기업행동 한계
        summary.WriteLine("\n| 종목 | 연 수익률 평균 | 연 수익률 중앙값 | 일간 실현 변동성 | 최저가 평균 배율 | 최고가 평균 배율 | 최저가 20–40% | 최고가 300–800% | 두 범위 동시 |"); // 기획 범위와 경제 지표의 표 열
        summary.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|"); // 수치 표의 정렬
        prices.WriteLine("seed,ticker,base,low,high,final,annual_price_return,observed_daily_log_volatility,low_ratio,high_ratio,opening_band_violations,previous_close_band_violations,lower_hits,upper_hits,split_threshold_days"); // 개별 시드 수익률과 원래 가격을 포함한 열
        stocks.WriteLine("ticker,configured_daily_volatility,mean_annual_price_return,median_annual_price_return,mean_observed_daily_log_volatility,mean_low_ratio,min_low_ratio,max_low_ratio,mean_high_ratio,min_high_ratio,max_high_ratio,low_in_band_count,high_in_band_count,both_in_band_count,opening_band_violations,previous_close_band_violations,lower_hits,upper_hits,lowest_opening_return,highest_opening_return,runs_above_split_threshold,split_threshold_days"); // 각 종목의 원래 분포와 범위의 표본 수
        foreach (var run in runs) // 실제 시장의 시드 순서 유지
        {
            for (var i = 0; i < run.Prices.Length; i++) // 도메인에 등록한 종목 순서 유지
            {
                var ticker = StockCatalog.All[i].OpeningQuote.Ticker; // 현재 가격 행의 종목 식별자
                var price = run.Prices[i]; // 한 시장에서의 종목 가격 변동 원본
                prices.WriteLine(F($"{run.Seed},{ticker},{price.Base},{price.Min},{price.Max},{price.Close},{price.PriceReturn:R},{price.ObservedVolatility:R},{(double)price.Min / price.Base:R},{(double)price.Max / price.Base:R},{price.DailyViolations},{price.PreviousCloseViolations},{price.LowerHits},{price.UpperHits},{price.SplitThresholdDays}")); // 동일한 문화권으로 저장할 시드별 시세
            }
        }
        for (var i = 0; i < StockCatalog.All.Count; i++) // 각 종목의 시장 전체 분포 한 행으로 출력
        {
            WriteStock(summary, stocks, StockCatalog.All[i], runs.Select(run => run.Prices[i]).ToArray()); // 논리적으로 같은 종목의 모든 시드 통계
        }
        var allPrices = runs.SelectMany(run => run.Prices).ToArray(); // 시장 전체의 종목·시드별 가격 표본
        var tickerDays = (long)allPrices.Length * TradingCampaign.TradingDayLimit; // 종목별 거래일을 시장 전체로 합친 분모
        summary.WriteLine(F($"\n- 시가 대비 ±30% 밖의 종목·거래일 {allPrices.Sum(price => price.DailyViolations):N0}/{tickerDays:N0}. 하한에 닿은 종목·거래일 {allPrices.Sum(price => price.LowerHits):N0}, 상한에 닿은 종목·거래일 {allPrices.Sum(price => price.UpperHits):N0}.")); // 원 단위 가격 제한의 위반과 실제 도달 집계
        summary.WriteLine(F($"- 전일 종가 대비 ±30% 밖의 종목·거래일 {allPrices.Sum(price => price.PreviousCloseViolations):N0}/{tickerDays:N0}. 엔진은 시가 기준 제한을 적용하며 개장 갭이 있다. 첫날 기준은 첫 시가다.")); // 기획 문구의 다른 기준과 증거 구분
        summary.WriteLine(F($"- 기준가 20배를 넘는 종목·거래일 {allPrices.Sum(price => price.SplitThresholdDays):N0}. 가온리츠의 배당 포함 수익률과 저위험 단독 운용 클리어 여부는 이 시장 단독 실행으로 판정할 수 없다.")); // 분할 조건 초과 횟수와 계좌 없는 실험 해석
        WriteMonths(summary, months, runs); // 연간 뉴스 빈도와 월별 차이
        WriteTimeline(summary, timeline, runs); // 공식 위기와 모든 연결 검증 결과
    }

    private static void WriteStock(StreamWriter summary, StreamWriter csv, StockDefinition stock, PriceRun[] values) // 종목별 위험도·연간 수익·장기 가격 범위 집계
    {
        var ticker = stock.OpeningQuote.Ticker; // 종목의 게임 내 식별자
        var returns = values.Select(price => price.PriceReturn).OrderBy(value => value).ToArray(); // 중앙값을 위한 실현 수익률 정렬
        var median = (returns[(returns.Length - 1) / 2] + returns[returns.Length / 2]) / 2d; // 홀수와 짝수 표본 모두의 중앙값
        var volatility = values.Average(price => price.ObservedVolatility); // 시드별 종가 로그수익률 변동성의 산술 평균
        var lows = values.Select(price => (double)price.Min / price.Base).ToArray(); // 최저가의 첫 시가 대비 배율
        var highs = values.Select(price => (double)price.Max / price.Base).ToArray(); // 최고가의 첫 시가 대비 배율
        var lowCount = lows.Count(LowWithin); // 목표 최저 범위 안의 독립 시장 수
        var highCount = highs.Count(HighWithin); // 목표 최고 범위 안의 독립 시장 수
        var bothCount = lows.Zip(highs, (low, high) => LowWithin(low) && HighWithin(high)).Count(value => value); // 같은 시드에서 두 범위를 모두 만족한 횟수
        summary.WriteLine(F($"| {ticker} | {returns.Average():P2} | {median:P2} | {volatility:P2} | {lows.Average():F3}× | {highs.Average():F3}× | {Ratio(lowCount, values.Length):P2} | {Ratio(highCount, values.Length):P2} | {Ratio(bothCount, values.Length):P2} |")); // 시드별 극값 조건을 같은 분모로 비교
        csv.WriteLine(F($"{ticker},{stock.DailyVolatility:R},{returns.Average():R},{median:R},{volatility:R},{lows.Average():R},{lows.Min():R},{lows.Max():R},{highs.Average():R},{highs.Min():R},{highs.Max():R},{lowCount},{highCount},{bothCount},{values.Sum(price => price.DailyViolations)},{values.Sum(price => price.PreviousCloseViolations)},{values.Sum(price => price.LowerHits)},{values.Sum(price => price.UpperHits)},{values.Min(price => price.LowestSessionReturn):R},{values.Max(price => price.HighestSessionReturn):R},{values.Count(price => price.SplitThresholdDays > 0)},{values.Sum(price => price.SplitThresholdDays)}")); // CI와 재계산에 사용할 원본 집계 열
    }

    private static bool LowWithin(double ratio) => ratio >= 0.20d && ratio <= 0.40d; // 최저가가 목표 범위에 있는지 확인

    private static bool HighWithin(double ratio) => ratio >= 3d && ratio <= 8d; // 최고가가 목표 범위에 있는지 확인

    private static void WriteMonths(StreamWriter summary, StreamWriter csv, AuditRun[] runs) // 원본과 확인 공시를 구분한 실제 시장 이벤트 빈도
    {
        var months = runs.SelectMany(run => run.Months).ToArray(); // 시드·월 단위의 연간 관측값
        var days = (long)runs.Length * TradingCampaign.TradingDayLimit; // 실행한 전체 거래일
        var monthDays = (long)runs.Length * TradingCampaign.TradingDaysPerMonth; // 한 달에 관측한 거래일 수
        var originals = months.Sum(month => month.Originals); // 거짓률과 저신뢰율의 원문 분모
        var published = months.Sum(month => month.Published); // 표준 뉴스 바의 원문과 정정 총합
        var low = months.Sum(month => month.LowReliability); // 커뮤니티 루머 이하 판정 건수
        var falseCount = months.Sum(month => month.False); // 오보·거짓으로 판정된 원문 건수
        summary.WriteLine("\n---\n## 13.5 정보 발생 빈도"); // 원문·정정 발행량 집계 제목
        summary.WriteLine(F($"\n- 거래일 평균 공개 {Ratio(published, days):F3}건, 원문 {Ratio(originals, days):F3}건. 하루 3–5건에 해당한 날 {Ratio(months.Sum(month => month.DaysInTarget), days):P2}.")); // 목표 3~5건 비교에 사용할 실제 평균과 일별 비율
        summary.WriteLine(F($"- 저신뢰도 {low:N0}건, 원문 대비 {Ratio(low, originals):P2}, 전체 공개 대비 {Ratio(low, published):P2}. 거짓 {falseCount:N0}건, 원문 대비 {Ratio(falseCount, originals):P2}, 전체 공개 대비 {Ratio(falseCount, published):P2}.")); // '전체'에 정정을 포함하는지 받아들일 수 있게 두 분모 제공
        summary.WriteLine(F($"- 절대 충격 15% 이상 원문 월평균 {Ratio(months.Sum(month => month.Large), months.Length):F3}건. 종목 민감도 적용 시 한 종목이라도 15% 이상인 원문 {Ratio(months.Sum(month => month.LargeWithSensitivity), months.Length):F3}건. 15% 이상 확인 공시 {Ratio(months.Sum(month => month.LargeCorrections), months.Length):F3}건.")); // 가격의 실제 변동과 분리한 설계 충격 횟수
        summary.WriteLine("- 생활 이벤트의 발생 빈도는 미측정이다. 이 시장 경로는 생활 이벤트를 발행하지 않으며 현재 데이터에는 카탈로그 전용으로 표시되어 있다."); // 배포 카탈로그를 실행 증거로 사용하지 않음
        csv.WriteLine("month,days,published,originals,low_reliability,false_originals,raw_large_originals,sensitivity_large_originals,raw_large_corrections,over_small_originals,days_with_3_to_5_published"); // 동일 시드 수의 월별 건수와 분모
        for (var index = 0; index < runs[0].Months.Length; index++) // 달마다 동일한 관측 모집단 검사
        {
            var current = runs.Select(run => run.Months[index]).ToArray(); // 해당 월의 각 시장 관측치
            csv.WriteLine(F($"{index + 1},{monthDays},{current.Sum(month => month.Published)},{current.Sum(month => month.Originals)},{current.Sum(month => month.LowReliability)},{current.Sum(month => month.False)},{current.Sum(month => month.Large)},{current.Sum(month => month.LargeWithSensitivity)},{current.Sum(month => month.LargeCorrections)},{current.Sum(month => month.OverSmall)},{current.Sum(month => month.DaysInTarget)}")); // 월별 설계 빈도에 사용할 원본 건수 출력
        }
        summary.WriteLine(F($"\n첫 달 소규모 상한 8%를 넘는 원문 {runs.Sum(run => run.Months[0].OverSmall):N0}건이며 15% 이상은 {runs.Sum(run => run.Months[0].Large):N0}건이었다.")); // 학습 시기에 실제로 발행한 충격 측정
    }

    private static void WriteTimeline(StreamWriter summary, StreamWriter csv, AuditRun[] runs) // 위기 전개와 기사 공개 순서의 실제 증거
    {
        var values = runs.Select(run => run.Timeline).ToArray(); // 한 시장마다 발생한 전체 확인 경로
        summary.WriteLine("\n---\n## 13.6 위기 일정과 공개 순서"); // 시장에서 직접 검증할 수 있는 난이도 요소 소개
        summary.WriteLine(F($"\n- 임상 시작 12일 20틱 {values.Sum(value => value.TrialStart):N0}회. 27일 15틱 성공 {values.Sum(value => value.TrialSuccess):N0}회, 실패 {values.Sum(value => value.TrialFailure):N0}회.")); // 대표적인 연속 이벤트 분기와 예정일 확인
        summary.WriteLine(F($"- 실제 공개 시각 또는 다음 틱부터 반영하는 범위 위반 {values.Sum(value => value.InvalidPublication):N0}건. 확인 공시 {values.Sum(value => value.Corrections):N0}건, 연결·1–6틱 지연·역충격 위반 {values.Sum(value => value.InvalidCorrections):N0}건.")); // 실제 기사 목록에 추가되는 순간과 반영 시점 확인
        summary.WriteLine(F($"- 후속 일정 예고 {values.Sum(value => value.Forecasts):N0}건, 실제 후속 발표 {values.Sum(value => value.FollowUps):N0}건, 일정·연결·분기 위반 {values.Sum(value => value.InvalidFollowUps):N0}건.")); // 모든 연속 이벤트의 공개 데이터 수와 위반 횟수
        summary.WriteLine("\n| 위기 | 공개 횟수 | 공개 당시 가격 대비 당일 종가 평균 | 7거래일째 종가 평균 |"); // 위기 공개와 실제 시세의 구분 표
        summary.WriteLine("|---|---:|---:|---:|"); // 비율과 발생 건수 정렬
        for (var index = 0; index < crises.Length; index++) // 설정된 두 위기의 날짜와 실현 수익률 출력
        {
            var which = index; // 람다에서 고정할 위기 번호
            var crisis = crises[which]; // 알려진 이벤트의 실제 공개 식별자
            var count = values.Sum(value => which == 0 ? value.FirstCrisis : value.SecondCrisis); // 해당 날짜의 정확한 공개 횟수
            summary.WriteLine(F($"| {crisis.Id} · {crisis.Day}일 {crisis.Tick}틱 | {count:N0}/{runs.Length:N0} | {Ratio(values.Sum(value => value.CrisisSameDay[which]), count):P2} | {Ratio(values.Sum(value => value.CrisisSevenDays[which]), count):P2} |")); // 위기 발행 이후 동일금액 가중 평균 시세
        }
        summary.WriteLine("\n7거래일 가격 변화에는 그 기간의 다른 뉴스와 난수가 포함된다. 계좌의 파산 보호, 은행 방문, 기능 해금과 만기 화면은 시장 단독 실행의 범위 밖이다."); // 관측된 등락에서 기능·인과관계를 별도로 해석
        csv.WriteLine("seed,corrections,invalid_corrections,forecasts,followups,invalid_followups,invalid_publication,trial_start,trial_success,trial_failure,day48_published,day133_published,day48_close_return,day48_seventh_close_return,day133_close_return,day133_seventh_close_return"); // 공개 시점과 시장 시세의 시드별 감사 열
        foreach (var run in runs) // 시드별 발생 원본의 고정 순서
        {
            var time = run.Timeline; // 한 시드의 실제 공개·시장 자료
            csv.WriteLine(F($"{run.Seed},{time.Corrections},{time.InvalidCorrections},{time.Forecasts},{time.FollowUps},{time.InvalidFollowUps},{time.InvalidPublication},{time.TrialStart},{time.TrialSuccess},{time.TrialFailure},{time.FirstCrisis},{time.SecondCrisis},{time.CrisisSameDay[0]:R},{time.CrisisSevenDays[0]:R},{time.CrisisSameDay[1]:R},{time.CrisisSevenDays[1]:R}")); // 정확한 원본 부동소수점과 발생 횟수 저장
        }
    }

    private static double Ratio(double number, long total) => total == 0 ? double.NaN : number / total; // 관측값이 없는 경우에는 비율을 누락 표시

    private static string F(FormattableString value) => FormattableString.Invariant(value); // 한국어·영어 실행 환경에서 같은 숫자 구분자 사용

    private static StreamWriter Writer(string path, string filename) => new StreamWriter(Path.Combine(path, filename), false, new UTF8Encoding(false)); // 고정된 UTF-8 결과 파일의 처음부터 작성
}
