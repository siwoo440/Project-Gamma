$ErrorActionPreference = 'Stop' # 수량과 원본 검증 실패 시 종료
$sourcePath = Join-Path $PSScriptRoot 'Source' # 콘텐츠 원본 경로

function Read-ContentRows
{
    param([string]$Name) # CSV 파일 이름
    $rows = @(Import-Csv -LiteralPath (Join-Path $sourcePath "$Name.csv") -Encoding utf8) # 원본 행 읽기
    if ($rows.Count -eq 0) # 빈 원본 확인
    {
        throw "$Name 원본에 데이터가 없습니다." # 빈 원본 오류
    }
    $key = $rows[0].PSObject.Properties.Name[0] # 원본의 첫 번째 식별자 열
    if (@($rows | Where-Object { [string]::IsNullOrWhiteSpace($_.$key) }).Count -gt 0 -or @($rows | Group-Object $key | Where-Object Count -gt 1).Count -gt 0) # 누락과 중복 식별자 확인
    {
        throw "$Name 원본의 식별자가 비어 있거나 중복됩니다." # 식별자 오류
    }
    return $rows # 검증한 원본 행 반환
}

$events = @(Read-ContentRows 'events') # 독립 이벤트와 연속 이벤트 단계 원본
$chains = @(Read-ContentRows 'event_chains') # 연속 이벤트 목록
$stageIds = @($chains | ForEach-Object { $_.triggerId; $_.positiveId; $_.negativeId }) # 체인에 연결된 세 단계의 식별자
$generalEvents = @($events | Where-Object { $_.id -cnotin $stageIds }) # 독립 시장 이벤트 목록
if ($stageIds.Count -ne 36 -or @($stageIds | Select-Object -Unique).Count -ne 36 -or @($stageIds | Where-Object { $_ -cnotin $events.id }).Count -gt 0) # 연속 이벤트 단계의 중복과 연결 확인
{
    throw '연속 이벤트 단계 연결이 일치하지 않습니다.' # 이벤트 연결 오류
}

$news = @(Read-ContentRows 'news') # 뉴스와 루머 원본
$confirmations = @(Read-ContentRows 'confirmations') # 확인 기사 원본
if ($news.Count -ne 258 -or $confirmations.Count -ne 60 -or @($confirmations | Where-Object { $_.rumorId -cnotin $news.id }).Count -gt 0) # 원문과 확인 뉴스의 대응 확인
{
    throw '뉴스와 확인 기사의 수 또는 연결이 일치하지 않습니다.' # 뉴스 원본 오류
}

$items = @(Read-ContentRows 'items') # 소비 상품과 장비 목록
$documents = @(Read-ContentRows 'narrative_documents') # 서사 문서 목록
$endings = @(Read-ContentRows 'ending_epilogues') # 엔딩 문서 목록
if (@($endings | Where-Object { $_.id -cnotin $documents.id }).Count -gt 0) # 전체 서사 원본에 엔딩 문서 포함 확인
{
    throw '엔딩 원본에 서사 문서가 없는 행이 있습니다.' # 엔딩 원본 오류
}

$locale = @((Read-ContentRows 'localization').key) + @((Read-ContentRows 'narrative_localization').key) # 일반과 서사 한영 키 목록
if (@($locale | Select-Object -Unique).Count -ne $locale.Count) # 두 원본 사이의 중복 번역 키 확인
{
    throw '일반 번역과 서사 번역에 중복 키가 있습니다.' # 번역 키 오류
}

$checks = @( # 기획서 10.12 목표 수량
    @('종목', @(Read-ContentRows 'stocks').Count, 6, 6), # 종목 수
    @('뉴스·루머와 확인 기사', ($news.Count + $confirmations.Count), 318, 318), # 전체 뉴스 수
    @('일반 이벤트', $generalEvents.Count, 60, 60), # 독립 시장 이벤트 수
    @('연속 이벤트', $chains.Count, 12, 12), # 체인 수
    @('생활 이벤트', @(Read-ContentRows 'life_events').Count, 4, 4), # 생활 콘텐츠 수
    @('선택형 이벤트', @(Read-ContentRows 'choice_events').Count, 8, 10), # 선택 콘텐츠 목표 범위
    @('서사 문서', $documents.Count, 28, 28), # 엔딩을 포함한 서사 수
    @('소모품', @($items | Where-Object kind -eq 'CONSUMABLE').Count, 5, 5), # 소모품 수
    @('장비', @($items | Where-Object kind -eq 'EQUIPMENT').Count, 6, 6), # 장비 수
    @('외출 장소', @(Read-ContentRows 'places').Count, 4, 4), # 방문 장소 수
    @('도전과제', @(Read-ContentRows 'achievements').Count, 30, 40), # 과제 목표 범위
    @('엔딩', $endings.Count, 5, 5) # 엔딩 수
) # 검증 항목 목록 완료

foreach ($check in $checks) # 콘텐츠 종류별 목표 확인
{
    if ($check[1] -lt $check[2] -or $check[1] -gt $check[3]) # 최소·최대 수량 확인
    {
        throw "$($check[0]) 수량 $($check[1])개가 목표 $($check[2])~$($check[3])개 범위를 벗어났습니다." # 수량 불일치 오류
    }
    Write-Output "$($check[0]) $($check[1])개" # 검증 수량 출력
}
