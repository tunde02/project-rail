# project-rail 희귀 날씨·풍경 pixelfx 효과 공통 계약

게임: 스팀펑크 도트 데스크탑 방치형(Godot). 화면은 가로로 긴 띠(예: 3440x792), 밤·황혼 하늘 아래 보랏빛 도시 실루엣과 석조 고가선 위 증기기관차. 효과는 pixelfx로 만든 뒤 **투명 스프라이트 시트**로 구워 게임이 프레임을 그린다.

## 작업 방법
0. pixelfx 상류 버전은 `patch-gg/pixelfx` **0.3.1**에 맞춘다(`.agents/skills/pixelfx/package.json`의 `version`, `tools/pixelfx/fx.mjs`의 `EXPECTED_PIXELFX_VERSION`). 다르면 `fx.mjs`가 경고한다.
1. 먼저 읽기: `.agents/skills/pixelfx/SKILL.md`, `.agents/skills/pixelfx/docs/AUTHORING.md`, 그리고 참고할 기존 효과(아래 각 효과에 적음, `.agents/skills/pixelfx/src/fx/...`).
2. 원본은 저장소 `tools/pixelfx/fx/rail/<name>.js`에 쓴다. 렌더링 때 `.agents/skills/pixelfx/src/fx/rail/`로 복사되므로 import는 `../../core/index.js`, `../weather/_lib.js`처럼 그 위치 기준 상대 경로로 쓴다.
3. 저장소 루트에서 `node tools/pixelfx/fx.mjs render <name>` (옵션: `--all`, `--mp4`, `--opts '{...}'`, `--bg dark|sky|none`) → `.agents/skills/pixelfx/records/rail/<name>/contact.png`를 이미지로 열어 본다. `node tools/pixelfx/fx.mjs check <name>`이 깨끗이 통과해야 한다.
4. SKILL.md의 "Look, judge, fix"를 최소 3회 이상. 까다로운 도트 아티스트처럼 판단한다. 1배 크기에서 읽히는지, 실루엣·광원 방향(왼쪽 위 밝음)·색 단계(부드러운 그라데이션 금지, 빛 버퍼에서만 부드러움)·잡티를 본다.
5. 다른 파일(게임 코드, pixelfx 체크아웃의 다른 파일, `tools/pixelfx/fx.mjs`)은 고치지 않는다. 커밋하지 않는다. `Math.random` 금지.

## 게임 쪽 조건 (모든 효과 공통)
- **배경을 칠하지 않는다.** 하늘·안개 바탕·바닥·풀 같은 배경 채우기 없이 효과 자체만. 시트는 투명이고 게임 장면 위에 얹힌다.
- 도트 1칸 = 화면 2px로 그린다(정수 배율, 최근접 필터). 크기 감은 그 기준으로 잡는다.
- 장면 색: 밤하늘 남보라(#141428~#3a2c5a), 도시 실루엣 자주·장밋빛, 창문 호박색 불빛, 황동 장식. 효과 색은 이 장면에 어울리게(차갑게 튀는 원색 금지).
- 빛(light 버퍼)은 어두운 장면 위에서 가산처럼 보인다. 과하면 뿌옇게 번지니 k 0.2~0.5 정도로 절제.
- 시트 메모리 = 프레임 수 x 프레임 크기 x 4바이트. 각 효과에 적힌 크기·길이를 넘기지 않는다.
- 보고: 만든 파일, 최종 meta(size, origin, duration, loop), 남은 약점, contact.png 경로를 짧게.
