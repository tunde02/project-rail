<#
검증 일괄 실행. 정해진 명령을 돌리고 결과를 파일로 남긴다(모델 없이 돌리는 단계, AGENTS.md "테스트 단계").

  .\tools\run_checks.ps1                 # 기본: ① 데이터 + ② 시뮬레이션 + 빌드 + KeyProbe + 경제 시뮬레이터
  .\tools\run_checks.ps1 -Tier data      # ① 데이터 검증만(대본·도감·용어 JSON을 바꿨을 때)
  .\tools\run_checks.ps1 -Tier sim       # ② 시뮬레이션 테스트만
  .\tools\run_checks.ps1 -Tier godot     # ③ 실제 실행 시나리오(Godot 창이 뜬다)
  .\tools\run_checks.ps1 -UpdateEconomyBaseline   # 경제 시뮬레이터 기준 출력을 지금 출력으로 갱신(수치를 의도적으로 바꾼 뒤)

결과: .checks/checks-<시각>.log, 마지막 줄 요약. 하나라도 실패하면 종료 코드 1.
#>
param(
    [ValidateSet('all', 'data', 'sim', 'godot')]
    [string]$Tier = 'all',
    [switch]$UpdateEconomyBaseline
)

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$outDir = Join-Path $root '.checks'
New-Item -ItemType Directory -Force $outDir | Out-Null
$log = Join-Path $outDir ("checks-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
$baseline = Join-Path $root 'tools/economy_sim.expected.txt'
$results = [System.Collections.Generic.List[string]]::new()
$failed = $false

function Write-Log([string]$text) { Add-Content -Path $log -Value $text -Encoding utf8 }

function Invoke-Step([string]$name, [scriptblock]$body) {
    Write-Log "===== $name ====="
    $out = & $body 2>&1 | Out-String
    $code = $LASTEXITCODE
    Write-Log $out
    $ok = ($code -eq 0)
    $script:results.Add(("{0} {1}" -f ($(if ($ok) { 'PASS' } else { 'FAIL' }), $name)))
    if (-not $ok) { $script:failed = $true }
    return $out
}

function Get-TestSummary([string]$out) {
    $line = ($out -split "`n" | Where-Object { $_ -match '(Passed!|Failed!|통과!|실패!)' } | Select-Object -Last 1)
    if ($line) { return $line.Trim() } else { return '' }
}

if ($UpdateEconomyBaseline) {
    $sim = & python -X utf8 tools/economy_sim.py | Out-String
    [System.IO.File]::WriteAllText($baseline, $sim.Replace("`r`n", "`n"), [System.Text.UTF8Encoding]::new($false))
    Write-Output "경제 시뮬레이터 기준 출력 갱신: $baseline (GDD 4.4.11도 같이 고칠 것)"
    exit 0
}

if ($Tier -in 'all', 'data') {
    $o = Invoke-Step '① 데이터 검증 (Category=Data)' { dotnet test DesktopRail.slnx --filter 'Category=Data' --nologo }
    $results[$results.Count - 1] += "  " + (Get-TestSummary $o)
}
if ($Tier -in 'all', 'sim') {
    $o = Invoke-Step '② 시뮬레이션 (Category!=Data&Category!=Godot)' { dotnet test DesktopRail.slnx --filter 'Category!=Data&Category!=Godot' --nologo }
    $results[$results.Count - 1] += "  " + (Get-TestSummary $o)
}
if ($Tier -eq 'godot') {
    Invoke-Step '게임 빌드 (경고 0)' {
        $b = dotnet build game/DesktopRail.Game.csproj --nologo 2>&1 | Out-String
        $b
        if ($LASTEXITCODE -eq 0 -and $b -notmatch '\b[1-9]\d* Warning\(s\)|경고 [1-9]') { $global:LASTEXITCODE = 0 } else { $global:LASTEXITCODE = 1 }
    } | Out-Null
    $o = Invoke-Step '③ 실제 실행 시나리오 (Category=Godot)' { dotnet test DesktopRail.slnx --filter 'Category=Godot' --nologo }
    $results[$results.Count - 1] += "  " + (Get-TestSummary $o)
}
if ($Tier -eq 'all') {
    $o = Invoke-Step '게임 빌드 (경고 0)' {
        $b = dotnet build game/DesktopRail.Game.csproj --nologo 2>&1 | Out-String
        $b
        if ($LASTEXITCODE -eq 0 -and $b -notmatch '\b[1-9]\d* Warning\(s\)|경고 [1-9]') { $global:LASTEXITCODE = 0 } else { $global:LASTEXITCODE = 1 }
    }
    Invoke-Step 'KeyProbe --selftest' { dotnet run --project tools/KeyProbe -- --selftest } | Out-Null
    Invoke-Step '경제 시뮬레이터 = 기준 출력' {
        $sim = (& python -X utf8 tools/economy_sim.py | Out-String).Replace("`r`n", "`n")
        if (-not (Test-Path $baseline)) { "기준 출력 없음: -UpdateEconomyBaseline으로 만든다"; $global:LASTEXITCODE = 1; return }
        $expected = [System.IO.File]::ReadAllText($baseline).Replace("`r`n", "`n")
        if ($sim -eq $expected) { "같음"; $global:LASTEXITCODE = 0 }
        else { "다름: 의도한 수치 변경이면 GDD 4.4.11을 고친 뒤 -UpdateEconomyBaseline"; $global:LASTEXITCODE = 1 }
    } | Out-Null
}

Write-Log "===== 요약 ====="
foreach ($r in $results) { Write-Log $r; Write-Output $r }
Write-Output "로그: $log"
if ($failed) { exit 1 } else { exit 0 }
