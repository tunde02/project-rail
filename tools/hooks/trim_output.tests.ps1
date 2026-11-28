<#
trim_output.ps1 시험. 임시 폴더를 프로젝트 루트로 삼아 돌리므로 저장소의 .checks/는 건드리지 않는다.

  pwsh -NoProfile -File tools/hooks/trim_output.tests.ps1
#>
$ErrorActionPreference = 'Stop'
$hook = Join-Path $PSScriptRoot 'trim_output.ps1'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("trim-output-test-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory $tmp | Out-Null
$env:CLAUDE_PROJECT_DIR = $tmp
$failed = 0

function Invoke-Hook($command, $response) {
    $json = @{ tool_name = 'Bash'; cwd = $tmp; tool_input = @{ command = $command }; tool_response = $response } |
        ConvertTo-Json -Depth 5 -Compress
    $out = $json | pwsh -NoProfile -File $hook
    if (-not $out) { return $null }
    return ($out | ConvertFrom-Json -AsHashtable).hookSpecificOutput.updatedToolOutput
}
function Resp($stdout, $stderr = '') { @{ stdout = $stdout; stderr = $stderr; interrupted = $false; isImage = $false } }
function Check($name, [bool]$ok, $detail = '') {
    if ($ok) { Write-Host "OK   $name" } else { Write-Host "FAIL $name $detail"; $script:failed++ }
}
function Lines($n, $fmt = '줄 {0}') { (1..$n | ForEach-Object { $fmt -f $_ }) -join "`n" }

try {
    Check '짧은 출력은 그대로' ($null -eq (Invoke-Hook 'ls' (Resp "a`nb")))

    $r = Invoke-Hook 'dotnet test' (Resp (Lines 400))
    $n = ($r.stdout -split "`n").Count
    Check '400줄 → 발췌' ($n -lt 90 -and $r.stdout -match '줄 1\n' -and $r.stdout -match '줄 400$') "줄 수 $n"
    Check '나머지 필드 유지' ($r.ContainsKey('interrupted') -and $r.ContainsKey('isImage') -and $r.stderr -eq '')

    $r = Invoke-Hook 'cat min.json' (Resp ('x' * 20000))
    Check '한 줄 20000자 → 늘어나지 않음' ($r.stdout.Length -lt 1000) "길이 $($r.stdout.Length)"

    $r = Invoke-Hook 'cat wide' (Resp (Lines 50 ('{0} ' + ('y' * 350))))
    Check '50줄×350자 → 같은 줄을 두 번 싣지 않음' (([regex]::Matches($r.stdout, '(?m)^1 y')).Count -eq 1 -and $r.stdout.Length -le 15200) "길이 $($r.stdout.Length)"

    $r = Invoke-Hook 'cat wider' (Resp (Lines 70 ('{0} ' + ('y' * 600))))
    Check '긴 줄 70개 → 발췌도 15000자 상한' ($r.stdout.Length -le 15200) "길이 $($r.stdout.Length)"

    $r = Invoke-Hook 'build' (Resp ((Lines 100) + "`n경고: 한글 출력 – ✓`n" + (Lines 100)))
    Check '한글·기호 유지' ($r.stdout -match '한글 출력 – ✓')

    $r = Invoke-Hook 'godot' (Resp ((Lines 100) + "`nWARNING: 리소스 없음`n" + (Lines 100)))
    Check '중간의 WARNING: 줄 발췌' ($r.stdout -match '오류·경고로 보이는 줄 1개' -and $r.stdout -match 'WARNING: 리소스 없음')

    $r = Invoke-Hook 'x' (Resp 'ok' (Lines 300))
    Check 'stderr만 길 때 stdout 유지' ($r.stdout -eq 'ok' -and $r.stderr -match '출력 축약 훅')

    $r = Invoke-Hook 'x' (Resp (Lines 300) (Lines 300))
    Check 'stdout·stderr 둘 다 축약' ($r.stdout -match '출력 축약 훅' -and $r.stderr -match '출력 축약 훅')

    Check '끝의 # full-output → 건너뜀' ($null -eq (Invoke-Hook 'cat big # full-output' (Resp (Lines 400))))
    Check '검색어 속 # full-output → 축약' ($null -ne (Invoke-Hook 'git grep "# full-output" .' (Resp (Lines 400))))
    Check '실패 응답(문자열) → 그대로' ($null -eq (Invoke-Hook 'bad' 'Exit code 1'))

    $logDir = Join-Path $tmp '.checks/tool-output'
    1..60 | ForEach-Object { Set-Content (Join-Path $logDir ('20000101-000000-{0:000}-1-Bash.log' -f $_)) 'old' }
    $null = Invoke-Hook 'x' (Resp (Lines 400))
    $count = (Get-ChildItem $logDir -Filter '*.log').Count
    Check '로그 50개만 유지' ($count -eq 50) "남은 수 $count"

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = Invoke-Hook 'huge' (Resp (Lines 100000))
    $sw.Stop()
    Check "10만 줄 처리 $([int]$sw.Elapsed.TotalSeconds)초 (< 15초)" ($null -ne $r -and $sw.Elapsed.TotalSeconds -lt 15)
}
finally {
    Remove-Item -Recurse -Force $tmp
}
if ($failed) { Write-Host "실패 $($failed)건"; exit 1 }
Write-Host '모두 통과'
