<#
.SYNOPSIS
    뷰 전환 렌더링 방식 정량 비교 벤치마크 일괄 실행기 + 보고서 생성기(docs/RESIZE_BENCH_PLAN.md).
    기본 실행: .\tools\bench_resize.ps1
    빠른 검증: .\tools\bench_resize.ps1 -Quick
#>
param(
    [string[]]$Modes = @('default', 'dwm-sync', 'fixed-canvas'),
    [string[]]$Tracks = @('flicker', 'idle-bar', 'idle-expanded', 'cycle-perf'),
    [int]$FlickerSeconds = 405,
    [int]$IdleSeconds = 72,
    [int]$CyclePerfSeconds = 65,
    [int]$WarmupSeconds = 5,
    [int]$Runs = 1,
    [switch]$Quick,
    [switch]$NoBackdrop
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$GameDir = Join-Path $RepoRoot 'game'
$SysmonScript = Join-Path $PSScriptRoot 'perf_sysmon.ps1'

if ($Quick) {
    $FlickerSeconds = 25
    $IdleSeconds = 22
    $CyclePerfSeconds = 15
    $WarmupSeconds = 3
}

# Godot 콘솔 실행 파일 탐색 (run.cmd와 동일 경로)
$GodotExe = Get-ChildItem -Path (Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages') -Directory -Filter 'GodotEngine.GodotEngine.Mono_*' -ErrorAction SilentlyContinue |
    ForEach-Object { Join-Path $_.FullName 'Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' } |
    Where-Object { Test-Path $_ } |
    Select-Object -First 1

if (-not $GodotExe) {
    throw "Godot 4.7.2 .NET 콘솔 실행 파일을 찾을 수 없습니다."
}

$ModeDisplay = @{
    'default'      = '기본 리사이즈'
    'dwm-sync'     = '합성 동기화 리사이즈'
    'b2-force'     = '즉시 그리기 리사이즈(b2-force)'
    'b2'           = '단일 호출 리사이즈(b2)'
    'fixed-canvas' = '고정 크기 투명 창'
    'ulw'          = '비트맵 원자 교체(ULW)'
}

function Get-ModeLabel([string]$m) {
    if ($ModeDisplay.ContainsKey($m)) { return ('{0} (`{1}`)' -f $ModeDisplay[$m], $m) }
    return $m
}

function Get-EnvironmentMeta {
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
    $cpu = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
    $gpus = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | ForEach-Object {
        [ordered]@{
            name = $_.Name
            resolution = "$($_.CurrentHorizontalResolution)x$($_.CurrentVerticalResolution)"
            refresh_hz = $_.CurrentRefreshRate
        }
    })
    $gitHash = (git -C $RepoRoot rev-parse --short HEAD 2>$null)
    $dpi = $null
    try {
        $reg = Get-ItemProperty -Path 'HKCU:\Control Panel\Desktop\WindowMetrics' -Name AppliedDPI -ErrorAction Stop
        $dpi = [int]$reg.AppliedDPI
    } catch {}
    return [ordered]@{
        timestamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
        git_commit = if ($gitHash) { $gitHash.Trim() } else { 'unknown' }
        os = if ($os) { "$($os.Caption) ($($os.Version))" } else { 'unknown' }
        cpu = if ($cpu) { $cpu.Name.Trim() } else { 'unknown' }
        gpus = $gpus
        applied_dpi = $dpi
        dpi_percent = if ($dpi) { [Math]::Round($dpi * 100.0 / 96.0) } else { $null }
        modes = $Modes
        tracks = $Tracks
        runs = $Runs
        quick = [bool]$Quick
        flicker_seconds = $FlickerSeconds
        idle_seconds = $IdleSeconds
        cycle_perf_seconds = $CyclePerfSeconds
        warmup_seconds = $WarmupSeconds
        backdrop_enabled = (-not $NoBackdrop)
        motion = 'stopped'
    }
}

function Start-WhiteBackdrop {
    $code = @"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
`$f = New-Object System.Windows.Forms.Form
`$f.FormBorderStyle = 'None'
`$f.BackColor = [System.Drawing.Color]::White
`$f.WindowState = 'Maximized'
`$f.TopMost = `$false
`$f.ShowInTaskbar = `$false
`$f.Text = 'DesktopRail Bench Backdrop'
[System.Windows.Forms.Application]::Run(`$f)
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
    $p = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-WindowStyle', 'Hidden', '-EncodedCommand', $encoded) -PassThru
    Start-Sleep -Milliseconds 700
    return $p
}

function Stop-Backdrop($proc) {
    if ($proc -and -not $proc.HasExited) {
        try { $proc.Kill() } catch {}
    }
}

function Get-Median([double[]]$vals) {
    $clean = @($vals | Where-Object { $null -ne $_ -and -not [double]::IsNaN($_) } | Sort-Object)
    if ($clean.Count -eq 0) { return $null }
    $mid = [int]($clean.Count / 2)
    if ($clean.Count % 2 -eq 1) { return $clean[$mid] }
    return ($clean[$mid - 1] + $clean[$mid]) / 2.0
}

function Get-Percentile([double[]]$vals, [double]$p) {
    $clean = @($vals | Where-Object { $null -ne $_ -and -not [double]::IsNaN($_) } | Sort-Object)
    if ($clean.Count -eq 0) { return $null }
    $idx = [Math]::Ceiling(($p / 100.0) * $clean.Count) - 1
    $idx = [Math]::Max(0, [Math]::Min($clean.Count - 1, $idx))
    return $clean[$idx]
}

function Get-WilsonCI([int]$k, [int]$n) {
    if ($n -le 0) { return @{ low = 0.0; high = 0.0 } }
    $z = 1.959964
    $phat = $k / [double]$n
    $denom = 1.0 + ($z * $z) / $n
    $center = ($phat + ($z * $z) / (2.0 * $n)) / $denom
    $half = ($z * [Math]::Sqrt(($phat * (1.0 - $phat) + ($z * $z) / (4.0 * $n)) / $n)) / $denom
    return @{
        low = [Math]::Max(0.0, ($center - $half) * 100.0)
        high = [Math]::Min(100.0, ($center + $half) * 100.0)
    }
}

function Parse-SummaryFile([string]$path) {
    $map = @{}
    if (-not (Test-Path $path)) { return $map }
    foreach ($line in Get-Content $path) {
        if ($line -match '^label=') {
            foreach ($tok in ($line -split '\s+')) {
                if ($tok -match '^([^=]+)=(.+)$') { $map[$Matches[1]] = $Matches[2] }
            }
        } elseif ($line -match '^([a-z0-9_]+):\s*(.+)$') {
            $sec = $Matches[1]
            $rest = $Matches[2]
            $sub = @{}
            foreach ($tok in ($rest -split '\s+')) {
                if ($tok -match '^([^=]+)=(.+)$') { $sub[$Matches[1]] = $Matches[2] }
            }
            $map[$sec] = $sub
        }
    }
    return $map
}

function Read-FramesAfterWarmup([string]$csvPath, [double]$warmupSec) {
    if (-not (Test-Path $csvPath)) { return $null }
    $rows = Import-Csv $csvPath | Where-Object { [double]$_.t_s -ge $warmupSec }
    if (-not $rows -or $rows.Count -eq 0) { return $null }
    $proc = @($rows | ForEach-Object { [double]$_.process_ms })
    $rgpu = @($rows | ForEach-Object { [double]$_.render_gpu_ms })
    $pres = @($rows | ForEach-Object { if ($_.present_ms) { [double]$_.present_ms } else { 0.0 } })
    $procPlusPres = for ($i = 0; $i -lt $proc.Count; $i++) { $proc[$i] + $pres[$i] }
    return @{
        count = $rows.Count
        process_mean = ($proc | Measure-Object -Average).Average
        render_gpu_mean = ($rgpu | Measure-Object -Average).Average
        present_mean = ($pres | Measure-Object -Average).Average
        frame_work_mean = ($procPlusPres | Measure-Object -Average).Average
    }
}

function Read-TransitionsStats([string]$csvPath, [double]$warmupSec) {
    if (-not (Test-Path $csvPath)) { return $null }
    $rows = Import-Csv $csvPath | Where-Object { [double]$_.t_s -ge $warmupSec -and $_.from -ne '' }
    if (-not $rows -or $rows.Count -eq 0) { return $null }
    $apply = @($rows | ForEach-Object { [double]$_.apply_ms })
    $posts = @()
    foreach ($r in $rows) {
        foreach ($col in @('post1_ms', 'post2_ms', 'post3_ms')) {
            if ($r.$col -and $r.$col.Trim() -ne '') { $posts += [double]$r.$col }
        }
    }
    return @{
        apply_p95 = Get-Percentile $apply 95
        apply_max = Get-Percentile $apply 100
        post_p95 = Get-Percentile $posts 95
        post_max = Get-Percentile $posts 100
    }
}

# 벤치마크 실행 중 Windows 모니터 절전(화면 꺼짐)·시스템 절전 방지
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class BenchPowerGuard {
    public const uint ES_CONTINUOUS = 0x80000000;
    public const uint ES_SYSTEM_REQUIRED = 0x00000001;
    public const uint ES_DISPLAY_REQUIRED = 0x00000002;
    [DllImport("kernel32.dll")]
    public static extern uint SetThreadExecutionState(uint esFlags);
}
"@ -ErrorAction SilentlyContinue | Out-Null

$Stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$BenchRoot = Join-Path $RepoRoot ".checks\bench\$Stamp"
New-Item -ItemType Directory -Path $BenchRoot -Force | Out-Null

$meta = Get-EnvironmentMeta
$meta | ConvertTo-Json -Depth 5 | Set-Content -Path (Join-Path $BenchRoot 'meta.json') -Encoding UTF8

Write-Host "=== DesktopRail 벤치마크 시작: $BenchRoot ===" -ForegroundColor Cyan
Write-Host "모드: $($Modes -join ', ') | 트랙: $($Tracks -join ', ') | 반복: $Runs (모니터 절전 자동 방지 ON)"

$RunWarnings = New-Object System.Collections.Generic.List[string]

[void][BenchPowerGuard]::SetThreadExecutionState([BenchPowerGuard]::ES_CONTINUOUS -bor [BenchPowerGuard]::ES_SYSTEM_REQUIRED -bor [BenchPowerGuard]::ES_DISPLAY_REQUIRED)
try {
for ($runIdx = 1; $runIdx -le $Runs; $runIdx++) {
    foreach ($mode in $Modes) {
        foreach ($track in $Tracks) {
            $runDir = Join-Path $BenchRoot "run${runIdx}\${mode}"
            New-Item -ItemType Directory -Path $runDir -Force | Out-Null
            $label = "${mode}_${track}"
            $logOut = Join-Path $runDir "${label}.stdout.log"
            $logErr = Join-Path $runDir "${label}.stderr.log"

            $godotArgs = @(
                '--path', $GameDir, '--',
                '--dev-perf',
                "--dev-resize=$mode",
                "--dev-perf-out=$runDir",
                "--dev-perf-label=$label",
                '--dev-motion=stopped',
                '--no-save'
            )

            $useSysmon = $false
            $useBackdrop = $false
            $duration = $IdleSeconds

            switch ($track) {
                'flicker' {
                    $duration = $FlickerSeconds
                    $godotArgs += @('--dev-window-mode=cycle', '--dev-cycle-seconds=2', '--dev-flicker-probe', '--dev-probe-region=full', '--dev-anim=off', "--dev-perf-seconds=$duration")
                    $useBackdrop = (-not $NoBackdrop)
                }
                'idle-bar' {
                    $duration = $IdleSeconds
                    $godotArgs += @("--dev-perf-seconds=$duration")
                    $useSysmon = $true
                }
                'idle-expanded' {
                    $duration = $IdleSeconds
                    $godotArgs += @('--dev-start-view=expanded', "--dev-perf-seconds=$duration")
                    $useSysmon = $true
                }
                'cycle-perf' {
                    $duration = $CyclePerfSeconds
                    $godotArgs += @('--dev-window-mode=cycle', '--dev-cycle-seconds=2', "--dev-perf-seconds=$duration")
                }
                default {
                    throw "알 수 없는 트랙: $track"
                }
            }

            Write-Host "[run $runIdx/$Runs] $mode / $track (${duration}s)..." -ForegroundColor Yellow

            $backdropProc = $null
            if ($useBackdrop) {
                $backdropProc = Start-WhiteBackdrop
            }

            $sysmonProc = $null
            try {
                $godotProc = Start-Process -FilePath $GodotExe -ArgumentList $godotArgs -RedirectStandardOutput $logOut -RedirectStandardError $logErr -PassThru
                # PowerShell 5.1에서는 Handle을 미리 참조해야 WaitForExit 이후 ExitCode가 채워진다.
                $null = $godotProc.Handle
                if ($useSysmon) {
                    $sysJson = Join-Path $runDir "${label}_sysmon.json"
                    # PowerShell 기동·t0 스냅샷 소요(~3~4초)를 감안해 게임 종료 7초 전에 t1 스냅샷을 찍는다.
                    $measureSec = [Math]::Max(5, $duration - $WarmupSeconds - 7)
                    $sysmonProc = Start-Process -FilePath 'powershell.exe' -ArgumentList @(
                        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $SysmonScript,
                        '-GodotPid', $godotProc.Id,
                        '-WarmupSeconds', $WarmupSeconds,
                        '-MeasureSeconds', $measureSec,
                        '-OutJson', $sysJson
                    ) -WindowStyle Hidden -PassThru
                }

                $timeoutMs = ($duration + 30) * 1000
                if (-not $godotProc.WaitForExit($timeoutMs)) {
                    $RunWarnings.Add("[run$runIdx/$mode/$track] 타임아웃으로 강제 종료")
                    try { $godotProc.Kill() } catch {}
                }
                if ($sysmonProc -and -not $sysmonProc.HasExited) {
                    $sysmonProc.WaitForExit(10000) | Out-Null
                }

                if ($godotProc.ExitCode -ne 0) {
                    $RunWarnings.Add("[run$runIdx/$mode/$track] 비정상 종료 코드: $($godotProc.ExitCode)")
                }
                $stdoutText = if (Test-Path $logOut) { Get-Content $logOut -Raw } else { '' }
                if ($stdoutText -notmatch "resize=$([regex]::Escape($mode))\b") {
                    $RunWarnings.Add("[run$runIdx/$mode/$track] 시작 로그에 'resize=$mode' 확인 실패")
                }
            } finally {
                Stop-Backdrop $backdropProc
            }

            Start-Sleep -Seconds 3
        }
    }
}
} finally {
    [void][BenchPowerGuard]::SetThreadExecutionState([BenchPowerGuard]::ES_CONTINUOUS)
}

# === 보고서 집계 (report.md) ===
function Fmt($val, [string]$fmt = '0.00') {
    if ($null -eq $val) { return '-' }
    return ([double]$val).ToString($fmt, [Globalization.CultureInfo]::InvariantCulture)
}

$md = New-Object System.Collections.Generic.List[string]
$md.Add("# 뷰 전환 렌더링 방식 정량 비교 보고서")
$md.Add("")
$md.Add("- 실행 시각: $($meta.timestamp)")
$md.Add("- Git 커밋: ``$($meta.git_commit)``")
$md.Add("- 환경: $($meta.os) / $($meta.cpu)")
$gpuDesc = ($meta.gpus | Where-Object { $_.resolution -ne 'x' } | ForEach-Object { "$($_.name) ($($_.resolution) @ $($_.refresh_hz)Hz)" }) -join ', '
$md.Add("- 디스플레이·GPU: $gpuDesc / DPI $($meta.dpi_percent)%")
$md.Add("- 조건: 정차 고정(``--dev-motion=stopped --no-save``), 반복 ${Runs}회, 워밍업 ${WarmupSeconds}초 제외, 고대비 단색 배경=$(if ($meta.backdrop_enabled) { 'ON' } else { 'OFF' })")
$md.Add("")

# 1. 평상시 상주 비용 (Track B-1: idle-bar, idle-expanded)
$md.Add("## 1. 평상시 상주 비용 (방치형 최우선 지표)")
$md.Add("")
$md.Add("| 방식 | 상태 | 총 CPU (ms/s) | 앱 CPU (ms/s) | dwm CPU (ms/s) | 앱 render_gpu (ms) | 앱 GPU 3D (ms/s) | dwm GPU 3D (ms/s) | Dedicated VRAM (MB) | 프레임 처리 (ms) |")
$md.Add("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|")

foreach ($mode in $Modes) {
    foreach ($subTrack in @('idle-bar', 'idle-expanded')) {
        if ($Tracks -notcontains $subTrack) { continue }
        $stateLabel = if ($subTrack -eq 'idle-bar') { '일반 바' } else { '확장 뷰' }
        $totCpu = @(); $appCpu = @(); $dwmCpu = @(); $vram = @(); $appGpu3d = @(); $dwmGpu3d = @(); $rgpu = @(); $fwork = @()
        for ($r = 1; $r -le $Runs; $r++) {
            $dir = Join-Path $BenchRoot "run${r}\${mode}"
            $lbl = "${mode}_${subTrack}"
            $sysPath = Join-Path $dir "${lbl}_sysmon.json"
            if (Test-Path $sysPath) {
                $sys = Get-Content $sysPath -Raw | ConvertFrom-Json
                if (-not $sys.app_alive_at_end) { $RunWarnings.Add("[run$r/$mode/$subTrack] sysmon 종료 시 앱이 이미 종료됨") }
                if ($null -ne $sys.total_cpu_ms_per_s) { $totCpu += [double]$sys.total_cpu_ms_per_s }
                if ($null -ne $sys.app_cpu_ms_per_s) { $appCpu += [double]$sys.app_cpu_ms_per_s }
                if ($null -ne $sys.dwm_cpu_ms_per_s) { $dwmCpu += [double]$sys.dwm_cpu_ms_per_s }
                if ($null -ne $sys.app_dedicated_vram_mb) { $vram += [double]$sys.app_dedicated_vram_mb }
                if ($sys.app_gpu_ms_per_s -and $null -ne $sys.app_gpu_ms_per_s.'3d') { $appGpu3d += [double]$sys.app_gpu_ms_per_s.'3d' }
                if ($sys.dwm_gpu_ms_per_s -and $null -ne $sys.dwm_gpu_ms_per_s.'3d') { $dwmGpu3d += [double]$sys.dwm_gpu_ms_per_s.'3d' }
            }
            $fstat = Read-FramesAfterWarmup (Join-Path $dir "${lbl}_frames.csv") $WarmupSeconds
            if ($fstat) {
                $rgpu += $fstat.render_gpu_mean
                $fwork += $fstat.frame_work_mean
            }
        }
        $md.Add("| $(Get-ModeLabel $mode) | $stateLabel | $(Fmt (Get-Median $totCpu)) | $(Fmt (Get-Median $appCpu)) | $(Fmt (Get-Median $dwmCpu)) | $(Fmt (Get-Median $rgpu)) | $(Fmt (Get-Median $appGpu3d)) | $(Fmt (Get-Median $dwmGpu3d)) | $(Fmt (Get-Median $vram) '0.0') | $(Fmt (Get-Median $fwork)) |")
    }
}
$md.Add("")

# 2. 전환 시 시각적 안정성 (Track A: flicker)
if ($Tracks -contains 'flicker') {
    $md.Add("## 2. 뷰 전환 시 시각적 안정성 (전체 창 섬광률, 반복 합산)")
    $md.Add("")
    $md.Add("| 방식 | 논리 높이 변경 (발생/전체) | 섬광률 (Wilson 95% CI) | 커짐(grow) | 줄어듦(shrink) | 최대 탐침 간격 (ms) | >16.7ms 전환 수 |")
    $md.Add("|---|---:|---:|---:|---:|---:|---:|")
    foreach ($mode in $Modes) {
        $gProbed = 0; $gFlash = 0; $sProbed = 0; $sFlash = 0; $maxGap = 0.0; $overGap = 0
        for ($r = 1; $r -le $Runs; $r++) {
            $dir = Join-Path $BenchRoot "run${r}\${mode}"
            $sum = Parse-SummaryFile (Join-Path $dir "${mode}_flicker_summary.txt")
            if ($sum.ContainsKey('resizes') -and $sum.ContainsKey('logical_resizes') -and $mode -in @('default','dwm-sync','b2','b2-force','b2-nocopy')) {
                if ([int]$sum['resizes'] -ne [int]$sum['logical_resizes']) {
                    $RunWarnings.Add("[run$r/$mode/flicker] 기존 모드에서 resizes($($sum['resizes'])) != logical_resizes($($sum['logical_resizes']))")
                }
            }
            if ($sum.ContainsKey('flicker_logical_grow')) {
                $gProbed += [int]$sum['flicker_logical_grow']['probed']
                $gFlash += [int]$sum['flicker_logical_grow']['with_flash']
            }
            if ($sum.ContainsKey('flicker_logical_shrink')) {
                $sProbed += [int]$sum['flicker_logical_shrink']['probed']
                $sFlash += [int]$sum['flicker_logical_shrink']['with_flash']
            }
            if ($sum.ContainsKey('flicker_probe_gap')) {
                $g = [double]$sum['flicker_probe_gap']['max_ms']
                if ($g -gt $maxGap) { $maxGap = $g }
                $overGap += [int]$sum['flicker_probe_gap']['over_16_7ms_transitions']
            }
            $flCsv = Join-Path $dir "${mode}_flicker_flicker.csv"
            if (Test-Path $flCsv) {
                $badSamples = @(Import-Csv $flCsv | Where-Object { [int]$_.samples -lt 10 }).Count
                if ($badSamples -gt 0) {
                    $RunWarnings.Add("[run$r/$mode/flicker] 탐침 샘플 부족(<10) 전환 ${badSamples}건 감지 (모니터 절전/잠금 의심)")
                }
            }
        }
        $totP = $gProbed + $sProbed
        $totF = $gFlash + $sFlash
        $pct = if ($totP -gt 0) { ($totF * 100.0) / $totP } else { 0.0 }
        $ci = Get-WilsonCI $totF $totP
        $rateStr = "$(Fmt $pct '0.0')% ($(Fmt $ci.low '0.0')~$(Fmt $ci.high '0.0')%)"
        $md.Add("| $(Get-ModeLabel $mode) | $totF / $totP | $rateStr | $gFlash / $gProbed | $sFlash / $sProbed | $(Fmt $maxGap '0.0') | $overGap |")
    }
    $md.Add("")
}

# 3. 전환 순간 반응성 (Track B-2: cycle-perf)
if ($Tracks -contains 'cycle-perf') {
    $md.Add("## 3. 전환 순간 반응성 (탐침 OFF, 스파이크 비용)")
    $md.Add("")
    $md.Add("| 방식 | apply_ms p95 | apply_ms max | 전환 직후 3프레임 p95 (ms) | 전환 직후 3프레임 max (ms) |")
    $md.Add("|---|---:|---:|---:|---:|")
    foreach ($mode in $Modes) {
        $ap95 = @(); $amax = @(); $pp95 = @(); $pmax = @()
        for ($r = 1; $r -le $Runs; $r++) {
            $dir = Join-Path $BenchRoot "run${r}\${mode}"
            $tstat = Read-TransitionsStats (Join-Path $dir "${mode}_cycle-perf_transitions.csv") $WarmupSeconds
            if ($tstat) {
                if ($null -ne $tstat.apply_p95) { $ap95 += $tstat.apply_p95 }
                if ($null -ne $tstat.apply_max) { $amax += $tstat.apply_max }
                if ($null -ne $tstat.post_p95) { $pp95 += $tstat.post_p95 }
                if ($null -ne $tstat.post_max) { $pmax += $tstat.post_max }
            }
        }
        $md.Add("| $(Get-ModeLabel $mode) | $(Fmt (Get-Median $ap95)) | $(Fmt (Get-Median $amax)) | $(Fmt (Get-Median $pp95)) | $(Fmt (Get-Median $pmax)) |")
    }
    $md.Add("")
}

# 4. 경고 및 검증 항목
$md.Add("## 4. 자동 검증 경고")
$md.Add("")
if ($RunWarnings.Count -eq 0) {
    $md.Add("- 없음 (모든 모드·트랙 정상 종료 및 일관성 검증 통과)")
} else {
    foreach ($w in $RunWarnings) { $md.Add("- $w") }
}

$ReportPath = Join-Path $BenchRoot 'report.md'
$md -join "`n" | Set-Content -Path $ReportPath -Encoding UTF8
Write-Host "=== 완료! 보고서: $ReportPath ===" -ForegroundColor Green
