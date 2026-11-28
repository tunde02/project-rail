# DesktopRail: Clockwork (`project-rail`)

스팀펑크 도트 데스크탑 방치형 + 서사 어드벤처 (Godot 4.7 .NET + C#, Windows).

## 프로젝트 구조
- `game/`: Godot 4.7.2 .NET 프로젝트 (`project.godot`, 씬, Control UI, 에셋, C# 뷰)
- `src/DesktopRail.Core/`: 엔진 비의존 순수 게임 로직(경제·운행·서사·저장)
- `src/DesktopRail.Windows/`: Windows P/Invoke(클릭 투과, Raw Input 등)
- `tests/`: xUnit 데이터·시뮬레이션·Godot 스모크 테스트
- `tools/`: 경제 시뮬레이터(`economy_sim.py`), 검증 스크립트(`run_checks.ps1`), 도트 시트 후처리(`process_pixel_sheet.py`)
- `docs/`: 기준 문서([GDD.md](docs/GDD.md)), 진행 현황([HANDOFF.md](docs/HANDOFF.md)), 단계별 기술 문서

## 실행 및 검증
```powershell
.\run.cmd          # 일반 진단 실행
.\run.cmd fast     # 20배속 + 초기 자원
.\run.cmd story    # 스토리 테스트 단축

.\tools\run_checks.ps1              # 데이터·시뮬레이션 테스트, 게임 빌드, KeyProbe, 경제 기준선 검증
.\tools\run_checks.ps1 -Tier godot  # Godot 실기 스모크 시나리오 (4종)
```

## 개발 도구 & 서드파티 애드온
- **Godot MCP**: [GoPeak (`HaD0Yun/Doyunha-Gopeak`)](https://github.com/HaD0Yun/Doyunha-Gopeak) (`v2.4.1`, MIT License, Bun 1.3.3+)
  - 기본 CLI 코어는 에디터 없이 단독 동작하며, `compact` 프로파일(`tool.catalog`/`tool.groups`)로 필요한 도구 그룹만 동적 활성화합니다.
  - 선택 애드온(`godot_mcp_editor`, `godot_mcp_runtime`, `auto_reload`)이 `game/addons/`에 포함되어 있습니다. 에디터 브리지·런타임 스크린샷 기능을 쓰려면 Godot 에디터의 **Project → Project Settings → Plugins**에서 필요한 플러그인을 활성화하세요.
