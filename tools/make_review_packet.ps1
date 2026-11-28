<#
교차 검토 묶음 만들기. 검토자가 저장소를 뒤지지 않고 이 파일 하나로 검토를 시작하게 한다(docs/procedures/ai-handoff.md B절).
Claude·Gemini 검토 공통. 결과는 .checks/에 남는다(커밋되지 않음).

  .\tools\make_review_packet.ps1                                   # main...HEAD
  .\tools\make_review_packet.ps1 -Range 1e425ad..HEAD
  .\tools\make_review_packet.ps1 -WorkingTree                       # 커밋 전 변경(추적 중 파일 + 새 파일)
  .\tools\make_review_packet.ps1 -Docs 'docs/PHASE3E_TECH.md#4. 무작위 버프','AGENTS.md#Git' -Files src/DesktopRail.Core/TrainSimulation.cs

  -Docs   '<경로>' 는 문서 전체, '<경로>#<제목 일부>' 는 그 제목의 절만 싣는다.
  -Files  diff에 없지만 검토자가 읽어도 되는 파일(읽기 허용 목록에만 들어간다).
  -Paths  diff를 이 경로로 좁힌다.

이미지·Godot 메타 파일(.png .import .uid 등)은 diff에서 뺀다.
#>
param(
    [string]$Range = 'main...HEAD',
    [switch]$WorkingTree,
    [string[]]$Docs = @(),
    [string[]]$Files = @(),
    [string[]]$Paths = @(),
    [string]$Out
)

$ErrorActionPreference = 'Stop'
# pwsh -File로 부르면 배열이 'a,b' 한 문자열로 들어온다. 쉼표 뒤가 파일 경로처럼 보일 때만 나눈다.
$Docs = @($Docs | ForEach-Object { $_ -split ',(?=\s*[\w./-]+\.\w+(?:#|$))' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Files = @($Files | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Paths = @($Paths | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$exclude = @(':(exclude)*.png', ':(exclude)*.jpg', ':(exclude)*.webp', ':(exclude)*.wav', ':(exclude)*.ogg', ':(exclude)*.import', ':(exclude)*.uid', ':(exclude)*.ttf')
$spec = @('--') + $(if ($Paths) { $Paths } else { @('.') }) + $exclude

function Get-Section([string]$path, [string]$title) {
    $lines = Get-Content $path -Encoding utf8
    $start = -1; $level = 0
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^(#+)\s+(.*)$' -and $Matches[2].Contains($title)) { $start = $i; $level = $Matches[1].Length; break }
    }
    if ($start -lt 0) { return "(제목 '$title'을 찾지 못함)" }
    $end = $lines.Count
    for ($i = $start + 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^(#+)\s' -and $Matches[1].Length -le $level) { $end = $i; break }
    }
    return ($lines[$start..($end - 1)] -join "`n")
}

if ($WorkingTree) {
    $label = '커밋 전 변경(작업 트리)'
    $commits = '(커밋 전)'
    $stat = (git diff HEAD --stat @spec) -join "`n"
    $diff = (git diff HEAD @spec) -join "`n"
    $untracked = @(git ls-files --others --exclude-standard @spec)
    $changed = @(git diff HEAD --name-only @spec) + $untracked
    foreach ($f in $untracked) {
        $diff += "`n`n# 새 파일: $f`n" + ((Get-Content $f -Raw -Encoding utf8) ?? '')
    }
}
else {
    $label = $Range
    $commits = (git log --oneline --no-merges $Range) -join "`n"
    $stat = (git diff --stat $Range @spec) -join "`n"
    $diff = (git diff $Range @spec) -join "`n"
    $changed = @(git diff --name-only $Range @spec)
}

$docPaths = $Docs | ForEach-Object { ($_ -split '#', 2)[0] }
$allowed = @($changed + $docPaths + $Files | Where-Object { $_ } | Sort-Object -Unique)

$sb = [Text.StringBuilder]::new()
[void]$sb.AppendLine("# 검토 묶음: $label")
[void]$sb.AppendLine("만든 시각: $(Get-Date -Format 'yyyy-MM-dd HH:mm'), 브랜치: $(git branch --show-current), HEAD: $(git rev-parse --short HEAD)")
[void]$sb.AppendLine()
[void]$sb.AppendLine('## 읽어도 되는 파일')
[void]$sb.AppendLine('이 목록 밖 파일은 근거가 꼭 필요할 때만 읽고, 읽은 파일은 보고서 끝에 적는다.')
$allowed | ForEach-Object { [void]$sb.AppendLine("- $_") }
[void]$sb.AppendLine()
[void]$sb.AppendLine('## 커밋'); [void]$sb.AppendLine('```'); [void]$sb.AppendLine($commits); [void]$sb.AppendLine('```')
[void]$sb.AppendLine('## 변경 통계'); [void]$sb.AppendLine('```'); [void]$sb.AppendLine($stat); [void]$sb.AppendLine('```')
foreach ($d in $Docs) {
    $parts = $d -split '#', 2
    $body = if ($parts.Count -eq 2) { Get-Section $parts[0] $parts[1] } else { Get-Content $parts[0] -Raw -Encoding utf8 }
    [void]$sb.AppendLine("## 문서: $d"); [void]$sb.AppendLine($body); [void]$sb.AppendLine()
}
[void]$sb.AppendLine('## diff'); [void]$sb.AppendLine('```diff'); [void]$sb.AppendLine($diff); [void]$sb.AppendLine('```')

if (-not $Out) {
    $outDir = Join-Path $root '.checks'
    New-Item -ItemType Directory -Force $outDir | Out-Null
    $Out = Join-Path $outDir ('review-packet-{0:yyyyMMdd-HHmmss}.md' -f (Get-Date))
}
[IO.File]::WriteAllText($Out, $sb.ToString(), [Text.UTF8Encoding]::new($false))
$rel = [IO.Path]::GetRelativePath($root, $Out) -replace '\\', '/'
"검토 묶음: $rel ($([math]::Round($sb.Length / 1000))K자, 파일 $($allowed.Count)개, diff $($diff.Length)자)"
