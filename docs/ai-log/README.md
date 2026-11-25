# AI 활용 로그

> 이 프로젝트(DesktopRail: Clockwork)를 만들면서 **AI를 어떤 의도로, 어떤 방식으로, 어디에 얼마나** 썼는지 작업 단위로 남기는 기록이다.
> 포트폴리오(게임 클라이언트 개발 직군)에서 "AI를 도구로 다루는 개발자"의 판단 과정을 보여 주는 바탕 자료로 쓴다.

## 왜 남기나
- 오너가 2026-11-25 rail 봇에게 남긴 요청에서 시작했다.
  > 이 프로토타입 프로젝트는 포트폴리오용으로 만드는 성격이 커. 그래서 '내가 ai를 무슨 의도를 가지고, 어떤식으로, 어디에 얼마나 활용해서 게임을 만들수 있느냐' 를 보여주는 게 중요하다고 봐.
- 이어서 "원문과 요지를 같이 남겨줘", "(지난 기록도) 복원해줘"라고 정했다. 그래서 각 기록은 지시문 **원문**과 **요지**를 함께 싣고, Phase 0~3B는 대화 기록·git 기록에서 **복원**했다.
- 오너는 게임 클라이언트 개발 지망이라, 기록마다 클라이언트 개발 역량이 드러나는 지점을 따로 뽑는다.

## 기록 원칙
- 확인된 사실만 쓴다. 기록에서 의도를 직접 확인할 수 없으면 "(추정)"을 붙인다.
- 사람(오너)의 판단은 기록에 있는 것만 쓴다. 없으면 `> TODO(오너): ...`로 빈칸을 남기고 지어내지 않는다.
- 지시문 원문은 그대로 인용한다. 이메일·토큰·비밀번호 같은 비밀은 `[가림]`으로 바꾼다. 긴 원문은 `<details>`로 접는다.
- Orca가 워커에게 붙이는 공통 머리말(세션 ID, CLI 사용법)은 지시 내용이 아니므로 생략하고 `=== TASK ===` 아래만 싣는다. 생략한 곳은 `(…Orca 머리말 생략…)`으로 표시한다.
- 시각은 한국 시간(KST)으로 쓴다. 대화 기록의 UTC 시각은 +9시간으로 바꿨다.

## 파일 이름 규칙
`YYYY-MM-DD_<단위>-<주제>.md`
- 날짜: 그 작업 단위가 **시작된** 날(KST).
- 단위: `phase-<번호>`(구현·기획 단계), `교차-검토-<회차>`(Claude 독립 교차 검토 회차), 그 밖의 운영 작업은 짧은 주제명.
- 주제: 한국어 또는 영문 소문자, 띄어쓰기는 `-`.

## 항목 형식(템플릿)
새 기록은 아래 틀을 복사해 쓴다. 복원 기록에는 맨 위에 원자료를 적는다.

```markdown
# <제목>

> 복원 기록(원자료: <git 커밋·대화 기록 경로 등>)   ← 새로 쓰는 기록이면 이 줄은 지운다

## 작업 범위
- 만든 것:
- 관련 커밋·브랜치:
- 관련 문서:

## 의도
- 왜 AI에 맡겼나/맡기지 않았나. 기록으로 확인되지 않으면 "(추정)".

## 방식
- 어떤 AI(모델)에 어떤 역할을 줬나, 작업 흐름(누가 지시 → 누가 구현 → 누가 검토 → 누가 반영).

## 지시문 — 원문
<details><summary>원문 펼치기</summary>

(오너나 봇이 AI에 준 지시문 그대로)

</details>

## 지시문 — 요지
- 3~5줄

## 결과
- 산출물, 검토 지적 건수(반영/기각), 테스트 수 등 수치

## 사람의 판단
- 오너가 정하거나 거절한 것과 이유. 기록에 없으면:
> TODO(오너): ...

## 클라이언트 개발 관점 포인트
1. (엔진/플랫폼 연동, 성능, 입력·포커스, 아키텍처·테스트 가능성, 툴링 등)
```

## 등장하는 AI와 도구
| 이름 | 쓰인 곳 | 비고 |
|---|---|---|
| Antigravity(Gemini 4 Neon Medium/High) | 초기 기획 인터뷰, 무드보드·시안 이미지, 경제 검토, Phase 1 설계 검토, Phase 2 구현(메인 세션), Phase 3 구현 워커, rail 봇 | IDE 앱, `agy` CLI, Orca 워커 세 가지 형태로 썼다 |
| Antigravity `image-generator` 서브에이전트 | 무드보드·바이옴·캐릭터·열차 내부 시안 | 서버 503·할당량 초과로 여러 번 보류 |
| Claude Code(Opus 5.5) | 경제 설계(메인 세션), Phase 2·3A·3B 독립 교차 검토(Orca 워커), rail 봇 | 교차 검토는 읽기 전용 |
| Herdr 앱 | 2026-11-23 Claude 메인 세션이 Gemini 검토·바이옴 작업을 새 패널로 위임 | 이후 Orca로 옮김 |
| Orca | 워커 디스패치, 봇(rail), 항목(item)으로 오너 결정 받기 | 2026-11-24 밤부터 |

## 목차
| # | 날짜 | 기록 | 주 AI | 한 줄 요약 |
|---|---|---|---|---|
| 1 | 11-23 | [Phase 0 — 기획 인터뷰와 무드보드](2026-11-23_phase-0-기획-인터뷰와-무드보드.md) | Antigravity(Gemini Neon) | `/grill-me` 인터뷰 19문항으로 장르·엔진·UX 결정, 무드보드 3장 생성 |
| 2 | 11-24 | [Phase 0 — 경제 설계와 Gemini 검토](2026-11-24_phase-0-경제-설계와-gemini-검토.md) | Claude 설계 + Gemini 검토 | GDD 4.4절·경제 시뮬레이터 작성, 다른 계열 검토 2회(22건·28건) |
| 3 | 11-24 | [Phase 0 — 확장 바이옴 제안](2026-11-24_phase-0-확장-바이옴-제안.md) | Gemini(Claude가 위임) | 바이옴 4종 제안서, 503 장애 뒤 이미지 생성·레퍼런스 교체 |
| 4 | 11-24 | [Phase 0 — 캐릭터·열차 내부 시안](2026-11-24_phase-0-캐릭터와-열차-내부-시안.md) | Antigravity 이미지 | 캐릭터 v1→v2→v3 기준, 열차 단면, 워커 보고 검수 규칙 |
| 5 | 11-24 | [에이전트 운영 규칙의 변천](2026-11-24_에이전트-운영-규칙-변천.md) | 메인 에이전트(Claude→Gemini) | CLAUDE.md→AGENTS.md, 모델 배정표·교차 검토·btw 제외 규칙 |
| 6 | 11-24 | [Phase 1 — 데스크탑 오버레이](2026-11-24_phase-1-데스크탑-오버레이.md) | 구현 메인 + Gemini 설계 검토 | Raw Input·클릭 투과·Godot 등록 덮어쓰기 수정, 사람 확인 2회 |
| 7 | 11-25 | [Phase 2 — 코어 루프와 두 가지 뷰](2026-11-25_phase-2-코어-루프와-두-가지-뷰.md) | Antigravity 메인 세션 | 경제·운행 엔진, 외부 주행 뷰, 구역 상세 뷰, 오너 피드백 3회 |
| 8 | 11-25 | [교차 검토 1회차 — Phase 2 구현](2026-11-25_교차-검토-1-phase-2-구현.md) | Claude(Orca 워커) | 15건 지적, 12건 수정·3건 보류 |
| 9 | 11-25 | [rail 봇 인수와 저장소 분석](2026-11-25_rail-봇-인수와-저장소-분석.md) | rail 봇 + Antigravity 워커 | 인수인계 보고, 읽기 전용 분석 브리핑, 단일 봇+워커 구조 결정 |
| 10 | 11-25 | [Phase 3A — 설계(PHASE3_TECH.md)](2026-11-25_phase-3a-설계.md) | Antigravity 워커 | 수직 슬라이스 설계, 열린 결정 4→5건을 오너에게 |
| 11 | 11-25 | [교차 검토 2회차 — Phase 3A 설계](2026-11-25_교차-검토-2-phase-3a-설계.md) | Claude(Orca 워커) | 높음 3·중간 9·낮음 14, 전량 반영 |
| 12 | 11-25 | [Phase 3A — 구현과 main 병합](2026-11-25_phase-3a-구현과-main-병합.md) | Antigravity 워커 | Core API·StoryEngine·대본 초안, 테스트 54→77 |
| 13 | 11-25 | [교차 검토 3회차 — Phase 3A 구현](2026-11-25_교차-검토-3-phase-3a-구현.md) | Claude(Orca 워커) | 높음 1·중간 6·낮음 13, 19건 수정·1건 보류 |
| 14 | 11-25 | [Phase 3B — 서사 UI와 프레임 가드](2026-11-25_phase-3b-서사-ui.md) | Antigravity 워커 | 컷신·말풍선·확장 4탭·SessionFrameGuard, 테스트 77→92 |
| 15 | 11-25 | [교차 검토 4회차 — Phase 3B 구현](2026-11-25_교차-검토-4-phase-3b-구현.md) | Claude(Orca 워커) | 높음 0·중간 5·낮음 9, 12건 수정·2건 보류 |

## 원자료 위치(복원에 쓴 것)
- git: `git log --all` (브랜치 `main`, `tunde02/phase-3a`, `tunde02/phase-3b`, `tunde02/analyze-rail`, `design/economy-and-biomes`)
- 문서: `docs/GDD.md`, `docs/PHASE1_TECH.md` 10절, `docs/PHASE2_TECH.md` 7절, `docs/PHASE3_TECH.md` 6·7절(`tunde02/phase-3b`), `docs/HANDOFF.md`, `AGENTS.md`
- Claude Code 대화 기록: `~/.claude/projects/` 아래 `C--Users-JSH-Documents-Workspace-project-rail`, `…-phase-3a`, `…-phase-3b`, `C--Users-JSH--orca-bots-rail`
- Antigravity IDE 기록: `~/.gemini/antigravity/brain/<대화 ID>/.system_generated/logs/transcript.jsonl`
- Antigravity CLI(`agy`) 기록: `~/.gemini/antigravity-cli/conversations/<대화 ID>.db`(SQLite, 단계별 protobuf), 봇 작업 파일 `~/.gemini/antigravity-cli/brain/6b1d17f4-…/scratch/`
- Orca가 띄운 Antigravity 워커 기록: `%APPDATA%/orca/antigravity-chat/antigravity-acp/brain/`
- Orca 첨부(교차 검토 보고서 원문): `%APPDATA%/orca/agent-session-attachments/`

## 확인하지 못한 원자료
- **2026-11-24 낮(약 10:10~17:37 KST)의 대화 기록**: 경제 보강(`d380855`), 작업 규칙(`5525320`~`497ccbf`), 캐릭터·열차 시안(`c02f958`~`575d614`), Phase 1 첫 구현(`b89bd9f`~`13bde6d`)이 이 시간대에 있다. `docs/HANDOFF.md`(`13bde6d`)가 "실행 환경을 옮기기 전에 남긴 기록"이라 밝히듯 이전 실행 환경에서 한 작업으로 보이며, 이 PC에서는 대화 기록을 찾지 못했다. 해당 기록은 커밋 본문과 문서만으로 복원했다.
- Gemini 경제 검토 2회(22건·28건)의 항목별 반영/기각 수: 반영 결과는 GDD에 녹아 있으나 항목별 처리표가 남아 있지 않다.
