# Phase 3D ② — `ZonePresentation` 통합 (C3, 동작 변경 없음)

## 작업 범위
- 만든 것:
  - `game/ZonePresentation.cs` 신설: `ZoneLook`(이름·짧은 이름·용어집 키·강조색·외부 차체/지붕/창문·실내 벽/조명/외벽 팔레트, `InteriorLightWithBuff`)과 `TrainSkin`(`TwilightDefault`, `Active`).
  - 7개 파일의 중복 구역 이름·강조색·팔레트 제거 및 `TrainSkin.Active` 참조로 통합: `game/UiStyle.cs`, `game/Main.cs`, `game/Main.Draw.cs`, `game/ResourceView.cs`, `game/InteriorView.cs`, `game/InteriorView.Tooltip.cs`, `game/ExteriorView.cs`.
  - 설계 원칙(OOP C3, `docs/PHASE3D_TECH.md` 3절)에 따라 실내 소품 그리기 switch(`InteriorView.cs`)는 유지했고, 오너 확인 항목인 구역 이름 표기 통일(`"여관/객차"` vs `"여관 / 객차"` vs `"여관"`)은 임의로 바꾸지 않고 기존 표기를 그대로 유지했다.
- 관련 커밋·브랜치: `main` (Phase 3D ② 커밋)
- 관련 문서: `docs/PHASE3D_TECH.md` 3절, `docs/ai-log/assets/oop-analysis/oop_solid_analysis.md` C3

## 의도
- GDD 6.1("스킨은 칸별 색 조합을 통째로 바꾼다") 대비와 4곳에 흩어진 구역 이름·색 중복 제거.
- 저장·복구(3D-1a) 구현 전에 작은 무동작 리팩터링 단위로 분리해 커밋을 깔끔하게 유지.

## 방식
- Gemini(Antigravity 메인 에이전트)가 직접 구현·검증(작은 S 규모 무동작 리팩터링, 교차 검토 생략).
- `--dev-shot=tuner|party`로 실제 Godot 렌더링 결과를 캡처(`docs/ai-log/assets/phase-3d-2-zone-presentation/`)해 직접 시각 확인.

## 지시문 — 원문
<details><summary>원문 펼치기</summary>

(2026-11-27 21:35 KST, 오너 지시)
> 바로 진행

</details>

## 지시문 — 요지
- Phase 3E ④ 완료 직후, 다음 단계인 Phase 3D 단위 ②(`ZonePresentation`)를 바로 진행한다.

## 결과
- `game/ZonePresentation.cs` 1개 추가, 7개 게임 파일 정리.
- `.\tools\run_checks.ps1`: ① 데이터 9/9 PASS, ② 시뮬레이션 238/238 PASS(총 247/247), 게임 빌드 경고 0 PASS, 경제 시뮬레이터 = 기준 출력 PASS.
- `--dev-shot=tuner|party` 캡처(`docs/ai-log/assets/phase-3d-2-zone-presentation/tuner.png`, `party.png`) 정상 출력 확인.

## 사람의 판단
- 구역 이름 표기 통일안: **A안 채택** (넓은 화면 `여관/객차` `Name` 통일, 좁은 일반 바 `여관` `ShortName` 유지). 오너 원문: *"2. 확인 요청 - 여관 구역 이름 표기 통일 A안으로 해줘."*
- 같은 시각 Phase 3E ③·④ 실기 피드백(선실 5개당 그림 칸 +1 OK, 기관실 선실 증설 버튼 숨김, 효율=금화만 / 선실=금화+톱니 / 정류장 톱니 판매)도 함께 반영했다.

## 클라이언트 개발 관점 포인트
1. **데이터 테이블 패턴으로 스킨 교체 대비**: 구역별 클래스를 늘리지 않고 `ZoneType` 인덱스로 접근하는 불변 `ZoneLook` + `TrainSkin.Active` 표로 모아, 추후 바이옴 스킨 추가 시 표 인스턴스 교체만으로 외부 차체·실내 단면·UI 강조색이 일괄 반영된다.
2. **배치 파일 인자 분리 주의**: Windows `cmd` 배치(`run.cmd`)에서 `--dev-shot=tuner`의 `=`가 인자 구분자로 잘리는 문제를 확인해, 자동 캡처 시 Godot 실행 파일을 직접 호출하도록 정리했다.
