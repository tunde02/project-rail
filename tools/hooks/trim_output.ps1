<#
Claude Code PostToolUse 훅: Bash·PowerShell 도구 출력이 길면 전체를 파일로 남기고 모델에는 발췌만 넘긴다.
모델 대화에 들어간 출력은 이후 모든 호출에서 다시 읽히므로, 원본은 파일에 두고 필요할 때 Read로 연다.

  발췌: 앞 15줄 + 오류·경고로 보이는 줄(최대 40줄) + 끝 60줄 + 전체 로그 경로. 줄마다 400자까지만 싣는다.
  기준: 한 스트림이 150줄 또는 15000자를 넘을 때
  저장: .checks/tool-output/<시각>-<PID>-<도구>.log (최근 50개만 남김)
  건너뛰기: 명령 끝에 공백을 두고 `# full-output` 주석을 붙이면 줄이지 않는다.

훅 자체가 실패하면 아무것도 출력하지 않고 끝내 원래 출력이 그대로 쓰이게 한다.
#>
$ErrorActionPreference = 'Stop'
$MaxLines = 150
$MaxChars = 15000
$HeadLines = 15
$TailLines = 60
$MaxErrorLines = 40
$MaxLineChars = 400
$KeepLogs = 50
$ErrorPattern = [regex]'(?i)\b(error|errors|fail|failed|failure|exception|fatal|panic|traceback)\b|\bwarning\b[:\s]|오류|실패|경고'

function Limit-Line([string]$line) {
    if ($line.Length -le $MaxLineChars) { return $line }
    return $line.Substring(0, $MaxLineChars) + " … (이 줄 $($line.Length)자 중 $MaxLineChars자만 표시)"
}

try {
    [Console]::InputEncoding = [Text.Encoding]::UTF8
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $payload = [Console]::In.ReadToEnd() | ConvertFrom-Json -AsHashtable
    $response = $payload.tool_response
    if ($response -isnot [hashtable]) { exit 0 }

    $command = [string]$payload.tool_input.command
    if ($command -match '(?m)(^|\s)#\s*full-output\s*$') { exit 0 }

    # 스트림마다 한 번만 줄로 나눠 판정과 발췌에 같이 쓴다.
    $split = @{}
    foreach ($name in 'stdout', 'stderr') {
        $text = $response[$name]
        if ($text -isnot [string]) { continue }
        $lines = $text.Split("`n")
        if ($text.Length -gt $MaxChars -or $lines.Length -gt $MaxLines) { $split[$name] = $lines }
    }
    if ($split.Count -eq 0) { exit 0 }

    $root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { $payload.cwd }
    $outDir = Join-Path $root '.checks/tool-output'
    New-Item -ItemType Directory -Force $outDir | Out-Null
    $log = Join-Path $outDir ('{0:yyyyMMdd-HHmmss-fff}-{1}-{2}.log' -f (Get-Date), $PID, $payload.tool_name)
    $full = "# command`n$command`n`n# stdout`n$($response.stdout)`n`n# stderr`n$($response.stderr)"
    [IO.File]::WriteAllText($log, $full, [Text.UTF8Encoding]::new($false))
    # 다른 훅이 동시에 지운 파일이 있어도 축약은 계속한다.
    try {
        Get-ChildItem $outDir -Filter '*.log' | Sort-Object Name -Descending | Select-Object -Skip $KeepLogs |
            Remove-Item -Force -ErrorAction SilentlyContinue
    }
    catch { }

    $relLog = [IO.Path]::GetRelativePath($root, $log) -replace '\\', '/'
    $updated = @{} + $response
    foreach ($name in $split.Keys) {
        $lines = $split[$name]
        $total = $lines.Length
        $parts = [Collections.Generic.List[string]]::new()
        $parts.Add("[출력 축약 훅] $name $($total)줄·$($response[$name].Length)자 중 일부만 보여 줍니다. 전체: $relLog (Read로 필요한 구간만 열 것. 다시 실행할 때 전체가 필요하면 명령 끝에 ' # full-output' 주석)")
        if ($total -le $HeadLines + $TailLines) {
            # 줄 수는 적고 줄이 긴 출력: 앞·끝을 나누면 같은 줄이 두 번 실리므로 전체를 한 번만 싣는다.
            $parts.Add("── 전체 $($total)줄(긴 줄은 잘림) ──")
            foreach ($line in $lines) { $parts.Add((Limit-Line $line.TrimEnd("`r"))) }
        }
        else {
            $parts.Add("── 앞 $($HeadLines)줄 ──")
            for ($i = 0; $i -lt $HeadLines; $i++) { $parts.Add((Limit-Line $lines[$i].TrimEnd("`r"))) }
            $errors = [Collections.Generic.List[string]]::new()
            for ($i = $HeadLines; $i -lt $total - $TailLines; $i++) {
                if ($ErrorPattern.IsMatch($lines[$i])) {
                    $errors.Add((Limit-Line $lines[$i].TrimEnd("`r")))
                    if ($errors.Count -ge $MaxErrorLines) { break }
                }
            }
            if ($errors.Count) {
                $parts.Add("── 중간의 오류·경고로 보이는 줄 $($errors.Count)개 ──")
                $parts.AddRange($errors)
            }
            $parts.Add("── 끝 $($TailLines)줄 ──")
            for ($i = $total - $TailLines; $i -lt $total; $i++) { $parts.Add((Limit-Line $lines[$i].TrimEnd("`r"))) }
        }
        $excerpt = $parts -join "`n"
        if ($excerpt.Length -gt $MaxChars) {
            $excerpt = $excerpt.Substring(0, $MaxChars) + "`n… (발췌도 $MaxChars자를 넘어 잘림. 전체: $relLog)"
        }
        $updated[$name] = $excerpt
    }

    @{
        hookSpecificOutput = @{
            hookEventName     = 'PostToolUse'
            updatedToolOutput = $updated
        }
    } | ConvertTo-Json -Depth 10 -Compress
}
catch {
    exit 0
}
