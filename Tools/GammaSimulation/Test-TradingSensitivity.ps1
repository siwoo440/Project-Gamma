param([int]$Runs = 200, [int]$FirstSeed = 1) # 한 전략의 시행 수와 첫 시장 시드

$ErrorActionPreference = 'Stop' # 원본 일치 또는 시험 실행 오류 시 종료
$root = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../..')).FullName # 게임과 도구가 있는 저장소 경로
$runId = Get-Date -Format 'yyyyMMdd-HHmmss-fff' # 이전 실험을 유지하는 새 시행 번호
$scratchRoot = Join-Path $root "Builds/TradingSensitivity/$runId" # 게임 원본을 변경하지 않는 시험 경로

$profiles = @( # 실제 기본값과 한 항목씩 변경한 시험 설정
    @{ Name = 'Baseline'; File = ''; From = ''; To = '' }, # 실제 게임 규칙
    @{ Name = 'Volatility085'; File = 'CampaignDifficulty.cs'; From = 'TradingCampaign.DailyLivingCost, 1.0d)'; To = 'TradingCampaign.DailyLivingCost, 0.85d)' }, # 보통 표준편차 배율 0.85
    @{ Name = 'Fee020'; File = 'MarketAccount.cs'; From = '_ => 0.001m'; To = '_ => 0.002m' }, # 기본 거래 수수료 0.20%
    @{ Name = 'ForcedSale010'; File = 'MarketAccount.Liquidation.cs'; From = 'ForcedSaleDiscount = 0.03m'; To = 'ForcedSaleDiscount = 0.01m' } # 강제 매도 페널티 1%
) # 변경 대상 목록

foreach ($profile in $profiles) # 한 규칙만 다른 게임 소스 복사본 제작
{
    $scratch = Join-Path $scratchRoot $profile.Name # 이 설정에만 사용하는 작업 폴더
    $scripts = New-Item -ItemType Directory -Path (Join-Path $scratch 'Assets/Scripts') -Force # 캠페인과 가격 엔진의 사본 경로
    $data = New-Item -ItemType Directory -Path (Join-Path $scratch 'Assets/StreamingAssets/Data') -Force # 같은 시장 뉴스 원본 경로
    $simulation = New-Item -ItemType Directory -Path (Join-Path $scratch 'Tools/GammaSimulation') -Force # 콘솔 프로젝트 사본 경로
    Copy-Item -Path (Join-Path $root 'Assets/Scripts/*.cs') -Destination $scripts.FullName # 현재 게임 코드 복사
    Copy-Item -Path (Join-Path $root 'Assets/StreamingAssets/Data/*.json') -Destination $data.FullName # 뉴스·시장 이벤트 데이터 복사
    Copy-Item -Path (Join-Path $PSScriptRoot '*.cs') -Destination $simulation.FullName # 같은 전략과 집계 코드 복사
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GammaSimulation.csproj') -Destination $simulation.FullName # 상대 참조를 사용하는 콘솔 프로젝트 복사

    if ($profile.File) # 기준 규칙 외 시험 설정인지 확인
    {
        $path = Join-Path $scripts.FullName $profile.File # 바꿀 단일 스크립트 경로
        $code = [IO.File]::ReadAllText($path) # 시험용 사본 읽기
        if ($code.IndexOf($profile.From, [StringComparison]::Ordinal) -lt 0 -or $code.IndexOf($profile.From, [StringComparison]::Ordinal) -ne $code.LastIndexOf($profile.From, [StringComparison]::Ordinal)) # 바꿀 위치 한 곳의 정확한 일치 확인
        {
            throw "$($profile.Name) 원본 수치가 변경되었습니다." # 최신 게임 규칙을 다시 검토하도록 중단
        }
        [IO.File]::WriteAllText($path, $code.Replace($profile.From, $profile.To)) # 시험 사본에서만 한 수치 변경
    }

    $project = Join-Path $simulation.FullName 'GammaSimulation.csproj' # 복사한 콘솔 프로젝트의 진입점
    $output = Join-Path $scratch 'Results' # 이 설정의 시행별 결과 폴더
    & dotnet run --disable-build-servers --project $project --configuration Release --artifacts-path (Join-Path $scratch 'Artifacts') -- $Runs $FirstSeed $output # 기획서의 여섯 전략을 공통 시드로 실행
    if ($LASTEXITCODE -ne 0) # 콘솔 실행 실패 확인
    {
        throw "$($profile.Name) 시뮬레이션에 실패했습니다." # 불완전한 결과로 이후 비교 차단
    }
}

Write-Output $scratchRoot # 원본 시행과 집계가 저장된 위치
