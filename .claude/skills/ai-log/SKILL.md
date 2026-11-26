---
name: ai-log
description: project-rail의 AI 활용 로그(docs/ai-log/)를 쓰거나 고칠 때 쓴다. 지시문·오너 발언 원문과 결과 수치를 모아 템플릿대로 기록하고, SUMMARY·README 목차를 갱신하고, 오너 판단 이유의 빈칸(TODO(오너))을 질문 묶음 하나로 모아 묻고 답을 원문 그대로 꽂는다. 작업 단위를 커밋할 때나 "AI 활용 로그 써/채워"라고 할 때 쓴다.
---

# AI 활용 로그 기록

절차 본문은 `docs/procedures/ai-log.md`에 있고, 기록 원칙·템플릿은 `docs/ai-log/README.md`에 있다. 두 파일을 먼저 읽고 1~5단계를 따른다.

Claude에서의 보충:
- 이 세션 대화의 사용자 발언은 원문 그대로 옮긴다. 이전 세션 원문이 필요하면 `~/.claude/projects/C--Users-JSH-Documents-Workspace-project-rail/` 아래 대화 기록(jsonl)에서 찾는다. 사용자 메모리 내용은 로그에 옮기지 않는다.
- 4단계 질문 묶음은 마지막 정리 상자가 아니라 본문에 번호 목록으로 낸다(답을 한 번에 받기 위해).
- 오너 판단을 지어내지 않는다. 모르면 `TODO(오너)`.
- 모든 문장은 한국어로 쓴다.
