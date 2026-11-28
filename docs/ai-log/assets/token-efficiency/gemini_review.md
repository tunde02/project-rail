# 토큰 측정·절감 구조 교차 검토 보고서

- 검토 대상: `docs/TOKEN_EFFICIENCY_PLAN.md`, `tools/hooks/trim_output.ps1`, `.claude/settings.json`, `AGENTS.md`(32줄), `docs/ai-log/assets/token-efficiency/`(`scripts/`, `stats_output.txt`), `docs/procedures/ai-handoff.md`, `.claude/skills/*/SKILL.md`
- 검토 기준일: 2026-11-29 (읽기 전용 검토)

---

## 지적 목록

### #1
- **심각도**: 높음
- **위치**: `tools/hooks/trim_output.ps1:33, 48-61`
- **근거**:
  - 33줄: `$text.Length -gt $MaxChars -or ($text -split "`n").Count -gt $MaxLines`
  - 50~51줄: `$head = $lines | Select-Object -First $HeadLines` / `$tail = $lines | Select-Object -Last $TailLines` (줄당 길이 제한 없음, `$head`·`$tail` 겹침 제거 없음)
- **문제**: 한 줄이 15,000자를 넘는 출력(minify된 JSON, 긴 스택/로그, 잘못 출력된 바이너리)이나 75줄(`$HeadLines + $TailLines`) 이하이면서 15,000자를 넘는 출력이 들어오면 훅이 작동하지만, `$head`와 `$tail`에 **같은 줄이 중복 포함**되어 출력이 줄기는커녕 **최대 2배로 팽창**해 모델에 반환된다.
- **제안**:
  1. `$total -le $HeadLines + $TailLines`일 때는 `$head`/`$tail`을 나누지 않고 전체 줄 목록을 1회만 사용한다.
  2. 발췌에 포함되는 각 줄에 줄당 문자 수 상한(예: 400자 초과 시 `... (총 N자, 생략)`)을 적용한다.
  3. 최종 조합된 발췌 문자열 길이가 `$MaxChars`를 넘지 않도록 마지막 안전 캡을 둔다.

### #2
- **심각도**: 높음
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:40-60`, `docs/HANDOFF.md:6-9`
- **근거**:
  - `docs/HANDOFF.md:6-8`: 2026-11-27부터 주 에이전트가 Claude에서 **Gemini(Antigravity)**로 전환되었으며, `.claude/skills/`는 Claude용 껍데기다.
  - `docs/TOKEN_EFFICIENCY_PLAN.md:29`: B 시기 이미 Claude:Gemini 비중이 51:49이며 앞으로 주 구현 비중은 Gemini가 더 커진다.
  - `docs/TOKEN_EFFICIENCY_PLAN.md:40-60`: ①(`PostToolUse`), ②(`PreToolUse`), ③(`SubagentStop`), ④(호출 수 카운터)의 자동 강제 장치가 전부 Claude Code 전용 훅에 의존한다.
- **문제**: 현재 프로젝트의 주 에이전트 환경(Antigravity)에서는 Claude Code 훅이 전혀 동작하지 않는다(`TOKEN_EFFICIENCY_PLAN.md:43`). Claude 전용 훅을 ②~④까지 확장하면 유지보수 복잡도만 커지고 정작 주 에이전트 토큰 절감에는 기여하지 못한다.
- **제안**: 절감 구조의 중심을 모델 중립 도구·절차(`tools/make_review_packet.ps1`, `docs/procedures/` 문서, 검증 스크립트의 간결한 기본 출력)에 두고, Claude 훅은 이미 구현된 ① 정도로 최소화한다.

### #3
- **심각도**: 높음
- **위치**: `docs/ai-log/assets/token-efficiency/scripts/analyze.py:18`, `docs/TOKEN_EFFICIENCY_PLAN.md:8-16, 35`
- **근거**:
  - `analyze.py:18`: `if c['sess'].startswith('f6a48cb9'): continue`
  - `TOKEN_EFFICIENCY_PLAN.md` 1절 어디에도 `f6a48cb9` 세션을 제외한 사실과 이유가 적혀 있지 않다.
- **문제**: 측정 결과의 재현성과 신뢰성을 해친다. 해당 세션이 측정 작업 자체를 수행한 세션인지, 타 프로젝트 세션인지, 몇 M 토큰이 빠졌는지 확인 불가(**불확실**)하며, 향후 ⑤ 스크립트로 재사용할 때 의도치 않은 하드코딩이 남는다.
- **제안**: `f6a48cb9`의 정체와 제외 이유·토큰 규모를 `TOKEN_EFFICIENCY_PLAN.md` 1절에 명시하고, ⑤에서는 하드코딩 대신 CLI 옵션(`--exclude-session`)으로 분리한다.

### #4
- **심각도**: 높음
- **위치**: `docs/ai-log/assets/token-efficiency/scripts/agy_tok.py:15-19, 41`, `docs/TOKEN_EFFICIENCY_PLAN.md:62-64`, `.gitignore:1-56`
- **근거**:
  - `agy_tok.py:15-19`: 스크립트 위치(`S`) 아래 `agy/copy/<cid>.db`로 사용자의 전체 Antigravity 대화 SQLite DB(`-wal`, `-shm` 포함)를 복사하고, 41줄에서 `agy_convs.json`을 저장한다.
  - `.gitignore`에는 `.checks/`와 `*.log`만 무시되어 있고 `*.db`나 `tools/token_stats/` 출력물은 무시되지 않는다.
- **문제**: ⑤ 제안대로 스크립트를 `tools/token_stats/`로 옮겨 실행하면, 저장소 내부에 **타 프로젝트·개인 대화까지 포함된 전체 DB 사본과 JSON**이 생성되어 실수로 `git add`·푸시될 개인정보 유출 위험이 크다.
- **제안**: DB 임시 복사본과 중간 JSON(`agy_convs.json`, `claude_cmds.json`, `all_cmds.json`)은 반드시 `.checks/token-stats/`(이미 `.gitignore`에 포함) 또는 `%TEMP%` 아래에만 쓰도록 경로를 분리한다.

### #5
- **심각도**: 중간
- **위치**: `tools/hooks/trim_output.ps1:12, 40, 42-43`
- **근거**:
  - 12줄: `$ErrorActionPreference = 'Stop'`
  - 40줄: `'{0:yyyyMMdd-HHmmss-fff}-{1}.log' -f (Get-Date), $payload.tool_name`
  - 43줄: `Get-ChildItem ... | Select-Object -Skip $KeepLogs | Remove-Item -Force`
- **문제**: 병렬 도구 호출이나 서브에이전트 동시 실행 시, (1) 같은 밀리초에 파일명이 충돌해 덮어쓰기·잠금 오류가 날 수 있고, (2) 50개 초과 로그를 두 훅이 동시에 정리할 때 한쪽이 이미 지운 파일에 `Remove-Item -Force`가 실행되면 `ItemNotFoundException`이 발생한다. `$ErrorActionPreference = 'Stop'` 때문에 71줄 `catch { exit 0 }`로 빠져 **로그를 저장하고도 원본 긴 출력이 그대로 모델에 전달**된다.
- **제안**: 파일명에 `-$PID` 또는 6자리 난수(`[Guid]::NewGuid().ToString('N').Substring(0,6)`)를 추가하고, 43줄 로그 정리는 `-ErrorAction SilentlyContinue` 또는 별도 `try {} catch {}`로 감싸 정리 실패가 축약 응답을 중단시키지 않게 한다.

### #6
- **심각도**: 중간
- **위치**: `tools/hooks/trim_output.ps1:33, 48, 50-53`, `.claude/settings.json:10`
- **근거**:
  - 33줄에서 `($text -split "`n").Count`로 1차 분할 후 48줄에서 `-split "`r?`n"`으로 정규식 2차 분할 수행.
  - 50~53줄에서 `$lines | Select-Object`·`$middle | Where-Object { $_ -match $ErrorPattern }`로 PowerShell 파이프라인 처리.
  - `.claude/settings.json:10`: `"timeout": 15`.
- **문제**: 수만~수십만 줄의 초대형 출력에서 PowerShell 파이프라인과 이중 `-split`은 수 초~15초 이상 걸릴 수 있다. 타임아웃(15초)을 넘기면 훅이 종료되어 **가장 축약이 필요한 초대형 출력이 원본 그대로 컨텍스트에 유입**되는 실패 경로가 생긴다.
- **제안**: 1회 분할(`$text.Split("`n")`, 끝 `\r` 제거) 결과를 재사용하고, 50~53줄은 파이프라인 대신 배열 슬라이싱(`$lines[0..($HeadLines-1)]`, `$lines[($total-$TailLines)..($total-1)]`)과 `foreach` 조기 종료(`if ($errors.Count -ge $MaxErrorLines) { break }`)로 교체한다.

### #7
- **심각도**: 중간
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:31`, `docs/ai-log/assets/token-efficiency/stats_output.txt:13-14`
- **근거**:
  - `TOKEN_EFFICIENCY_PLAN.md:31`: "A 구성: 워커 작업 지시 61%(39건, 평균 6.7M, 호출 28.6회)"
  - `stats_output.txt:13-14`: `dispatch/Claude` n=34(합계 228.2M, 평균 6.71M, 호출 평균 28.6), `dispatch/Gemini` n=5(합계 13.4M, 평균 2.67M, 호출 평균 12.6).
- **문제**: 건수는 Claude+Gemini 합계(39건)를 썼으면서, 평균 토큰과 호출 횟수는 `dispatch/Claude` 34건만의 수치(6.7M, 28.6회)를 그대로 옮겼다. 39건 전체 평균은 **6.19M(호출 26.5회)**이다.
- **제안**: `TOKEN_EFFICIENCY_PLAN.md:31`을 "39건(평균 6.2M, 호출 26.5회; Claude 34건 평균 6.7M·28.6회)"로 정정한다.

### #8
- **심각도**: 중간
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:25-28, 35`
- **근거**:
  - 25~26줄 표: 오너 명령 수 A 26개 vs B 141개 → 오너 명령 1개당 전체 A 15.3M vs B 2.62M.
  - 27~28줄 표: 커밋 1개당 A 5.6M vs B 5.1M.
  - 35줄: "Orca 화면(Item, TODO)에서 한 지시는 명령으로 잡히지 않았다."
- **문제**: "오너 명령 1개당 전체 토큰(15.3M vs 2.62M)"은 A 시기의 오너 지시 상당수가 Orca UI로 빠져 분모가 인위적으로 작아진 지표다. 표만 보면 A가 B보다 6배 비효율적인 것처럼 보이지만, 커밋당 토큰은 5.6M vs 5.1M(약 9% 차이)이고 A의 `[Orca: Item N...]` 자동 루프 52.6M을 제외하면 오히려 비슷하거나 낮다. A vs B 결론의 핵심은 "오너 명령당 6배 차이"가 아니라 "A는 자동 루프·워커 낭비, B는 장시간 단일 세션 집중(상위 10%가 41%)"이다.
- **제안**: 표의 "오너 명령 1개당" 행에 각주("A는 Orca UI 지시 미포함으로 과대 계상")를 달고, 비교 기준 지표로 커밋당 토큰과 B 내부 편중을 전면에 둔다.

### #9
- **심각도**: 중간
- **위치**: `docs/ai-log/assets/token-efficiency/scripts/analyze.py:22, 42-48`, `docs/ai-log/assets/token-efficiency/scripts/claude_tok.py:42-48`
- **근거**:
  - `analyze.py:44-48`: 대화 내 선행 프롬프트가 없는 `orphan` 생성 호출을 프로젝트 전체 Gemini 대화(`gs`) 중 시간상 직전 명령에 일괄 귀속시킨다.
  - `analyze.py:22`: `o['rail'] > 0` (`blob.count(b'project-rail')`)만으로 프로젝트 대화를 필터링한다.
  - `claude_tok.py:42-44`: 전역 `seen` 집합으로 중복 제거할 때 `glob.glob` 순회 순서에 따라 포크된 메시지의 귀속 세션이 비결정적이다.
- **문제**: (1) `orphan`이 서로 다른 동시 대화나 무관한 이전 세션의 오너 명령에 붙어 특정 명령의 토큰을 부풀릴 수 있으며, `orphan` 건수·비중이 출력되지 않아 영향 규모가 **불확실**하다. (2) 타 프로젝트 대화에 `project-rail` 문자열이 한 번만 언급되어도 전체가 합산된다(B에 second-brain 약 9M 혼입의 직접 원인).
- **제안**: `orphan`은 임의 명령에 합치지 말고 `cls='orphan'`(또는 `auto`)으로 분리 집계해 규모를 투명하게 보고한다. 프로젝트 필터는 단순 문자열 포함 대신 `root` 경로/작업 디렉토리 메타데이터 기준으로 좁힌다.

### #10
- **심각도**: 중간
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:45-49`, `docs/procedures/ai-handoff.md:30-35`, `.claude/skills/ai-handoff/SKILL.md:1-14`
- **근거**:
  - `TOKEN_EFFICIENCY_PLAN.md:47`: 별도 검토 스킬 frontmatter에 `PreToolUse` 훅을 두어 묶음 밖 파일 읽기(`Read`·`Grep`·`Glob`·`Bash` 읽기 명령)가 N개를 넘으면 `deny`.
  - `TOKEN_EFFICIENCY_PLAN.md:33`: Control UI 교차 검토 19.9M(134회)의 설명에 "메인 세션에 검토 요청을 붙여 넣은 경우"라고 명시.
- **문제**:
  1. **부작용(검토 품질 저하)**: 실제 결함은 diff 바깥(호출부, 설정, `.gitignore`, 관련 문서)과의 정합성에서 자주 발견된다. 하드 `deny`로 막으면 근거 확인을 포기하고 `'불확실'`을 남발하거나 추측으로 오탐을 낼 위험이 크다.
  2. **구현 취약성**: `Bash` 명령 문자열에서 읽기 명령(`cat`, `git show`, `python -c ...`)만 정확히 구분해 횟수를 세는 것은 우회·오탐이 많아 유지보수 비용이 높다.
  3. **기존 스킬과 중복**: 이미 `ai-handoff` 스킬과 `docs/procedures/ai-handoff.md` B절이 교차 검토를 다룬다. 별도 검토 스킬을 늘리면 "지시문 작성"과 "검토 수행" 스킬 간 혼동이 생긴다.
  4. **원인 과잉 대응**: 19.9M의 주원인은 "긴 메인 세션 재사용 + 패킷 없이 134회 쪼개 읽기"였으므로, 패킷 제공 + 새 세션 격리만으로 대부분 해소된다.
- **제안**: `PreToolUse` 하드 `deny` 훅과 별도 검토 스킬은 보류하고, `tools/make_review_packet.ps1` + `ai-handoff.md` B절의 "새 세션에서 실행 + 묶음 밖 파일 최대 N개, 읽은 파일 목록을 보고서 끝에 기재" 규칙만으로 운영한다.

### #11
- **심각도**: 중간
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:56-60`, `docs/HANDOFF.md:1-46`
- **근거**:
  - `TOKEN_EFFICIENCY_PLAN.md:57-60`: "한 명령 안에서 호출이 약 30회를 넘었거나 하위 단위 하나를 끝냈을 때", `docs/HANDOFF.md`에 "진행 중" 칸을 쓰고 새 세션 제안. "모델이 자기 호출 횟수를 셀 수 있는지 확인 필요."
  - `docs/HANDOFF.md`: 이미 134줄의 프로젝트 전역 진행·환경·이력 기준 문서.
- **문제**:
  1. **부작용(제때 불리지 못함)**: LLM은 자기 도구 호출 횟수를 정확히 세지 못해 작업 도중 30회 시점에 스스로 스킬을 호출할 가능성이 낮다. Antigravity에서는 카운터 훅도 쓸 수 없다.
  2. **문서·Git 오염**: 작업 도중(미커밋 상태)에 `docs/HANDOFF.md`를 수정하면 `git status`에 작업 변경과 임시 인계 내용이 섞이고, `finish-unit` 후 "진행 중" 칸을 지우지 않아 오래된 내용이 잔류할 위험이 크다.
- **제안**:
  1. 트리거의 1순위를 "호출 30회"가 아니라 **명확한 작업 경계("하위 단위 1개 완료·검증 시점" 또는 오너의 "중간 인계" 지시)**로 둔다.
  2. 임시 작업 중 인계는 `docs/HANDOFF.md` 대신 `.checks/wip-handoff.md`(이미 `.gitignore` 대상)에 기록하고, `docs/HANDOFF.md`는 단위 완료·장기 보류 시에만 갱신한다.
  3. 절차 본문은 `docs/procedures/`에 모델 중립 문서로 작성해 Gemini·Claude가 공통으로 쓰게 한다.

### #12
- **심각도**: 중간
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:51-55`, `docs/procedures/ai-handoff.md:22-28`, `docs/HANDOFF.md:69`
- **근거**:
  - `ai-handoff.md:23-24`: 현재 보고 형식은 `- 커밋 SHA, 바뀐 것, 검증 출력 원문, 확인 못 한 항목은 '불확실'` / `- 스크린샷·보고서는 docs/ai-log/assets/<작업명>/에`.
  - `TOKEN_EFFICIENCY_PLAN.md:53`: 새 필수 칸에 "검증 결과와 로그 경로"는 있으나, 기존 **"확인 못 한 항목은 '불확실'"**과 **저장 경로 규칙**이 누락되었다.
- **문제**:
  1. 기존 `ai-handoff.md:23`의 "검증 출력 원문"을 그대로 두면 ③과 충돌한다.
  2. `HANDOFF.md:69`의 실전 교훈으로 넣은 "확인 못 한 항목은 '불확실'"이 빠지면 워커의 거짓 "충족" 보고가 재발할 수 있다.
  3. **부작용(맥락 소실)**: 짧은 보고만 받으면 조율자가 `ai-handoff.md:28`의 직접 검증(diff·로그 확인)을 건너뛰기 쉬워지고, `SubagentStop` 훅으로 헤딩만 검사하면 형식 맞추기("없음" 채우기)만 늘어난다.
- **제안**: `ai-handoff.md:23`의 "검증 출력 원문"을 "검증 결과 요약과 로그 경로"로 교체하고, ③ 필수 칸에 **"확인 못 한 항목('불확실')"**과 **보고서 저장 경로**를 유지한다. `SubagentStop` 훅은 생략하고 조율자의 `git diff --stat` 확인 절차를 유지한다.

### #13
- **심각도**: 낮음
- **위치**: `tools/hooks/trim_output.ps1:29`, `AGENTS.md:32`
- **근거**:
  - `trim_output.ps1:29`: `if ($command -match '#\s*full-output') { exit 0 }`
  - `AGENTS.md:32`: "다시 실행할 때 명령 끝에 `# full-output` 주석을 붙이면 줄이지 않는다."
- **문제**: `git grep "# full-output"`, `Select-String "# full-output"`처럼 검색 문자열이나 커밋 메시지에 해당 문구가 들어가면 의도치 않게 축약이 건너뛰어진다. 또한 공백 없이 명령 끝에 붙이면(`echo foo# full-output`) 쉘에서 주석으로 인식되지 않는다.
- **제안**: 정규식을 줄 끝 주석 형태(`(?m)(?:^|\s)#\s*full-output\s*$`)로 좁히고, `AGENTS.md:32`에도 공백을 두고 붙이도록 안내한다.

### #14
- **심각도**: 낮음
- **위치**: `tools/hooks/trim_output.ps1:19, 31-35`, `.claude/settings.json:5-10`, `docs/TOKEN_EFFICIENCY_PLAN.md:42`
- **근거**:
  - `trim_output.ps1:19`: `$ErrorPattern = '(?i)\b(error|errors|fail|failed|failure|exception|fatal|panic|traceback)\b|warning [A-Z]+\d+|오류|실패'`
  - `TOKEN_EFFICIENCY_PLAN.md:42`: 샘플 4종(긴 출력, 짧은 출력, `# full-output`, 실패 응답)만 시험. 훅 1회 약 0.5초.
- **문제**:
  1. **잘라서는 안 되는 출력**: `git diff`나 `--json` 출력이 150줄을 넘으면 구조가 깨져 모델이 `.checks/tool-output/*.log`를 `Read`하거나 `# full-output`으로 재실행해야 하며, 이때 추가 턴 1회(전체 컨텍스트 캐시 읽기 1회)가 발생한다.
  2. **오류 패턴 누락**: Godot 런타임 경고(`WARNING:`)나 Python 경고(`Warning:`)는 `warning [A-Z]+\d+`에 걸리지 않아 중간 발췌에서 빠질 수 있다.
  3. **빠진 시험**: ① 단일 줄 15,000자 초과, ② 75줄 이하·15,000자 초과, ③ 한글 UTF-8 출력, ④ `stderr` 단독 및 `stdout`+`stderr` 동시 초과, ⑤ 50개 초과 로그 정리 및 동시 실행, ⑥ 10만 줄 초대형 출력 처리 시간 테스트가 빠져 있다.
- **제안**: 위 6가지 엣지 케이스 테스트를 추가하고, `$ErrorPattern`에 `\bwarning:` 정도를 보강한다.

### #15
- **심각도**: 낮음
- **위치**: `docs/TOKEN_EFFICIENCY_PLAN.md:15, 22, 27-28, 32-34`, `docs/ai-log/assets/token-efficiency/scripts/claude_tok.py:23`, `docs/ai-log/assets/token-efficiency/scripts/pb.py:21`
- **근거**:
  - `TOKEN_EFFICIENCY_PLAN.md:15`: Gemini 필드 2=새 입력, 5=캐시 읽기, 3=출력은 공식 문서 미확인(**불확실**). `stats_output.txt` 비율(캐시 읽기 약 92%, 신규 입력이 캐시 읽기보다 훨씬 작음)상 필드 2가 "전체 입력(캐시 포함)"일 가능성은 낮으나, Claude의 `cache_creation_input_tokens` 합산과 1:1 동등 비교할 수 있는지는 **불확실**하다.
  - `TOKEN_EFFICIENCY_PLAN.md:22, 27-28, 32-34`: 기간, 커밋 수, 커밋당 토큰, `[Orca: Item N...]` 63건=52.6M, B 상위 2건, 상위 10%=41%, Gemini 중복 제거(736→191), second-brain 9M은 `stats_output.txt`와 `analyze.py`에 출력 코드가 없어 코드만으로는 재검증 불가(**불확실**).
  - `claude_tok.py:23`: `os.path.basename(f)[:-5]` (`.jsonl`은 6자이므로 끝에 `.`이 남는 오타; 24줄은 `[:-6]`).
  - `pb.py:21`: `sub.decode('utf-8')[:80]`으로 모든 Gemini 프롬프트 텍스트가 80자에서 절단됨.
- **제안**: ⑤ 스크립트 정리 시 `claude_tok.py:23`의 `[:-5]`를 `[:-6]`으로 고치고, 문서 1절 표의 모든 파생 지표(기간, 커밋 수, 상위 명령, 자동 루프 합계)가 `analyze.py` 한 번의 실행으로 재현되도록 보강한다.

---

## ①~⑤ 항목별 동의/반대 요약

- **① 긴 도구 출력 축약 훅**: **조건부 동의** — 출력 축약 방향과 원본 보존 실패 방어(`exit 0`)는 좋으나, 커밋 전에 **긴 한 줄/75줄 이하 2배 팽창 버그(#1)**, **동시 실행 파일명·삭제 경쟁(#5)**, **초대형 출력 파이프라인 성능(#6)**을 반드시 고쳐야 한다.
- **② 검토 묶음 + 검토 중 읽기 제한**: **부분 동의(묶음 스크립트·문서 규칙 동의, `PreToolUse` `deny` 훅·별도 스킬 반대)** — `make_review_packet.ps1`과 새 세션 실행, `ai-handoff.md` B절의 N개 규칙만으로 핵심 절감이 가능하며, 하드 `deny` 훅은 검토 품질 저하와 구현 취약성 위험이 더 크다.
- **③ 워커 보고 형식**: **동의(단 `SubagentStop` 훅은 반대)** — 조율자 대화에서 검증 출력 원문을 빼고 요약+로그 경로만 남기는 방향은 타당하며, `ai-handoff.md` 개정 시 기존 `'불확실'`·저장 경로 규칙을 유지하면 충분하다.
- **④ 중간 인계 스킬**: **부분 동의(취지 동의, `HANDOFF.md` 직접 수정·30회 모델 자가 카운트 반대)** — B 시기 최대 낭비(장시간 100회+ 호출)에 가장 잘 맞지만, 트리거는 "하위 단위 완료·오너 지시"로 두고 임시 인계 파일은 `.checks/wip-handoff.md`로 분리해야 한다.
- **⑤ 토큰 측정 스킬**: **조건부 동의(스크립트 정리 동의, 별도 스킬화는 선택)** — 전후 비교를 위해 스크립트 정리는 필요하나, `tools/token_stats/`로 옮기기 전에 **DB 사본 저장 경로를 `.checks/`로 격리(#4)**하고 하드코딩(`f6a48cb9`, 사용자 경로, 날짜)을 제거해야 한다.

---

## 확인하지 못한 항목(불확실)

- `analyze.py:18`에서 제외된 Claude 세션 `f6a48cb9`의 정체와 토큰 규모
- `analyze.py:42-48`의 `orphan` 생성 호출 건수 및 전체 토큰에서 차지하는 비중
- Gemini 생성 메타데이터 9번 필드(2=새 입력, 5=캐시 읽기, 3=출력)의 공식 스펙 일치 여부 및 Claude `cache_creation`과의 과금·집계 동등성
- `stats_output.txt`에 포함되지 않은 수치(기간, 병합 제외 커밋 수, `[Orca: Item N...]` 63건=52.6M, B 상위 2건 30.0M/19.9M, 상위 10%=41%, Gemini 736→191건, second-brain 약 9M)의 원 데이터 정합성
- Claude Code 현재 버전에서 `PostToolUse` `updatedToolOutput`의 실제 런타임 동작(문서의 실측 기록에만 근거)

## 목록 밖에서 읽은 파일

1. `.gitignore` — `.checks/` 및 `*.db` 무시 규칙 확인
2. `docs/HANDOFF.md` — 주 에이전트 전환(Gemini) 맥락 및 `HANDOFF.md` 현재 구조 확인
