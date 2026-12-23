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

## 갱신 주기
- 작업 단위(Phase 구현, 교차 검토 회차, 시안 반복, 기획·대본 수정 등)가 끝나 커밋할 때, 메인 에이전트가 해당 기록을 추가·갱신하고 `SUMMARY.md`의 수치·사람의 판단·대표 사례와 아래 목차를 함께 고친다(`AGENTS.md` "AI 활용 로그" 절).
- 끝난 직후에 쓴다. 시간이 지나면 지시문 원문과 판단 이유가 사라진다.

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
>
> 답: (오너가 채움)

## 클라이언트 개발 관점 포인트
1. (엔진/플랫폼 연동, 성능, 입력·포커스, 아키텍처·테스트 가능성, 툴링 등)
```

## 등장하는 AI와 도구
| 이름 | 쓰인 곳 | 비고 |
|---|---|---|
| Antigravity(Gemini 4 Neon Medium/High) | 초기 기획 인터뷰, 무드보드·시안 이미지, 경제 검토, Phase 1 설계 검토, Phase 2 구현(메인 세션), Phase 3·3B-2 설계·구현 워커(3B-2는 `gemini-4-neon-medium`), 도감 감상문, 뷰 렌더링 설계 교차 검토(`gemini-4-neon-medium`), Phase 3C 구현 교차 검토(`gemini-4-neon-medium`), rail 봇 | IDE 앱, `agy` CLI, Orca 워커 세 가지 형태로 썼다 |
| Antigravity `image-generator` 서브에이전트 | 무드보드·바이옴·캐릭터·열차 내부 시안 | 서버 503·할당량 초과로 여러 번 보류 |
| Claude Code(Opus 5.5) | 경제 설계(메인 세션), Phase 2·3A·3B·3B-2 독립 교차 검토(Orca 워커), rail 봇, Gemini 사용량이 바닥난 뒤 3B-2 실기 2차 구현 워커, 뷰 렌더링 개편 검토 문서·구현 워커, Phase 3C 구현·검토 반영 워커, OOP·SOLID 분석·테스트 검토 워커(읽기 전용), 테스트 정리 워커 | 교차 검토는 읽기 전용 |
| Herdr 앱 | 2026-11-23 Claude 메인 세션이 Gemini 검토·바이옴 작업을 새 패널로 위임 | 이후 Orca로 옮김 |
| Orca | 워커 디스패치, 봇(rail), 항목(item)으로 오너 결정 받기 | 2026-11-24 밤부터 |

## 목차
> 전체 요약은 [SUMMARY.md](SUMMARY.md)(포트폴리오용 취합본)에 있다.

| # | 날짜 | 기록 | 주 AI | 한 줄 요약 |
|---|---|---|---|---|
| 1 | 11-23 | [Phase 0 — 기획 인터뷰와 무드보드](2026-11-23_phase-0-기획-인터뷰와-무드보드.md) | Antigravity(Gemini Neon) | `/grill-me` 인터뷰 19문항으로 장르·엔진·UX 결정, 무드보드 3장 생성 |
| 2 | 11-24 | [Phase 0 — 경제 설계와 Gemini 검토](2026-11-24_phase-0-경제-설계와-gemini-검토.md) | Claude 설계 + Gemini 검토 | GDD 4.4절·경제 시뮬레이터 작성, 다른 계열 검토 2회(22건·28건) |
| 3 | 11-24 | [Phase 0 — 확장 바이옴 제안](2026-11-24_phase-0-확장-바이옴-제안.md) | Gemini(Claude가 위임) | 바이옴 4종 제안서, 503 장애 뒤 이미지 생성·레퍼런스 교체 |
| 4 | 11-24 | [Phase 0 — 캐릭터·열차 내부 시안](2026-11-24_phase-0-캐릭터와-열차-내부-시안.md) | Antigravity 이미지 | 캐릭터 v1→v2→v3 기준, 열차 단면, 워커 보고 검수 규칙 |
| 5 | 11-24 | [에이전트 운영 규칙의 변천](2026-11-24_에이전트-운영-규칙-변천.md) | 메인 에이전트(Claude→Gemini→rail 봇) | CLAUDE.md→AGENTS.md, 모델 배정표·교차 검토·btw 제외 규칙, 11-25 Gemini medium 하향·주간 사용량 60% 재배정 규칙 |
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
| 16 | 11-25 | [캐릭터 시트 v3 반복](2026-11-25_캐릭터-시트-v3-반복.md) | rail 봇(Claude) + Antigravity 이미지 워커 | 8회 반복, 1회 생성 규칙·Python 배치·크롭 레퍼런스·머리 기준 가이드·1:1 합성, 초상화 v3g·전신 v3j 확정 |
| 17 | 11-25 | [0구간 대본 톤 수정](2026-11-25_0구간-대본-톤-수정.md) | rail 봇(Claude) + Claude 워커·Gemini 워커 | Claude 2회 수정 vs Gemini 독립 버전 비교, Gemini 버전 채택·대사 담당 재배정 |
| 18 | 11-25 | [Phase 3B-2 — 확장 뷰·도감·정차 연출·스토리 대화 확인 대기](2026-11-25_phase-3b2-확장-뷰-도감-정차-연출.md) | rail 봇 + Gemini 워커 → Claude 워커, Claude 교차 검토 2회 | 설계 2분할, 교차 검토 19건·10건, 실기 2회, Gemini 사용량 부족으로 Claude 재배정, rail 실수 2건을 오너가 바로잡음, 테스트 92→154 |
| 19 | 11-26 | [뷰 렌더링 개편 — 오너 제안을 측정으로 검증](2026-11-26_뷰-렌더링-개편.md) | rail 봇 + Claude 워커, Gemini 교차 검토 | 제안 검토 → Gemini가 B4→B2로 순서 역전 → 측정으로 원인(창 리사이즈 자체) 규명 → B4 보류. 6층 하늘, 2분 도착 시퀀스, 최소화 뷰, 테스트 154→224 |
| 20 | 11-26 | [Phase 3C — 감정 조율 장치와 「기쁨」 해금 파티](2026-11-26_phase-3c-감정-조율-장치와-기쁨-해금.md) | rail 봇 + Claude 워커, Gemini 교차 검토 | 조율 카드·해금 파티 무대, Main.cs 분할, Gemini 교차 검토 13건(높음 2·중간 5·낮음 6) 전부 반영, 오너 결정 2건(대화 확인 뒤 조율·무대 클릭 막기), 스크린샷·보고서 위치 규칙 신설, 테스트 224→241 |
| 21 | 11-26 | [코드 구조 분석 — SOLID·테스트 정리·Godot 테스트](2026-11-26_코드-구조-분석-solid-테스트-godot.md) | rail 봇 + Claude 워커 2개(읽기 전용) | SOLID 1차 평가를 분석 보고서가 보정(큰 클래스 2→3개), 상위 5개 추천과 "적용하지 않을 곳", 테스트 230→약 218 정리안, `--dev-shot` 스모크 러너 추천. 오너 결정: 1~4 + 3D 새 UI는 Control 장면, 정리는 3C 직후·스모크 러너는 3D와 함께, ponytail은 도입 안 함 |
| 22 | 11-26 | [dotnet 테스트 정리](2026-11-26_dotnet-테스트-정리.md) | rail 봇 + Claude 워커 | 보고서 1부 제안 적용(241 → 234개), 미사용 공식·중복 시나리오 정리, 항상 통과하던 `mouse` 단언 수정, D4 보강, B2·B3는 3D로. main 병합(push 제외) |
| 23 | 11-27 | [반복 업무 절차와 스킬](2026-11-27_반복-업무-절차와-스킬.md) | Claude(데스크탑 앱 메인) | 스킬 후보 10개 → 오너가 "사람·AI 역할 차이" 기준으로 재검토 요청 → 결정 카드·실기 확인을 1·2순위로, 절차는 모델 중립 `docs/procedures/`, Claude 스킬은 껍데기 5개. 후속: 테스트 4단계(Data 태그·`run_checks.ps1`·경제 기준 출력), 모델 표에 Claude 열 |
| 24 | 11-26 | [Phase 3D 설계와 Gemini 교차 검토](2026-11-26_phase-3d-설계와-gemini-교차-검토.md) | Claude(데스크탑 앱 메인) + Gemini 검토(오너가 구글 앱에서 실행) | HANDOFF 갱신, 설계 v0.1(오너 결정 3건, 볼륨 UI는 오너 새 안), 검토 11건 전부 코드 확인·반영, 3D-1 과적 지적으로 5단위 재분할(D4) |
| 25 | 11-27 | [플레이 테스트 피드백 정리와 Gemini 검토](2026-11-27_플레이-테스트-피드백-정리와-gemini-검토.md) | Claude(데스크탑 앱 메인) + Gemini 검토(오너가 구글 앱에서 실행) | 피드백 9건 사실 확인·정리, 클릭 투과 버그 수정, 오너 결정 6건(사연은 읽어야 다음 단계·톱니 병목·선실 3구역·버프 게이지당 40타·승무원 합류 시점 2건), 검토 11건 전부 코드 확인·반영, 첫 승무원 2정차로 조율 톱니 120→130 |
| 26 | 11-27 | [Phase 3E 설계와 Gemini 교차 검토](2026-11-27_phase-3e-설계와-gemini-교차-검토.md) | Claude(데스크탑 앱 메인) + Gemini 검토(오너가 구글 앱에서 실행) | 사연 분리·무작위 버프·선실 개수·재보정을 5단위로 설계, 검토 8건(높음 3) 전부 코드 확인·반영, 작성자 자기모순(29정차)과 승무원 배율 경계 역전을 검토가 잡음 |
| 27 | 11-27 | [Phase 3E ⓪ — TrainSimulation 파일 분리](2026-11-27_phase-3e-0-trainsimulation-파일-분리.md) | Claude(데스크탑 앱 메인) + Sonnet 서브에이전트 | 동작 변경 없는 분리 1143→584줄, 서브에이전트 734줄 보고 뒤 메인이 더 옮김, 오너가 목적을 되묻자 캡슐화를 깬 스냅샷 매퍼를 partial로 보정, 테스트 234개 무수정 PASS, 교차 검토 생략(기계적 확인) |
| 28 | 11-27 | [Phase 3E ① — 사연 분리, 실기 피드백, D7, Gemini 구현 검토](2026-11-27_phase-3e-1-사연-분리.md) | Claude(데스크탑 앱 메인) + Opus 서브에이전트, Gemini 검토(오너가 구글 앱에서 실행) | 정차 연장 제거·읽어야 진행, 실기 3건(루카 만남·합류 분리, 최소화 뷰는 뷰만), 오너 질문에서 D7(대화 쌓임 방지), Gemini 7건 전부 반영(5 Claude + 2 Gemini), 루카 합류 대사 작성, 테스트 234→243, 주 에이전트를 Gemini로 전환 |
| 29 | 11-27 | [Phase 3E ② — K1 무작위 버프](2026-11-27_phase-3e-2-무작위-버프.md) | Gemini(Antigravity 메인) | 세는 키마다 4게이지 무작위 1/4 분배·게이지당 40타·공용 5초 유지, 시각화·UI 문구·시뮬레이터(평균 ×1.13, 0구간 조율 톱니 150) 갱신, 테스트 243→246, 교차 검토 생략(작은 단위) |
| 30 | 11-27 | [Phase 3E ③ — R4 선실 개수](2026-11-27_phase-3e-3-선실-개수.md) | Gemini(Antigravity 메인) | `TrainCar`→`ZoneState`(효율 L+선실 C+승무원), 그림 칸 V·연속 승무원 분모 D·연속 하중·정차 중 선실 증설, UI·시뮬레이터·스냅샷 개편, 테스트 246→247 |
| 31 | 11-27 | [Phase 3E ④ — R1·R2 경제 재보정과 첫 감정 2시간(D8 C-1)](2026-11-27_phase-3e-4-경제-재보정.md) | Gemini(Antigravity 메인) | 오너 결정 D8(C-1): 0구간 사연 4→2개(클라라·마르타)·기본 역 간격 15→12분, 적극 「기쁨」 2.0~2.2h·구매 간격 7.8분·톱니 대기 25~26%·창고 3h·연료 정지 0회, 테스트 247 |
| 32 | 11-27 | [Phase 3D ② — ZonePresentation 통합](2026-11-27_phase-3d-2-zone-presentation.md) | Gemini(Antigravity 메인) | 구역 이름·강조색·차체/실내 팔레트를 `ZonePresentation.cs`(`TrainSkin`) 표 하나로 통합(동작 변경 없음), 7개 파일 정리, `--dev-shot` 확인, 테스트 247·경고 0 |
| 33 | 11-27 | [Phase 3D ③ — 3D-1a 저장·복구·OS 종료·정산 배지](2026-11-27_phase-3d-3-저장-복구-정산-배지.md) | Gemini(Antigravity 메인) | `ISaveStore`·`SaveRepository`·`AutosavePolicy`·`SessionEndCoordinator`·`UserDirSaveStore`·첫 Control 장면 `OfflineReportBadge` 구현, 테스트 249→265·경고 0 |
| 34 | 11-28 | [Phase 3D ④ — 3D-1b Godot 스모크 러너](2026-11-28_phase-3d-4-godot-스모크-러너.md) | Gemini(Antigravity 메인) | `ISmokeScenario` 러너(`boot`·`window`·`party`·`save-roundtrip`) + xUnit `Category=Godot` 래퍼 4종 구현, `-Tier godot` 4/4 PASS(12s), 단위 테스트 272·경고 0 |
| 35 | 11-28 | [Phase 3D ⑤ — 3D-2 3채널 오디오와 볼륨 UI](2026-11-28_phase-3d-5-3채널-오디오와-볼륨-ui.md) | Gemini(Antigravity 메인) | `AudioLogic`·6종 오디오 이벤트·임시 WAV 7종·3채널 버스·`AudioController`·최소화 뷰 우클릭 메뉴·`SoundPanel` 슬라이더 패널 구현, 단위 테스트 272→280·Godot 스모크 4/4 PASS·경고 0 |
| 36 | 11-28 | [Core 정리 — IStoryHost(C6)와 SectionDefinition(C4)](2026-11-28_core-cleanup-c4-c6.md) | Gemini(Antigravity 메인) + Claude 교차 검토 | `IStoryHost` 12멤버(`StoryEngine`·`EmotionTunerPanel`), `SectionDefinition` 단일 표 + `ImmutableArray<T>`, Claude 교차 검토 9건 중 8건 반영·1건 후속, 테스트 280→285·경고 0 |
| 37 | 11-28 | [V1·V2 — 중간 뷰 + 최소화 뷰 정보 확장](2026-11-28_v1-v2-중간-뷰와-최소화-뷰-확장.md) | Gemini(Antigravity 메인) + Claude 설계 교차 검토 | 휠클릭 4단계 순환(`ViewCycle`), 중간 뷰 `320×136dp`(기관차 프레이밍·말풍선 알림), 최소화 뷰 `208×64dp` 2분할, Claude 검토 22건 전량 반영(D-V1-1 배경 좌클릭 무시), 테스트 285→302·Godot 스모크 4/4 PASS·경고 0 |
| 38 | 11-28 | [아트 에셋 명세·예상 비용 및 Control UI 전환 체크리스트](2026-11-28_아트-비용-정리와-control-ui-체크리스트.md) | Gemini(Antigravity 메인) | 0구간·본편 도트 에셋 명세·3방식 비용표 + 즉시 그리기 UI 13항목(`UI-01~UI-13`) Control 장면(`.tscn`) 전환 전수 체크리스트 및 `AGENTS.md` 규칙 등록 |
| 39 | 11-28 | [수직 슬라이스 아트 파일럿 1세트 — 0구간 아이콘 9종 + UI-01 전환](2026-11-28_수직-슬라이스-아트-파일럿-1세트.md) | Gemini(Antigravity 메인 + `image-generator`) | 0구간 아이콘 9종 생성·원본 해상도 투명화 파이프라인(`process_pixel_sheet.py`)·`ArtAssets.cs` 로더·`UI-01`(`MiniTabPanel.tscn`) 전환·`MediumOverlay` 적용, Godot 스모크 4/4 PASS·경고 0 |
| 40 | 11-28 | [Godot MCP 비교·도입(최종 GoPeak 전환) 및 종료 시 리소스 정리](2026-11-28_godot-mcp-비교-도입과-리소스-정리.md) | Gemini(Antigravity 메인) | Godot MCP 3종 비교·채점 → `KeeVeeG` 시험 연결 후 컨텍스트 효율·CLI 테스트를 이유로 **GoPeak v2.4.1**(`compact` 34도구) 최종 전환, `README.md` 신설, 종료 시 오디오 리소스 누수 수정, Godot 스모크 4/4 PASS·경고 0 |
| 41 | 11-28 | [수직 슬라이스 아트 2세트 + Control UI 2차 전환 (`UI-03~UI-06`)](2026-11-28_수직-슬라이스-아트-2세트-ui-03-06.md) | Gemini(Antigravity 메인 + `image-generator`) | 0구간 초상화 6종(`girl_neutral/smile` v3g 추출 + 과학자·루카·클라라·마르타) + 열차 외부 4칸 투명 PNG(`ExteriorView` 적용) + `CompactHud`/`HudOverlays`/`DialogueBubble`/`CutsceneOverlay` Control 전환 및 원본 `_Draw` 삭제, `--dev-shot=party` 자가 검수, Godot 스모크 4/4 PASS·경고 0 |
| 42 | 11-28 | [Control UI 3차 전환 (`UI-07`, `UI-08`, `UI-10~UI-13`)](2026-11-28_control-ui-3차-전환-ui-07-08-10-13.md) | Gemini(Antigravity 메인) | `HoverTooltip`·`ExpandedShell`·`JournalTab`·`CrewTab`(초상화 PNG)·`ResourceTab`·`CodexTab`(도트 PNG) 6종 Control 전환, 구식 4개 파일(2,277줄) 삭제, Control UI 12/13 완료, Godot 스모크 4/4 PASS·경고 0 |
| 43 | 11-28 | [수직 슬라이스 아트 3세트 — 내부 단면·정류장·도감 아이콘](2026-11-28_수직-슬라이스-아트-3세트.md) | Gemini(Antigravity 메인 + `image-generator`) | 열차 내부 4구역 단면(`interior_*.png`) + 황혼 정류장 승강장(`station_twilight.png`) + 도감 물건 아이콘 4종 투명 PNG 제작·`InteriorView`/`ExteriorView`/`CodexTab` 연동, 역명판 보정, Godot 스모크 4/4 PASS·경고 0 |
| 44 | 11-28 | [교차 검토 10회차 — Control UI 13/13 전수 전환](2026-11-28_교차-검토-10-control-ui-전수-전환.md) | Claude Opus 5.5 검토 + Gemini 반영 | Control UI 13/13(`3d3cd3d..229a645`) 독립 검토 29건(높음 3·중간 12·낮음 14) → 높음·중간 전량 포함 21건 반영·6건 실기 보류·2건 경미 미반영, Godot 스모크 4/4 PASS·경고 0 |
| 45 | 11-28 | [열차 바퀴 회전 애니메이션](2026-11-28_열차-바퀴-회전-애니메이션.md) | Gemini(Antigravity 메인) | `TrainWheelAnimator.cs` 신설·`ExteriorView.cs` 연동, 4량 PNG 바퀴 좌표 실측·`_scroll / radiusPx` 물리 동기화 회전 스포크·기관차 사이드로드/피스톤 왕복·객차 대차 프레임 복원, `--dev-shot=party` 3배 확대 검수·경고 0 |
| 46 | 11-28 | [수직 슬라이스 아트 4세트 — 생일 파티 무대·황혼 배경·선로 소품](2026-11-28_수직-슬라이스-아트-4세트.md) | Gemini(Antigravity 메인 + `image-generator`) | `stage_tuner`/`stage_party`·`prop_signal/lamp/warehouse/fence`·`viaduct_twilight`(휘도 38.3)·`city_twilight` 8종 PNG 추출 및 `CelebrationStage`·`SkyLayerRenderer`·`ExteriorView` 연동, `--dev-shot=party` 시각 검수·경고 0 |
| 47 | 11-28 | [도트 한글 폰트 적용 (Galmuri11 v2.40.4)](2026-11-28_도트-한글-폰트-적용.md) | Gemini(Antigravity 메인) | 상업용 무료 도트 한글 폰트 **Galmuri11(OFL-1.1)** 도입, `ArtAssets.LoadUiFont/Theme`(비안티앨리어싱 + 기호 폴백), 전체 13개 Control 장면·팝업 메뉴·2D 렌더러 6곳 일괄 적용, 3종 캡처 검수·경고 0 |
| 48 | 11-29 | [대본 `[초안]` 정리 및 BGM/SFX 보강 · 전수 체크리스트](2026-11-29_대본-초안-정리와-bgm-sfx-체크리스트.md) | Gemini(Antigravity 메인) | `story_ch0`/`codex_ch0` `[초안]` 38곳 제거·`isDraft: false` + `docs/AUDIO_SFX_CHECKLIST.md`(`AUD-01~20`) 신설 + `bgm_main.wav`·신규 SFX 7종 생성 및 전 UI 연결, 테스트 302/302·경고 0 |
| 49 | 11-28 | [토큰 사용 측정과 절감 구조](2026-11-28_토큰-사용-측정과-절감-구조.md) | Claude(데스크탑 앱 메인) + Gemini 검토 | 1ace131 전후 토큰 측정(커밋당 Orca 5.6M·단일 앱 5.1M, Orca 자동 메시지가 34%) → 긴 출력 축약 훅·검토 묶음·워커 보고 형식·중간 인계·측정 도구. Gemini 교차 검토 15건 → 반영 13·일부 2 |
| 50 | 11-29 | [황혼 배경 PCG 다중 에셋(A안) 및 기관차 증기 4프레임](2026-11-29_황혼-배경-pcg-다중-에셋과-증기-4프레임.md) | Gemini(Antigravity 메인 + `image-generator`) | 그린 스크린 크로마키 13종 PNG(`cloud_pcg_0..5`·`city_residential/industrial`·`far_horizon_twilight`·`steam_puff_0..3`) 생성·추출 및 `SkyLayerRenderer` PCG 풀·`ExteriorView` 증기 4f 연동, 3440px·2배 확대 검수·경고 0 |
| 51 | 11-29 | [외부 주행 뷰 단일 진실 소스 선로 투영(`TrackProjection`) 리팩터링](2026-11-29_외부뷰-단일진실소스-선로투영-리팩터링.md) | Gemini(Antigravity 메인) | 이중 상태 머신(`ArrivalSequence`/`ArrivalPreview`) 및 65% 가드 제거 → Core `DistanceProgress` 순수 투영 + C¹ S-커브 가감속(`TrackProjection`) 도입, `ExteriorView.cs` 916→783줄 단순화, `TrackProjectionTests` 9개 추가·총 288/288 PASS·경고 0 |
| 52 | 11-29 | [콘텐츠 확장 대비 구조 개편·5분/1.5h 페이싱 재조정 및 0구간 신규 3×3 스토리](2026-11-29_콘텐츠-확장-구조-개편과-0구간-스토리-페이싱-재조정.md) | Gemini(Antigravity 메인) + Claude Opus 교차 검토(11회차) | 자원 실측(CPU 0.13%·RAM 343MB) + SRP 재분석 + Claude 검토 20건 반영(18 즉시·2 오너 결정 1-A/2-A): `Main.Persistence` 3파일 분리·다장 로더·`portraitKey`·`BiomeTheme`·`루카→브람` 전수 개명·0구간 5분/1.5h 3×3 스토리(B'안) 및 도감 개편, 288/288 PASS·경고 0 |
| 53 | 11-29 | [뷰 전환 렌더링 3종 정량 비교와 고정 크기 투명 창(`fixed-canvas`) 승격](2026-11-29_뷰-전환-정량-비교와-고정-크기-투명-창.md) | Gemini(Antigravity 메인) + Claude Opus 교차 검토(12·13회차) | Phase A 측정 하네스(`perf_sysmon`/`bench_resize`, 절전 방지·자식 PID 추적) + Phase B `fixed-canvas`(GL 시저 클리핑·0.20초 스르륵·황동 테두리·`cmd.exe` `=` 버그 수정), Claude 검토 18+16건 반영, 3종 본 측정(61회)으로 섬광 59%→0%·`apply_ms` 6배 단축 입증 후 기본 승격, 테스트 288→298·경고 0 |
| 54 | 12-08 | [우클릭 메뉴 재정리 · 확대 뷰 패널 버튼 좌측 이동 · 태엽 소녀 일상 대화 추가](2026-12-08_우클릭-메뉴-정리-확대뷰-좌측-배치-일상-대화.md) | Gemini(Antigravity 메인) + Claude Opus 교차 검토(14회차) | 우클릭 메뉴 6그룹 재정리, 확대 뷰 `[◀ 패널]` 좌상단 이동·힌트 갱신, 감정 해금 전/후 분리 일상 대화(`GirlChatCatalog`·`girl_chat.json` 42종·4곳 진입 경로), Claude 검토 14건 중 12건 반영·2건 보류/미반영, 테스트 298→305·경고 0 |
| 55 | 12-08 | [전조등·열차 생동감 개선, 장기 콘텐츠 5종 설계(Claude 15회차 검토) 및 단위 1 구현](2026-12-08_전조등-열차-생동감-및-장기-콘텐츠-단위1.md) | Gemini(Antigravity 메인) + Claude Opus 교차 검토(15회차) | 3계층 전조등·4량 스프라이트 좌표 기반 전용 동적 애니메이션(`ExteriorView.Effects.cs`), `COMPANION_CONTENT_TECH.md` 5종 설계 + Claude 검토 18건 전량 반영(D-C1~D-C3 확정), 단위 1(스키마 v2·`CompanionGate`·`FocusTimer`·`DailyStatsTracker`·`FocusTimerChip`·`ResourceTab` 리포트) 구현, 테스트 305→311·경고 0 |
| 56 | 12-08 | [장기 방치 동반자 콘텐츠 단위 2~5 완결 (`A-3`, `A-1`, `C-6`, `B-5`)](2026-12-08_장기-콘텐츠-단위2~5.md) | Gemini(Antigravity 메인) | 단위 2(`ambient_chatter.json` 29종·`AmbientChatterScheduler`·`MiniChatterBubble`), 단위 3(`AtmosphereDirector` 4구간 전 층 틴트·`WeatherDirector`·빗소리 ASMR·`--dev-time`/`--dev-weather`), 단위 4(`PostcardCatalog` 4종·`RareSightingDirector`·`CodexTab` 엽서 필터), 단위 5(`MusicBoxCatalog` 금화 전용·오르골 루프 3곡·2플레이어 크로스페이드·`SoundPanel` 주크박스) 전량 구현, 테스트 311→328·경고 0 |
| 57 | 12-08 | [희귀 날씨·풍경 pixelfx 스프라이트 시트 리디자인](2026-12-08_희귀-날씨-풍경-pixelfx-시트-리디자인.md) | Claude(Opus 5.5 메인) + Opus 서브에이전트 4개(효과 제작) | 날씨 3종·풍경 4종을 코드 도형에서 pixelfx 시트 15장으로 교체(`tools/pixelfx/`·`PixelFxSheet`), 유성·불꽃을 도시 실루엣 뒤로, 반딧불이 타일 반복을 보고 개체 배치로 전환, `--dev-capture` 추가, 328/328·Godot 스모크 4/4·경고 0, 오너 실기 대기 |
| 58 | 12-09 | [희귀 효과 실기 피드백 수정·성능 측정·구조 검토](2026-12-09_희귀-효과-실기-피드백-성능-구조-검토.md) | Claude(Opus 5.5 메인) + Opus 서브에이전트 1개(구조 채점) | 중간 뷰 풍경·날씨 정지 수정, 일반·중간 뷰는 유성·불꽃을 실루엣 앞 창 위쪽 띠에, 비·불꽃 프레임 저하 없음을 측정으로 확인하고 불꽃 첫 디코드 끊김만 제거, 구조 5.6/10·지적 15건 중 7건 반영, 328/328·Godot 스모크 4/4·경고 0, 오너 실기 재확인 대기 |
| 59 | 12-09 | [희귀 효과 순수 레이아웃 개편 · 중간 뷰 자동 실행 · 지속 콘텐츠 리서치](2026-12-09_희귀-효과-구조-개편-중간뷰-자동실행-리서치.md) | Gemini(Neon Orchestrator 메인) + Claude(Opus 5.5 워커) + `flash_lite` 2개(리서치) | Core 순수 배치 분리(`WeatherFxLayout`·`SightingFxLayout`) 및 58번 보류 7건·클로저 해소, Godot 4.7 음수 너비 반전 실측, `--dev-start-view=medium`·`medium-start` 스모크·`FlipX` 컬링 보강, 방치형·데스크탑 프렌드 리서치 병렬 종합, 358/358·Godot 스모크 5/5·경고 0 |
| 60 | 12-09 | [동반자 v2 설계 및 Claude Opus 5.5 high 16회차 교차 검토](2026-12-09_동반자-v2-설계-및-claude-opus-high-교차-검토.md) | Gemini(Neon Orchestrator 메인) + Claude(Opus 5.5 high 검토) | 기상 조율기·5채널 ASMR·90분 하루 주기·포모도로 5분 점진 보상·간이 메모/선택지 대화·단편 승객 퀘스트·14종 스탬프·신규 pixelfx 설계(`COMPANION_V2_TECH.md` v0.2), Claude 16회차 검토 28건(높음 5·중간 13·낮음 10) 전수 처리(반영 25·오너 결정 3) 및 대본 검토·`Opus 5.5 high` 규칙 반영 |
| 61 | 12-09 | [동반자 v2 단위 ① 구현 · Gemini 대사 · Claude 17회차 대사 검토](2026-12-09_동반자-v2-단위1-메모-선택지-대화-스탬프.md) | Claude(Opus 5.5 메인 + Opus 5.5 high 구현 워커 + Opus 검토 서브 에이전트) + Gemini(Neon Medium 대사 워커) | 세이브 v3 선행 정의·간이 메모·포그라운드/IME·선택지 대화·평생 통계·스탬프 14종(개방 9), 대사 12+14종 Gemini 작성, Claude 17회차 29건(높음 4·중간 13·낮음 12) 전부 반영(코드 1건 포함), 데이터 17·시뮬레이션 444·Godot 6 PASS |
| 62 | 12-09 | [동반자 v2 단위 ② 구현 · Gemini 교차 검토 11회차](2026-12-09_동반자-v2-단위2-기상조율기-90분주기-ASMR-포모도로보상.md) | Gemini(Neon Orchestrator 메인) + Claude(Opus 5.5 high 구현 워커) | 90분 하루 주기·기상 조율기 기본 3종(`TankHours` 2h/3분 정차)·포모도로 5분 점진 보상(50분 상한)·5채널 ASMR 믹서·시뮬레이터 `--companion`/GDD 갱신, 5시간 한도 인계 후 재개 완료, Gemini 검토 11회차 3건(720p 가림 클램프 등) 반영, 데이터 17·시뮬레이션 494 = 511·Godot 6 PASS |
| 63 | 12-09 | [동반자 v2 단위 ③ 구현 · 대사 12종(Claude 18회차) · Gemini 교차 검토 12회차](2026-12-09_동반자-v2-단위3-단편-승객-퀘스트-팝업.md) | Gemini(Neon Orchestrator 메인) + Claude(Opus 5.5 high 구현·검토 워커) | 단편 승객 퀘스트 5유형(`D-V2-1` A안)·우측 도킹 팝업·4슬롯 중재·3뷰 배지·이야기 `[승객 의뢰]` 완독·`quest_1`/`quest_5` 스탬프(12/14 개방), 정식 대사 12종 Claude 18회차 14건 반영(`[초안]` 0건), Gemini 12회차 3건(일반 바 여는 버튼 겹침 숨김 등) 반영, 데이터 19·시뮬레이션 518 = 537·Godot 6 PASS |
| 64 | 12-09 | [동반자 v2 단위 ④ 구현 · 관찰 대사 9종(Claude 19회차) · Gemini 교차 검토 13회차](2026-12-09_동반자-v2-단위4-신규-pixelfx-변종-조율기-관찰대화.md) | Gemini(Neon Orchestrator 메인) + Claude(Opus 5.5 high 구현·검토 워커) | 신규 `pixelfx` 4종+변종 7시트(총 28시트)·조율기 6종·3조건 복합 유인·도감 단서·관찰 대화 9종·스탬프 14/14 개방(동반자 v2 전체 완료), Claude 19회차 13건 반영(`[초안]` 0건), Gemini 13회차 3건(타 기상 전환 에지 등) 반영, 데이터 20·시뮬레이션 558 = 578·Godot 6 PASS |
| 65 | 12-21 | [동반자 v2 오너 실기 피드백 반영 및 우클릭 메뉴 심플화](2026-12-21_동반자-v2-실기-피드백-반영.md) | Gemini(Neon Medium 메인) | `OWNER_CHECK_COMPANION_V2` 7영역 전량 반영(A1 메모 6건·B4 하루 주기 배속·C1 문구 제거·D1 하늘 안개 `steam_mist_sky` 추가 및 비 30fps 재설계·D3 오로라/풍경 고정 고도·D4 도감 `HintBar`/중복 툴팁 제거·우클릭 메뉴 4그룹 라디오 통일) + 열린 항목 5건 유지 확정, 데이터 20·시뮬레이션 558·Godot 6/6 PASS·경고 0 |
| 66 | 12-22 | [객실 내부 아트 v2 적용 및 승무원 배지 폭 보정](2026-12-22_객실-내부-아트-v2-적용.md) | Gemini(Neon 메인) | 오너 Nano Banana 3 생성 4구역 무인 단면(`2000×1125`) 원본 보관·`960×540` `_v2` PNG 전환·`ArtAssets.LoadInteriorCar` 연결·`InteriorView` 승무원 배지 동적 폭 보정, `--dev-shot=tuner` 실기 검수, 데이터 20·시뮬레이션 558·경고 0 |
| 67 | 12-22 | [객실 내부 확대 UI(`RoomDetailOverlay`) MVP 및 외부 열차 호버 테두리](2026-12-22_객실-내부-확대-ui-mvp-구현.md) | Gemini(Neon 메인) | 오너 의도 정정 반영: `[구역 상세]` v1 투명 크롭 복구 + `RoomDetailOverlay.tscn` 신규 Control 모달(v2 16:9 풀컷·구역 전환·`Esc`/바깥 클릭) + 외부 열차 칸 호버 브래킷/클릭 연동, 데이터 20·시뮬레이션 558·경고 0 |
| 68 | 12-22 | [UI 정보 절제 규칙 등록 및 전체 UI 조작 힌트 정리](2026-12-22_ui-정보-절제-규칙-및-힌트-정리.md) | Gemini(Neon 메인) | `AGENTS.md` 조작 힌트 금지 규칙 명문화 + 8개 UI 장면 과잉 힌트·중복 설명 일괄 정리 + 자원 패널 통일 시안 A~D HTML 목업 제시, 데이터 20·시뮬레이션 558·경고 0 |
| 69 | 12-22 | [통합 별도 팝업 전환 및 4탭 슬림 허브 개편](2026-12-22_통합-팝업-전환-및-4탭-허브-개편.md) | Gemini(Neon 메인) | 오프닝·감정 조율 컷신·자원 패널·객실 내부 UI 4종 중앙 별도 팝업 통일 + `Main.PopupGuard.cs`(바깥/타 앱 클릭 닫기, 강제 컷신 예외) + `ExpandedShell` 11→5버튼 4탭 허브(`[열차/자원/승무원/기록]`, 하위 `[일지/도감/스탬프]`), 데이터 20·시뮬레이션 558·Godot 6/6 PASS·경고 0 |
| 70 | 12-23 | [UI 가독성 · 정보 절제 · 일반 뷰 독립 팝업 · 좌측 동선 통일](2026-12-23_ui-가독성-정보절제-좌측동선-정비.md) | Gemini(Neon 메인) | 오너 8장 주석 피드백 전수 반영: `HoverTooltipPanel` 16px 격자 스냅 복구, 6개 탭 중복 정보 삭제·잘림/겹침 해소, 일반 뷰 `패널` 버튼 독립 팝업 오픈(뷰 유지), 대화·새 대화·메모·말풍선 좌측 시선 통일 + 확대 뷰 좌측 상단 `메모` 버튼 추가, 데이터 20·시뮬레이션 558·Godot 6/6 PASS·경고 0 |
| 71 | 12-24 | [자원 · 경제 수치 정수 스케일 전수 전환](2026-12-24_자원-경제-수치-정수-스케일-전환.md) | Gemini(Neon 메인) | 연료 ×100·톱니 ×100·금화 ×1000 정수 스케일 전수 적용(도달 시간 100% 보존), 게임 UI 전수 `:N0` 통일, GDD 4.4.11·시뮬레이터 기준 갱신, 영향 테스트 32건 수정 + `EconomyIntegerScaleTests` 5건 신설, 데이터 20·시뮬레이션 563·Godot 6/6 PASS·경고 0 |

## 원자료 위치(복원에 쓴 것)
- git: `git log --all` (브랜치 `main`, `tunde02/phase-3a`, `tunde02/phase-3b`, `tunde02/analyze-rail`, `design/economy-and-biomes`)
- 문서: `docs/GDD.md`, `docs/PHASE1_TECH.md` 10절, `docs/PHASE2_TECH.md` 7절, `docs/PHASE3_TECH.md` 6·7절(`tunde02/phase-3b`), `docs/PHASE3B2_TECH.md` 13~15절, `docs/VIEW_RENDER_STUDY.md`, `docs/HANDOFF.md`, `AGENTS.md`
- Claude Code 대화 기록: `~/.claude/projects/` 아래 `C--Users-JSH-Documents-Workspace-project-rail`, `…-phase-3a`, `…-phase-3b`, `C--Users-JSH--orca-bots-rail`
- Antigravity IDE 기록: `~/.gemini/antigravity/brain/<대화 ID>/.system_generated/logs/transcript.jsonl`
- Antigravity CLI(`agy`) 기록: `~/.gemini/antigravity-cli/conversations/<대화 ID>.db`(SQLite, 단계별 protobuf), 봇 작업 파일 `~/.gemini/antigravity-cli/brain/6b1d17f4-…/scratch/`
- Orca가 띄운 Antigravity 워커 기록: `%APPDATA%/orca/antigravity-chat/antigravity-acp/brain/`
- Orca 첨부(교차 검토 보고서 원문): `%APPDATA%/orca/agent-session-attachments/`
- 저장소 안 스크린샷·워커 보고서: `docs/ai-log/assets/<작업명>/`(예: `phase-3c/`, `oop-analysis/`, `test-review/`)

## 확인하지 못한 원자료
- **2026-11-24 낮(약 10:10~17:37 KST)의 대화 기록**: 경제 보강(`d380855`), 작업 규칙(`5525320`~`497ccbf`), 캐릭터·열차 시안(`c02f958`~`575d614`), Phase 1 첫 구현(`b89bd9f`~`13bde6d`)이 이 시간대에 있다. `docs/HANDOFF.md`(`13bde6d`)가 "실행 환경을 옮기기 전에 남긴 기록"이라 밝히듯 이전 실행 환경에서 한 작업으로 보이며, 이 PC에서는 대화 기록을 찾지 못했다. 해당 기록은 커밋 본문과 문서만으로 복원했다.
- Gemini 경제 검토 2회(22건·28건)의 항목별 반영/기각 수: 반영 결과는 GDD에 녹아 있으나 항목별 처리표가 남아 있지 않다.
