param( # 압축을 푼 실제 Windows 플레이어와 확인할 실행 종류
    [Parameter(Mandatory)][string]$Player, # 배포본 ProjectGamma.exe의 로컬 경로
    [Parameter(Mandatory)][ValidateSet('Demo','Release')][string]$Edition, # 데모 또는 본편으로 분리한 프로필
    [ValidateRange(1,60)][int]$TimeoutSeconds = 45 # 최초 실행을 기다릴 최대 시간
) # 실행 옵션 입력 완료

$ErrorActionPreference = 'Stop' # 신규 시작 또는 기록 오류 시 실패 처리
$exe = Get-Item -LiteralPath $Player # 실제 압축 해제 경로 확인
if ($exe.PSIsContainer -or $exe.Name -cne 'ProjectGamma.exe' -or !(Test-Path -LiteralPath (Join-Path $exe.Directory.FullName 'ProjectGamma_Data') -PathType Container)) # 실제 프로젝트 플레이어와 데이터 디렉터리 확인
{
    throw 'ProjectGamma.exe와 같은 폴더의 플레이어 데이터가 필요합니다.' # 잘못된 실행 파일이나 빈 배포 차단
}

$repo = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../..')).FullName # 프로젝트의 검증 결과 경로 계산
$runDir = Join-Path $repo ('Builds/GammaRelease/FirstLaunch/'+$Edition+'-'+[guid]::NewGuid().ToString('N')) # 사용자 개인 저장과 분리한 새 실행 폴더
New-Item -Path $runDir -ItemType Directory | Out-Null # 이 테스트만 사용하는 고유 위치 생성
$profile = Join-Path $runDir 'Profile' # 앱에 넘길 신규 저장 프로필
$log = Join-Path $runDir 'Player.log' # 해당 배포본의 시작 로그 저장 경로
$slotDir = Join-Path $profile $(if ($Edition -eq 'Demo') { 'DemoCampaignSaves' } else { 'CampaignSaves' }) # 실행 종류에 맞는 저장 폴더
$arguments = @('-batchmode','-nographics','-logFile',('"'+$log+'"')) # 화면이나 사용자 조작 없이 실제 플레이어 실행
$process = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.Directory.FullName -ArgumentList $arguments -Environment @{ PROJECT_GAMMA_PROFILE_ROOT = $profile } -WindowStyle Hidden -PassThru # 일반 사용자 저장을 사용하지 않는 배포본 실행
$timer = [Diagnostics.Stopwatch]::StartNew() # 첫 저장 생성까지 관측하는 단조 시계
try # 실행 성공이나 실패와 무관하게 이번 검사 프로세스만 정리
{
    $slot = $null # 최초 실행에서 확인할 정상 저장 파일
    do # 플레이어의 자동 저장이 만들어지는 실제 실행을 대기
    {
        if (Test-Path -LiteralPath $slotDir -PathType Container) # 기대한 실행 종류가 신규 프로필에 저장하는지 확인
        {
            $slot = Get-ChildItem -LiteralPath $slotDir -File -Filter '*.gamma' -Recurse | Where-Object Length -gt 64 | Select-Object -First 1 # 게임 코드가 생성한 완료 저장 파일 확인
        }
        if ($slot -or $process.HasExited) # 파일 생성이나 앱 자체의 종료 여부 확인
        {
            break # 검증 결과가 확인되어 대기 종료
        }
        Start-Sleep -Milliseconds 200 # 작업을 방해하지 않는 짧은 대기
    }
    while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) # 제한 시간 초과 전에 성공 신호 확인

    if (!$slot -or $process.HasExited) # 유효한 신규 저장을 만들고 실행이 지속되는 상태인지 확인
    {
        throw "신규 $Edition 실행에서 저장 상태를 확인하지 못했습니다. $log" # 실제 배포본과 원인 로그로 실패 추적
    }
    $report = [ordered]@{ # 테스트에서 직접 얻은 배포 실행 증빙
        edition = $Edition # 데모와 본편 구분
        windows = [Environment]::OSVersion.VersionString # 실행한 로컬 Windows 환경
        profile = 'new-isolated' # 이전 세이브가 없던 격리 폴더
        executableSha256 = (Get-FileHash -LiteralPath $exe.FullName).Hash # 실제 배포 실행 파일 검증 지문
        firstSaveSha256 = (Get-FileHash -LiteralPath $slot.FullName).Hash # 신규 시작에서 생성한 저장 파일 지문
        saveFile = $slot.Name # 앱이 작성한 정상 저장 파일 이름
        secondsToSave = [Math]::Round($timer.Elapsed.TotalSeconds, 3) # 실행부터 자동 저장 확인까지의 시간
        exit = 'test-harness-stop' # 프로세스의 정상 첫 실행 확인 뒤 검증 종료 표시
    }
    $proof = Join-Path $runDir 'first-launch.json' # 정확한 실행 증빙의 파일 경로
    $report | ConvertTo-Json | Set-Content -LiteralPath $proof -Encoding utf8 # 검증 결과 기록
    Get-Content -LiteralPath $proof # 배치 작업에서 확인할 결과 출력
    Write-Output $runDir # 후속 로그 확인이나 아카이브에 사용할 작업 폴더
}
finally # 사용자 프로그램이 아닌 이번 테스트용 플레이어만 정리
{
    if (!$process.HasExited) # 등록한 실행 프로세스 자체가 남아 있는지 확인
    {
        Stop-Process -InputObject $process # 테스트가 만든 해당 플레이어만 종료
    }
}
