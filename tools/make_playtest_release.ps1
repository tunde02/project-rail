# 플레이 테스트용 Windows 빌드를 만든다. 사용: .\tools\make_playtest_release.ps1 [-SkipChecks]
# - 개발용 MCP 애드온·오토로드를 뺀 임시 사본(builds/_stage)에서 export하므로 작업 트리는 건드리지 않는다.
# - 결과: builds/playtest/(실행 폴더), builds/DesktopRail_playtest_<날짜>.zip
param([switch]$SkipChecks)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $SkipChecks) {
    & "$PSScriptRoot\run_checks.ps1" -Tier data
    & "$PSScriptRoot\run_checks.ps1" -Tier sim
    & "$PSScriptRoot\run_checks.ps1" -Tier godot
}

$godot = (Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_*" -Recurse -Filter 'Godot_v4.7.2-stable_mono_win64_console.exe' | Select-Object -First 1).FullName
$tpl = "$env:APPDATA\Godot\export_templates\4.7.2.stable.mono"
if (-not $godot) { throw 'Godot 4.7.2 mono를 찾을 수 없다.' }
if (-not (Test-Path "$tpl\windows_release_x86_64.exe")) { throw "export 템플릿이 없다: $tpl" }

$stage = Join-Path $root 'builds\_stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null
robocopy game "$stage\game" /E /XD .godot .mono bin obj "godot_mcp_editor" "godot_mcp_runtime" "auto_reload" /NFL /NDL /NJH /NJS | Out-Null
robocopy src "$stage\src" /E /XD bin obj /NFL /NDL /NJH /NJS | Out-Null
Get-ChildItem $root -File | Where-Object { $_.Name -match '^(Directory\..*|global\.json|nuget\.config)$' } | Copy-Item -Destination $stage

# 개발용 오토로드·플러그인 제거(사본에서만)
$pg = "$stage\game\project.godot"
$lines = Get-Content $pg | Where-Object { $_ -notmatch '^MCPRuntime=' }
$lines = $lines | ForEach-Object { if ($_ -match '^enabled=PackedStringArray') { 'enabled=PackedStringArray()' } else { $_ } }
[IO.File]::WriteAllLines($pg, [string[]]$lines, (New-Object Text.UTF8Encoding($false)))

$out = Join-Path $root 'builds\playtest'
$cfg = "$stage\game\export_presets.cfg"
[IO.File]::WriteAllText($cfg, ((Get-Content $cfg -Raw) -replace 'export_path="[^"]*"', ('export_path="' + ($out -replace '\\','/') + '/DesktopRail.exe"')), (New-Object Text.UTF8Encoding($false)))
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$env:UseSharedCompilation = 'false'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null

$log = Join-Path $root '.checks\playtest_export.log'
$p = Start-Process $godot -ArgumentList '--headless', '--path', "$stage\game", '--import' -PassThru -Wait -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"
$p = Start-Process $godot -ArgumentList '--headless', '--path', "$stage\game", '--export-release', 'PlaytestWindows' -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"
if (-not $p.WaitForExit(900000)) { $p.Kill() }
if (-not (Test-Path "$out\DesktopRail.pck") -or -not (Test-Path "$out\DesktopRail.exe")) { throw "export 실패. $log 확인" }
Get-Process dotnet -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -gt (Get-Date).AddMinutes(-20) } | Out-Null
dotnet build-server shutdown | Out-Null

Copy-Item "$tpl\windows_release_x86_64_console.exe" "$out\DesktopRail.console.exe" -Force
Copy-Item "$PSScriptRoot\playtest_pack\*" $out -Force

$zip = Join-Path $root ("builds\DesktopRail_playtest_{0}.zip" -f (Get-Date -Format 'yyyyMMdd'))
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip
"완료: $zip ($([int]((Get-Item $zip).Length/1MB))MB)"


