---
name: finish-unit
description: project-rail에서 작업 단위(Phase 단계, 기능, 문서 개편 등)를 끝낼 때 쓴다. dotnet 테스트·빌드·KeyProbe·경제 시뮬레이터 검증, 기준 문서와 HANDOFF·AI 활용 로그 갱신, 규칙에 맞는 커밋, 확인 뒤 main 병합·푸시까지 빠짐없이 한다. "마무리해", "커밋하고 병합", 작업이 끝났을 때 쓴다.
---

# 작업 단위 마무리

절차 본문은 `docs/procedures/finish-unit.md`에 있다. 먼저 그 파일을 읽고 1~5단계를 순서대로 따른다. Git 규칙은 `AGENTS.md` "Git" 절이 기준이다.

Claude에서의 보충:
- 검증은 `pwsh -NoProfile -File tools/run_checks.ps1`로 돌리고 요약·로그만 읽는다. 실패하면 로그 원문과 함께 멈춘다.
- AI 활용 로그는 `ai-log` 스킬로 쓴다.
- 4단계 병합·푸시 확인은 마지막 정리 상자(wrap_up)의 질문으로 묻는다. 자동 모드가 막으면 다시 시도하지 말고 브랜치에 둔 채 알린다.
- 커밋 메시지에 `Co-Authored-By`나 AI 작성 표기를 넣지 않는다.
- 모든 문장은 한국어로 쓴다.
