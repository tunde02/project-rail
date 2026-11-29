<#
.SYNOPSIS
    지정된 게임 PID(콘솔 래퍼인 경우 실제 게임 자식 PID 자동 추적)와 dwm.exe의 상주 비용
    (CPU 누적 차분, GPU Running Time 엔진별 차분, Dedicated VRAM)을
    시작·끝 2회 스냅샷으로 측정해 JSON으로 저장한다(docs/RESIZE_BENCH_PLAN.md 3-2절).
#>
param(
    [Parameter(Mandatory = $true)][int]$GodotPid,
    [int]$WarmupSeconds = 5,
    [int]$MeasureSeconds = 60,
    [Parameter(Mandatory = $true)][string]$OutJson
)

$ErrorActionPreference = 'SilentlyContinue'

function Resolve-TargetGodotPid {
    param([int]$RootPid)
    try {
        $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$RootPid" -ErrorAction Stop |
            Where-Object { $_.Name -like 'Godot*' })
        if ($children.Count -gt 0) {
            return [int]$children[0].ProcessId
        }
    } catch {}
    return $RootPid
}

function Get-ProcessCpuMs {
    param([int]$ProcessId)
    if ($ProcessId -le 0) { return $null }
    try {
        # 일반 권한에서도 dwm.exe 포함 누적 CPU 시간(100ns tick)을 읽을 수 있다.
        $p = Get-CimInstance Win32_Process -Filter "ProcessId=$ProcessId" -ErrorAction Stop
        if ($null -ne $p) {
            return ([double]$p.KernelModeTime + [double]$p.UserModeTime) / 10000.0
        }
    } catch {}
    return $null
}

function Get-GpuRunningTimeByEngine {
    param([int]$ProcessId)
    $result = @{}
    if ($ProcessId -le 0) { return $result }
    try {
        $samples = (Get-Counter "\GPU Engine(*pid_${ProcessId}_*)\Running Time" -ErrorAction Stop).CounterSamples
        foreach ($s in $samples) {
            $eng = 'other'
            if ($s.InstanceName -match 'engtype_([a-zA-Z0-9]+)$') {
                $eng = $Matches[1].ToLowerInvariant()
            }
            if (-not $result.ContainsKey($eng)) { $result[$eng] = 0.0 }
            # Windows GPU Engine Running Time: 100ns ticks -> ms (/ 10000.0)
            $result[$eng] += ([double]$s.RawValue) / 10000.0
        }
    } catch {}
    return $result
}

function Get-GpuMemoryMb {
    param([int]$ProcessId)
    $ded = $null
    $shared = $null
    if ($ProcessId -le 0) { return @{ dedicated_mb = $null; shared_mb = $null } }
    try {
        $samples = (Get-Counter "\GPU Process Memory(*pid_${ProcessId}_*)\Dedicated Usage" -ErrorAction Stop).CounterSamples
        $sum = 0.0
        foreach ($s in $samples) { $sum += [double]$s.CookedValue }
        $ded = [Math]::Round($sum / 1MB, 2)
    } catch {}
    try {
        $samples = (Get-Counter "\GPU Process Memory(*pid_${ProcessId}_*)\Shared Usage" -ErrorAction Stop).CounterSamples
        $sum = 0.0
        foreach ($s in $samples) { $sum += [double]$s.CookedValue }
        $shared = [Math]::Round($sum / 1MB, 2)
    } catch {}
    return @{ dedicated_mb = $ded; shared_mb = $shared }
}

function Capture-Snapshot {
    param([int]$AppPid, [int]$DwmPid)
    $now = [DateTimeOffset]::UtcNow
    $appProc = Get-Process -Id $AppPid -ErrorAction SilentlyContinue
    $appGpuMem = Get-GpuMemoryMb -ProcessId $AppPid
    return @{
        epoch_ms = $now.ToUnixTimeMilliseconds()
        app_alive = ($null -ne $appProc)
        app_cpu_ms = Get-ProcessCpuMs -ProcessId $AppPid
        app_ws_mb = if ($appProc) { [Math]::Round($appProc.WorkingSet64 / 1MB, 2) } else { $null }
        app_dedicated_vram_mb = $appGpuMem.dedicated_mb
        app_shared_vram_mb = $appGpuMem.shared_mb
        app_gpu_ms = Get-GpuRunningTimeByEngine -ProcessId $AppPid
        dwm_cpu_ms = Get-ProcessCpuMs -ProcessId $DwmPid
        dwm_gpu_ms = Get-GpuRunningTimeByEngine -ProcessId $DwmPid
    }
}

$dwmProcInit = Get-Process -Name dwm -ErrorAction SilentlyContinue | Select-Object -First 1
$dwmPid = if ($dwmProcInit) { $dwmProcInit.Id } else { 0 }

# 워밍업 대기 (콘솔 래퍼가 실제 게임 프로세스를 띄울 시간 포함)
$warmEnd = [DateTime]::UtcNow.AddSeconds($WarmupSeconds)
while ([DateTime]::UtcNow -lt $warmEnd) {
    if (-not (Get-Process -Id $GodotPid -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 250
}

$targetPid = Resolve-TargetGodotPid -RootPid $GodotPid
$t0 = Capture-Snapshot -AppPid $targetPid -DwmPid $dwmPid

# 본 측정 구간 대기
$measureEnd = [DateTime]::UtcNow.AddSeconds($MeasureSeconds)
while ([DateTime]::UtcNow -lt $measureEnd) {
    if (-not (Get-Process -Id $targetPid -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 250
}

$t1 = Capture-Snapshot -AppPid $targetPid -DwmPid $dwmPid

$elapsedSec = [Math]::Max(0.001, ($t1.epoch_ms - $t0.epoch_ms) / 1000.0)

function Diff-Rate($a, $b, $sec) {
    if ($null -eq $a -or $null -eq $b) { return $null }
    $d = $b - $a
    if ($d -lt 0) { return $null }
    return [Math]::Round($d / $sec, 3)
}

function Diff-EngineRates($map0, $map1, $sec) {
    $out = @{}
    $keys = @($map0.Keys) + @($map1.Keys) | Select-Object -Unique
    foreach ($k in $keys) {
        if ($map0.ContainsKey($k) -and $map1.ContainsKey($k)) {
            $d = $map1[$k] - $map0[$k]
            if ($d -ge 0) {
                $out[$k] = [Math]::Round($d / $sec, 3)
            }
        }
    }
    return $out
}

$appCpuRate = Diff-Rate $t0.app_cpu_ms $t1.app_cpu_ms $elapsedSec
$dwmCpuRate = Diff-Rate $t0.dwm_cpu_ms $t1.dwm_cpu_ms $elapsedSec
$totalCpuRate = if ($null -ne $appCpuRate -and $null -ne $dwmCpuRate) { [Math]::Round($appCpuRate + $dwmCpuRate, 3) } else { $null }

$summary = [ordered]@{
    wrapper_pid = $GodotPid
    target_pid = $targetPid
    dwm_pid = $dwmPid
    warmup_s = $WarmupSeconds
    elapsed_s = [Math]::Round($elapsedSec, 2)
    start_epoch_ms = $t0.epoch_ms
    end_epoch_ms = $t1.epoch_ms
    app_alive_at_end = $t1.app_alive
    app_cpu_ms_per_s = $appCpuRate
    dwm_cpu_ms_per_s = $dwmCpuRate
    total_cpu_ms_per_s = $totalCpuRate
    app_working_set_mb = $t1.app_ws_mb
    app_dedicated_vram_mb = $t1.app_dedicated_vram_mb
    app_shared_vram_mb = $t1.app_shared_vram_mb
    app_gpu_ms_per_s = Diff-EngineRates $t0.app_gpu_ms $t1.app_gpu_ms $elapsedSec
    dwm_gpu_ms_per_s = Diff-EngineRates $t0.dwm_gpu_ms $t1.dwm_gpu_ms $elapsedSec
}

$outDir = Split-Path -Parent $OutJson
if ($outDir -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -Path $OutJson -Encoding UTF8
