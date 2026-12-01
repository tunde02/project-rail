# playtest-release: 플레이 테스트용 Windows 빌드 만들기

언제: 오너나 테스터에게 실행 파일을 줘야 할 때. 출시용이 아니다(서명·스토어 메타데이터·아이콘 없음).

## 준비(한 번만)
- Godot 4.7.2 mono export 템플릿 중 Windows 파일을 `%APPDATA%\Godot\export_templates\4.7.2.stable.mono\`에 둔다(받는 곳: godotengine/godot 릴리즈의 `Godot_v4.7.2-stable_mono_export_templates.tpz`, `windows_*`와 `version.txt`만 풀면 된다).
- `game/export_presets.cfg`(프리셋 `PlaytestWindows`)와 `game/DesktopRail.Game.sln`은 저장소에 있다. 후자는 Godot가 C# export에 요구한다.

## 실행
```powershell
.\tools\make_playtest_release.ps1            # 검증(데이터·시뮬레이션·Godot 스모크) 후 빌드
.\tools\make_playtest_release.ps1 -SkipChecks
```
결과: `builds/playtest/`(실행 폴더), `builds/DesktopRail_playtest_<날짜>.zip`. 둘 다 git 제외(`builds/`).

## 동작 방식과 이유
- `builds/_stage`에 `game`·`src` 사본을 만들고 그 안에서 export한다. 이유: 개발용 MCP 오토로드(`MCPRuntime`, 포트 7777)와 애드온을 `project.godot`에서 빼야 하는데, 작업 트리를 고치고 싶지 않다. 제외 필터만으로는 오토로드 UID가 남아 부팅이 실패한다.
- `MSBUILDDISABLENODEREUSE` 등을 끈다. 이유: dotnet 빌드 서버가 남아 Godot가 `dotnet publish` 뒤에 멈춘 적이 있다.
- 동봉: `tools/playtest_pack/`의 `play_fast.cmd`(`--dev-fast --dev-rich --no-save`), `play_story.cmd`(`--dev-story --no-save`), `play_diag.cmd`(`--dev-diag --dev-strokes`를 `diag_log.txt`로), `README_PLAYTEST.txt`. 개발 인자는 `--` 뒤에 줘야 게임이 읽는다.
- 기본 실행(`DesktopRail.exe`)은 개발 인자 없이 평소 상태다.

## 확인
- 내보낸 `DesktopRail.console.exe -- --dev-smoke=boot --no-save`가 `SMOKE_PASS`를 낸다(2026-12-01 확인).
- KeyProbe `--selftest`는 오너가 직접 하면 항상 성공하므로 자동 검증에서 무시한다(오너 지시, 2026-12-01).
