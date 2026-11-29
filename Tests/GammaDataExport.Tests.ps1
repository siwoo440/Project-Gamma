$ErrorActionPreference = 'Stop' # 첫 검증 실패 시 중단
$projectDirectory = Split-Path -Parent $PSScriptRoot # 프로젝트 상위 경로
$converterPath = Join-Path $projectDirectory 'Assets/Editor/GammaDataExport.cs' # 실제 변환기 소스 위치

if (-not (Test-Path -LiteralPath $converterPath)) # 구현 소스 존재 확인
{
    throw 'CSV 변환기 구현 누락' # 변환 기능 추가 전 실패 조건
}

Add-Type -Path $converterPath # 에디터에서 쓰는 변환기 컴파일

function Assert-Json([string]$Actual, [string]$Expected, [string]$Label) # 전체 JSON 값과 자료형 대조
{
    $actualTree = [System.Text.Json.Nodes.JsonNode]::Parse($Actual) # 실제 JSON 구조 읽기
    $expectedTree = [System.Text.Json.Nodes.JsonNode]::Parse($Expected) # 수동 작성 기대 구조 읽기
    if (-not [System.Text.Json.Nodes.JsonNode]::DeepEquals($actualTree, $expectedTree)) # 전체 필드와 행 순서 비교
    {
        throw "$Label 불일치`n기대: $Expected`n실제: $Actual" # 차이 확인용 값 표시
    }
}

function Assert-Rejected([string]$Csv, [string]$MessagePart) # 잘못된 CSV의 진단 확인
{
    try # 변환 실패 확인 범위
    {
        [ProjectGamma.Editor.GammaDataExport]::ConvertCsv($Csv, 'Stocks') | Out-Null # 실제 경로 실행
        throw '잘못된 CSV 변환 성공' # 검증 누락 표시
    }
    catch [System.FormatException] # CSV 형식 오류 처리
    {
        if (-not $_.Exception.Message.Contains($MessagePart)) # 원인 또는 행 위치 확인
        {
            throw # 예상 밖 형식 오류 전달
        }
    }
}

$stockHeader = 'id,nameKey,ticker,basePrice,sigmaDaily,industry,eventSensitivity,rumorSensitivity,dividendYield,unlockRank' # 기획서 종목 열
$stockCsv = [string]::Join("`r`n", @($stockHeader, '0001,STOCK_DBEN,DBEN,35000,0.03,"정유, 에너지",1,1,0.02,E', '0002,STOCK_GAON,GAON,25000,0.015,"리츠 ""부동산""",1,0.65,,E', '')) # 두 종목의 CRLF 원본
$expectedStocks = '[{"id":"0001","nameKey":"STOCK_DBEN","ticker":"DBEN","basePrice":35000,"sigmaDaily":0.03,"industry":"정유, 에너지","eventSensitivity":1,"rumorSensitivity":1,"dividendYield":0.02,"unlockRank":"E"},{"id":"0002","nameKey":"STOCK_GAON","ticker":"GAON","basePrice":25000,"sigmaDaily":0.015,"industry":"리츠 \"부동산\"","eventSensitivity":1,"rumorSensitivity":0.65,"dividendYield":null,"unlockRank":"E"}]' # 두 종목의 독립 기대 값

$testDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "gamma-data-$([Guid]::NewGuid())" # 테스트 전용 임시 경로
$csvFile = Join-Path $testDirectory 'stocks.csv' # 테스트 원본 파일 경로
$outputFile = Join-Path $testDirectory 'stocks.json' # 변환 결과 파일 경로
[System.IO.Directory]::CreateDirectory($testDirectory) | Out-Null # 원본 보관 폴더 생성

try # 검증 후 테스트 파일 정리
{
    [System.IO.File]::WriteAllText($csvFile, $stockCsv, [System.Text.UTF8Encoding]::new($true)) # BOM이 있는 UTF-8 원본 저장
    $stockResult = [ProjectGamma.Editor.GammaDataExport]::ConvertFile($csvFile, 'Stocks') # 실제 원본 파일 변환
    if ($stockResult.RowCount -ne 2) # 종목 원본 행 수 대조
    {
        throw '종목 행 수 불일치' # 누락 행 표시
    }

    $savedPath = [ProjectGamma.Editor.GammaDataExport]::Save($testDirectory, $stockResult) # 변환 결과 내보내기
    if ($savedPath -cne $outputFile) # 정해진 이름 확인
    {
        throw '종목 출력 파일 이름 불일치' # 다른 데이터 파일명 차단
    }

    Assert-Json ([System.IO.File]::ReadAllText($savedPath)) $expectedStocks '종목 원본 2행과 내보낸 JSON' # 저장된 전체 종목 필드 대조
    [ProjectGamma.Editor.GammaDataExport]::Save($testDirectory, $stockResult) | Out-Null # 기존 JSON 교체 경로 실행
    Assert-Json ([System.IO.File]::ReadAllText($savedPath)) $expectedStocks '재저장한 종목 JSON' # 교체 후 전체 값 대조
}
finally # 검증 전용 파일 제거
{
    [System.IO.File]::Delete($csvFile) # 종목 CSV 삭제
    [System.IO.File]::Delete($outputFile) # 종목 JSON 삭제
    [System.IO.Directory]::Delete($testDirectory) # 임시 파일 누락 확인 후 빈 폴더 삭제
}

$eventCsv = 'id,name,targets,impactMin,impactMax,probability,delayTicks,durationDays,category,maxOccurrence,cooldownDays' + "`n" + 'EVT_01,"공급 차질' + "`n" + '2차 공시",DBEN|GAON,-0.08,-0.03,2.5e-1,2,4,medium,1,5' # 줄바꿈이 포함된 기획서 이벤트 예시 열
$expectedEvents = '[{"id":"EVT_01","name":"공급 차질\n2차 공시","targets":["DBEN","GAON"],"impactMin":-0.08,"impactMax":-0.03,"probability":0.25,"delayTicks":2,"durationDays":4,"category":"medium","maxOccurrence":1,"cooldownDays":5}]' # 이벤트 한 행의 독립 기대 값
Assert-Json ([ProjectGamma.Editor.GammaDataExport]::ConvertCsv($eventCsv, 'Events').Json) $expectedEvents '이벤트 원본 1행' # 줄바꿈·음수·배열·지수 표기 대조

$placeCsv = "id,nameKey,openHour,closeHour,travelMinutes,stayMinutes,functions`nBANK,PLACE_BANK,9,16,60,60,PAY_INTEREST|REPAY_DEBT|BUY_DEFERRAL" # 기획서 은행 장소 예시
$expectedPlaces = '[{"id":"BANK","nameKey":"PLACE_BANK","openHour":9,"closeHour":16,"travelMinutes":60,"stayMinutes":60,"functions":["PAY_INTEREST","REPAY_DEBT","BUY_DEFERRAL"]}]' # 기획서 은행 JSON 값
Assert-Json ([ProjectGamma.Editor.GammaDataExport]::ConvertCsv($placeCsv, 'Places').Json) $expectedPlaces '장소 원본 1행' # 기획서 장소 필드 대조

$balanceCsv = "id,enabled:bool,amount:integer,ratio:number,labels:list,description:text`n`n0007,TRUE,9223372036854775807,0.0125,,  문자열  " # 명시 자료형과 빈 행의 원본
$expectedBalance = '[{"id":"0007","enabled":true,"amount":9223372036854775807,"ratio":0.0125,"labels":[],"description":"  문자열  "}]' # 문자열 공백과 64비트 정수 기대 값
Assert-Json ([ProjectGamma.Editor.GammaDataExport]::ConvertCsv($balanceCsv, 'Balance').Json) $expectedBalance '명시 자료형 원본 1행' # 자료형과 공백 대조

$newsCsv = "id,headline,targets,impactMin,impactMax,probability,delayTicks,publishedTick`n0003,가격 동향,ALL,-0.01,0.02,,0,3" # 뉴스 실행기가 읽는 열
$expectedNews = '[{"id":"0003","headline":"가격 동향","targets":["ALL"],"impactMin":-0.01,"impactMax":0.02,"probability":null,"delayTicks":0,"publishedTick":3}]' # 뉴스 자료형의 독립 기대 값
Assert-Json ([ProjectGamma.Editor.GammaDataExport]::ConvertCsv($newsCsv, 'News').Json) $expectedNews '뉴스 원본 1행' # 기본 뉴스 열 자료형 대조

Assert-Rejected "id,id:text`nA,B" '중복 헤더' # 자료형을 뗀 후의 중복 이름 검증
Assert-Rejected "id,basePrice`nA,35원" 'basePrice' # 숫자 열의 문자열 거부 검증
Assert-Rejected "id,basePrice`nA" '2행' # 원본 행 위치를 표시하는 길이 검증
Assert-Rejected "id,note`nA,`"미완성`n문장" '2행' # 닫히지 않은 인용부호의 시작 행 검증
Assert-Rejected "id,note`nA,기존`nA,중복" '중복 ID' # 중복 레코드 작성 거부 검증

Write-Output 'CSV 원본·JSON 대조 통과 (종목 2행, 이벤트·장소·밸런스·뉴스 각 1행, 오류 5건)' # 대조 범위와 결과 표시
