<div align="center">

<!-- 📸 [미디어 요청 #1] 히어로 배너 이미지 (docs/readme-assets/hero_banner.png) -->
<img src="docs/readme-assets/hero_banner.png" alt="DesktopRail: Clockwork 히어로 배너" width="100%" />

# 🚂 DesktopRail: Clockwork

**작업표시줄 위를 달리는 스팀펑크 도트 데스크탑 동반자 · 서사 어드벤처**

> *"지하 벙커에서 나온 괴짜 천재 과학자가 조악한 증기 열차를 만들어,*  
> *감정이 없는 태엽 소녀에게 감정을 불어넣기 위한 부품과 재료를 찾아 '대정지' 이후의 세계를 여행한다."*

[![Engine](https://img.shields.io/badge/Godot-4.7.2_.NET_(Compatibility)-478CBF?style=for-the-badge&logo=godotengine&logoColor=white)](https://godotengine.org/)
[![Language](https://img.shields.io/badge/C%23-.NET_8%2B-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows_10%2F11-0078D6?style=for-the-badge&logo=windows&logoColor=white)](#)
[![Tests](https://img.shields.io/badge/xUnit-298_Passed_%2B_4_Smoke-2EA44F?style=for-the-badge)](#5-데이터-드리븐-경제-시뮬레이터--품질-보증-체계)
[![Warnings](https://img.shields.io/badge/Build_Warnings-0-brightgreen?style=for-the-badge)](#-실행-및-검증)

[게임 소개](#-게임에-대해-about-this-game) · [등장인물](#-등장인물) · [조작법](#-조작법--뷰-모드) · [아키텍처 & 클래스 설계](#-아키텍처--클래스-설계) · [핵심 기술 구현](#-핵심-기술-구현--트러블슈팅) · [실행 및 검증](#-실행-및-검증)

</div>

---

## 📋 게임 정보

| 항목 | 내용 |
|---|---|
| **장르** | 데스크탑 방치형 동반자 (Desktop Companion Idle) · 서사 어드벤처 |
| **플랫폼 / OS** | Windows 10 / 11 (작업표시줄 상단 도킹 오버레이) |
| **엔진 / 언어** | Godot 4.7.2 .NET (Compatibility 렌더러) · C# · Win32 P/Invoke |
| **개발 규모** | 1인 개발 포트폴리오 프로젝트 (수직 슬라이스 0구간 — 첫 감정 「기쁨」 해금 완결) |
| **핵심 특징** | 전역 키보드 연동 무작위 버프 · 4단계 휠클릭 뷰 순환 · 6층 패럴랙스 · 옴니버스 승객 서사 |

---

## 🎮 게임에 대해 (About This Game)

<!-- 🎬 [미디어 요청 #2] 트레일러 / 플레이 하이라이트 영상 또는 대표 GIF -->
<div align="center">
  <img src="docs/readme-assets/gameplay_overview.gif" alt="데스크탑 작업 중 하단에서 달리는 열차 플레이 영상" width="100%" />
  <br />
  <sub>▲ 평소 코딩·문서 작업·웹서핑을 방해하지 않고, 작업표시줄 위에서 조용히 달리는 스팀펑크 열차</sub>
</div>

<br />

### 1. ⌨️ 당신의 타이핑이 증기압이 됩니다 — 비침습 키보드 버프

평소처럼 코딩하거나 문서를 작성하고 채팅을 치기만 하세요. 억지 연타나 클릭을 강요하지 않습니다.  
키를 누를 때마다 열차의 **4대 핵심 구역 중 하나에 1/4 확률로 균등하게 버프**가 채워지며(구역당 최대 40타, **×1.5 가속**), 마지막 입력 후 5초 유지·3초 감쇠로 자연스럽게 스펙트럼이 출렁입니다.

> 🔒 **프라이버시 우선 설계**: 어떤 글자를 입력했는지(비밀번호·채팅 내용 등)는 절대 기록하지 않으며, OS Raw Input에서 물리 키 입력 카운트만 집계합니다. 키를 누르지 않고 켜두기만 해도 100% 기본 속도로 온전히 진행됩니다.

<div align="center">
  <!-- 📸 [미디어 요청 #3] 타이핑 버프 스펙트럼 반응 GIF -->
  <img src="docs/readme-assets/feature_typing_buff.gif" alt="키보드 입력에 반응하는 4구역 스펙트럼 게이지와 증기 가속" width="90%" />
</div>

| 구역 | 아이콘 | 역할 | 키보드 버프 효과 (최대 ×1.5) |
|---|:---:|---|---|
| **기관실** | <img src="game/assets/art/icons/zone_engine.png" width="32" /> | 연료를 태워 증기압과 주행 속도 생성 | 주행 속도 가속 |
| **연료실** | <img src="game/assets/art/icons/fuel.png" width="32" /> | 석탄 연료 자동 채굴·공급 | 연료 생산 가속 |
| **여관 / 객차** | <img src="game/assets/art/icons/zone_inn.png" width="32" /> | 승객 수용 및 정차 시 운임(금화) 수익 | 운임(금화) 수익 가속 |
| **공방 / 정비실** | <img src="game/assets/art/icons/zone_workshop.png" width="32" /> | 설비 확장 및 조율용 톱니 제작 | 톱니 제작 가속 |

---

### 2. 🖥️ 작업 흐름에 맞춰 변신하는 4단계 뷰 순환

창 위 어디서든 **마우스 휠클릭** 한 번으로 작업 집중도에 맞는 크기로 즉시 전환됩니다.  
고정 크기 투명 캔버스와 스르륵 클리핑 전환으로, 뷰를 바꿀 때 화면 깜빡임이나 작업 포커스 빼앗김이 전혀 없습니다.

<div align="center">
  <!-- 📸 [미디어 요청 #4] 4단계 뷰 순환 GIF -->
  <img src="docs/readme-assets/feature_view_cycle.gif" alt="일반 바 → 확장 뷰 → 최소화 미니 탭 → 중간 뷰 4단계 순환" width="90%" />
</div>

- **일반 바 (Docked Bar, 높이 18%)**: 작업표시줄 위에 도킹되어 달리는 열차와 좌측 컴팩트 HUD를 상시 감상.
- **확장 뷰 (Expanded, 높이 40~60% 가변)**: **5개 관리·서사 탭**(구역 상세 · 일지 · 승무원 · 자원 효율 · 도감) 또는 HUD 없는 순수 **외부 전경 감상 모드**.
- **최소화 미니 탭 (`208×64dp`)**: 화면 어디든 드래그해 붙여두는 초소형 위젯. 4구역 스펙트럼, 다음 역 진행 막대, 핵심 자원을 한눈에 확인.
- **중간 뷰 (`480×196dp`)**: 기관차 앞부분과 황혼 역명판, 기차 앞 여백의 말풍선 알림을 아담하게 띄워 두는 드래그 가능 창.

---

### 3. 🌆 6층 패럴랙스와 살아 숨 쉬는 스팀펑크 도트 연출

<div align="center">
  <!-- 📸 [미디어 요청 #5] 정류장 접근·감속 정차 및 바퀴/증기 연출 GIF -->
  <img src="docs/readme-assets/feature_station_arrival.gif" alt="황혼 바이옴 6층 패럴랙스와 정류장 감속 정차 시퀀스" width="90%" />
</div>

- **6층 패럴랙스 & PCG 구름/도시 조합**: 3겹 황혼 산맥, 수도교·비행선, 주택가/공장 지구, 모듈러 도트 구름이 열차 속도에 맞춰 깊이감 있게 흐릅니다.
- **물리 동기화 바퀴 & 증기 연출**: 4량 차체 각각의 바퀴 회전 각도를 실제 주행 거리(`scroll / radiusPx`)와 동기화하고, 기관차 사이드로드·크로스헤드 피스톤 왕복과 다프레임 증기 연출을 구현했습니다.
- **단일 진실 소스(`TrackProjection`) 정차 시퀀스**: 원경 역 실루엣 → 이정표 → 원방 신호기 → 가로등 → 창고 → 장내 신호기를 거쳐 승강장에 C¹ S-커브로 부드럽게 감속 정차합니다.

---

### 4. 💬 승객들의 사연과 태엽 소녀의 첫 감정 「기쁨」

열차가 역에 멈출 때마다 각자의 사연을 품은 승객들이 올라탑니다.  
**스토리를 보기 위해 억지로 방치를 방해하지 않습니다.** 정차는 늘 자동 순환하며, 새 이야기가 도착하면 알림으로 조용히 알려 주고, 당신이 원할 때 직접 대화를 열어 읽는 순간 사연이 진행됩니다.

<div align="center">
  <!-- 📸 [미디어 요청 #6] 스토리 말풍선 대화 & 감정 해금 컷신/파티 무대 스크린샷 2장 나란히 -->
  <table>
    <tr>
      <td align="center" width="50%">
        <img src="docs/readme-assets/screenshot_dialogue.png" alt="스토리 말풍선 대화 화면" width="100%" />
        <br /><sub>▲ 승객과의 사연 대화 말풍선</sub>
      </td>
      <td align="center" width="50%">
        <img src="docs/readme-assets/screenshot_joy_party.png" alt="첫 감정 기쁨 해금 생일 파티 무대" width="100%" />
        <br /><sub>▲ 감정 조율 장치와 첫 감정 「기쁨」 해금 무대</sub>
      </td>
    </tr>
  </table>
</div>

---

### 5. 🔧 열차 단면 확장, 승무원 배치, 그리고 소녀의 도감

확장 패널의 5개 탭에서 열차의 4개 구역 단면을 확대·스크롤하며 시설 업그레이드와 선실 증설의 **Before / After** 수치를 즉시 비교하고, 합류한 승무원을 배치하며, 여행 중 모은 물건에 대한 태엽 소녀의 관찰 기록을 **도감(Codex)**에서 펼쳐 볼 수 있습니다.

<div align="center">
  <!-- 📸 [미디어 요청 #7] 확장 패널 탭 (구역 상세 / 도감 / 승무원 등) 스크린샷 2장 -->
  <table>
    <tr>
      <td align="center" width="50%">
        <img src="docs/readme-assets/screenshot_interior_tab.png" alt="확장 패널 구역 상세 단면 뷰" width="100%" />
        <br /><sub>▲ 구역 상세 단면 뷰 & Before/After 업그레이드</sub>
      </td>
      <td align="center" width="50%">
        <img src="docs/readme-assets/screenshot_codex_tab.png" alt="태엽 소녀의 관찰 도감 탭" width="100%" />
        <br /><sub>▲ 태엽 소녀의 관찰 기록이 쌓이는 도감 (Codex)</sub>
      </td>
    </tr>
  </table>
</div>

---

## 👥 등장인물

| 초상화 | 이름 / 역할 | 소개 |
|:---:|---|---|
| <img src="game/assets/art/portraits/scientist.png" width="72" /> | **과학자** *(주인공)* | 지하 벙커에서 고철을 엮어 증기 열차를 만든 괴짜 천재. 투박하고 무심해 보이지만, 소녀에게 감정을 선물하기 위해 묵묵히 선로 위로 나선다. |
| <img src="game/assets/art/portraits/girl_neutral.png" width="72" /> <img src="game/assets/art/portraits/girl_smile.png" width="72" /> | **태엽 소녀** *(동반자)* | 감정을 알지 못한 채 깨어난 기계 소녀. 승객들의 사연과 물건을 관찰하며 도감에 기록하고, 0구간 끝에서 첫 감정 **「기쁨」**을 마주한다. |
| <img src="game/assets/art/portraits/bram.png" width="72" /> | **브람** *(첫 고정 승무원)* | 0구간에서 만나 합류하는 베테랑 기관사. 열차 구역에 배치되어 자동화 효율을 끌어올린다. |
| <img src="game/assets/art/portraits/clara.png" width="72" /> <img src="game/assets/art/portraits/marta.png" width="72" /> | **클라라 · 테오 · 마르타** *(0구간 사연 승객)* | 황혼 선로에서 만나는 옴니버스 승객들. 각자의 사연을 배웅하며 남긴 기억과 재료가 감정 조율의 열쇠가 된다. |

---

## 🕹️ 조작법 & 뷰 모드

| 입력 | 동작 |
|---|---|
| **아무 키나 타이핑** *(백그라운드 포함)* | 4대 구역 중 무작위 1개 버프 게이지 +1타 (최대 ×1.5 가속) |
| **창 위 마우스 휠클릭** | 4단계 뷰 순환 (`일반 바` → `확장 뷰` → `최소화 미니 탭` → `중간 뷰` → `일반 바`) |
| **우클릭** | 뷰 전환 · 창 높이(40~60%) · 머무르기 · 사운드 슬라이더 · 종료 컨텍스트 메뉴 |
| **미니 탭 / 중간 뷰 드래그** | 원하는 모니터·위치로 자유 이동 (재실행 시 위치 자동 복원) |
| **시스템 트레이 아이콘** | 창 열기/접기 · 외부 전경 모드 · 항상 위 · Windows 자동 실행 · 3채널(ASMR/BGM/SFX) 음량 제어 |

---

<br />

# 🏗️ 아키텍처 & 클래스 설계

> 이 프로젝트는 **엔진 비의존 코어 로직**, **OS 네이티브 P/Invoke**, **Godot 렌더링/UI 계층**을 엄격하게 분리한 **3계층 Clean Architecture**로 설계되었습니다.  
> 모든 경제·운행·서사·저장·뷰 정책 로직은 Godot 런타임 없이 순수 .NET(`DesktopRail.Core`)에서 단위 테스트와 시뮬레이션이 가능합니다.

## 1. 계층 의존성 및 모듈 구조

```mermaid
flowchart TB
    subgraph Game["DesktopRail.Game (Godot 4.7.2 .NET)"]
        Main["Main : Node2D<br/>(14개 역할별 partial class)"]
        Views["2D 렌더러<br/>ExteriorView · InteriorView · SkyLayerRenderer<br/>TrainWheelAnimator · CelebrationStage"]
        UI["16개 Control UI 장면 (.tscn)<br/>CompactHud · ExpandedShell · 5 Tabs · MiniTab · MediumOverlay ..."]
        Audio["AudioController : Node"]
        SaveImpl["UserDirSaveStore : ISaveStore"]
    end

    subgraph Win["DesktopRail.Windows (Win32 P/Invoke)"]
        Listener["DesktopListener : IDisposable<br/>(Raw Input · WM_QUERYENDSESSION)"]
        WinStyle["WindowStyles · Taskbar · Autostart"]
        Probe["ScreenStripProbe : IDisposable"]
    end

    subgraph Core["DesktopRail.Core (순수 .NET · 엔진 비의존)"]
        Session["GameSession (Facade)"]
        Sim["TrainSimulation : IStoryHost"]
        Story["StoryEngine"]
        Codex["CodexCatalog"]
        Persist["SaveRepository · AutosavePolicy<br/>SessionEndCoordinator"]
        Policy["TrackProjection · FixedCanvasPolicy<br/>ViewCycle · MiniTabPlacement · AudioLogic"]
        IHost["«interface» IStoryHost"]
        IStore["«interface» ISaveStore"]
    end

    Game --> Core
    Game --> Win
    SaveImpl -.->|implements| IStore
    Sim -.->|implements| IHost
    Story -->|depends on| IHost
    Persist -->|depends on| IStore
    Main --> Session
    Main --> Listener
```

---

## 2. 핵심 클래스 다이어그램 (상속 · 인터페이스 · 합성)

### A. Core 도메인 모델 (`DesktopRail.Core`)

```mermaid
classDiagram
    direction LR

    class GameSession {
        +TrainSimulation Simulation
        +StoryEngine Story
        +CodexCatalog Codex
        +AudioSettingsSnapshot AudioSettings
        +UiSettingsSnapshot UiSettings
        +CreateNew() GameSession
        +LoadAndSettle() GameSession
        +Step(double dt)
        +BuildSnapshot() SaveGameSnapshot
    }

    class IStoryHost {
        <<interface>>
        +int Section
        +int SectionStops
        +double Gears
        +CanSpendGears(double) bool
        +SpendGears(double) SpendResult
        +AddCrew(...) bool
        +AdvanceSection() bool
    }

    class TrainSimulation {
        <<partial>>
        +ZoneState[] Zones
        +BuffSet Buffs
        +TrainMotionState MotionState
        +Step(double dt)
        +UpgradeZone(ZoneType)
        +AddCabin(ZoneType)
        +SettleOffline(double seconds)
    }

    class ZoneState {
        +ZoneType Zone
        +int Level
        +int Cabins
        +int VisualCarCount
    }

    class CrewRoster {
        <<internal>>
        +List~CrewMember~ Members
        +Assign(string id, ZoneType zone)
        +GetZoneBonus(ZoneType) double
    }

    class BuffSet {
        +BuffGauge[4] Gauges
        +OnCountedKey() ZoneType
        +Touch()
        +Step(double dt)
    }

    class StoryEngine {
        <<partial>>
        +IReadOnlyList~StoryChapterData~ Chapters
        +OnStationArrived(IStoryHost)
        +ConfirmEntry(string id, IStoryHost)
        +TryUnlockEmotion(IStoryHost)
    }

    class ISaveStore {
        <<interface>>
        +ReadText() string?
        +WriteAtomic(string json)
    }

    class SaveRepository {
        -ISaveStore _store
        +Load() SaveLoadResult
        +Save(SaveGameSnapshot)
    }

    class UserDirSaveStore {
        <<DesktopRail.Game>>
        +ReadText() string?
        +WriteAtomic(string json)
    }

    GameSession *-- TrainSimulation
    GameSession *-- StoryEngine
    GameSession *-- CodexCatalog
    TrainSimulation ..|> IStoryHost : implements
    TrainSimulation *-- "4" ZoneState
    TrainSimulation *-- CrewRoster
    TrainSimulation *-- BuffSet
    BuffSet *-- "4" BuffGauge
    StoryEngine ..> IStoryHost : uses (DIP)
    SaveRepository o-- ISaveStore
    UserDirSaveStore ..|> ISaveStore : implements
```

### B. Godot 뷰 & Control UI 계층 (`DesktopRail.Game`)

```mermaid
classDiagram
    direction TB

    class Node2D {
        <<Godot>>
    }
    class Node {
        <<Godot>>
    }
    class Control {
        <<Godot>>
    }
    class PanelContainer {
        <<Godot>>
    }

    class Main {
        <<partial: 14 files>>
        +Init / Input / Layout / Draw
        +Window / ControlUi / MiniTab
        +Narrative / Tuner / Menus
        +Persistence / Perf / DevShot
    }

    class AudioController {
        +PlaySfx(string id)
        +SetChannelVolume(AudioChannel, float)
    }

    class ExteriorView {
        +Draw(CanvasItem, ...)
    }
    class SkyLayerRenderer {
        +DrawParallax(CanvasItem, ...)
    }
    class TrainWheelAnimator {
        <<static>>
        +DrawWheelsAndRods(...)
    }
    class InteriorView {
        <<partial>>
        +DrawCutaway(...)
    }
    class CelebrationStage {
        +DrawStage(...)
    }

    class ControlViews["Control UI 14종"] {
        CompactHud / MiniTabPanel / MediumOverlay
        ExpandedShell / InteriorPanel
        JournalTab / CrewTab / ResourceTab / CodexTab
        DialogueBubblePanel / CutscenePanel
        EmotionTunerCard / HoverTooltipPanel / HudOverlays
    }

    class PopupPanels["PanelContainer UI 2종"] {
        OfflineReportBadge
        SoundPanel
    }

    Node2D <|-- Main
    Node <|-- AudioController
    Control <|-- ControlViews
    PanelContainer <|-- PopupPanels

    Main *-- AudioController
    Main *-- ExteriorView
    Main *-- InteriorView
    Main *-- CelebrationStage
    Main o-- ControlViews
    Main o-- PopupPanels
    ExteriorView *-- SkyLayerRenderer
    ExteriorView ..> TrainWheelAnimator : uses
```

---

## 3. 주요 클래스 및 책임 요약

| 계층 | 클래스 / 파일 | 핵심 책임 |
|---|---|---|
| **Core · 세션** | `GameSession` | `TrainSimulation`, `StoryEngine`, `CodexCatalog`, 설정 스냅샷을 단일 경계로 묶는 **Facade**. 이벤트 구독·오프라인 정산·더티 플래그 통합 관리 |
| **Core · 경제/운행** | `TrainSimulation` *(partial 3파일)*, `EconomyRules`, `ZoneState`, `CrewRoster`, `TrainPreviewCalculator` | 실시간 자원 생산·연료 소모·정류장 도착/정차·오프라인 정산·업그레이드/선실 증설 Before/After 미리보기. `SectionDefinition` 단일 불변 표 기반 |
| **Core · 서사/도감** | `StoryEngine` *(partial 3파일)*, `IStoryHost`, `StoryScriptLoader`, `EmotionTunerPanel`, `CodexCatalog` | 다장 JSON 대본 로드, 사연 단계 확인 기반 진행, 핵심 대화 1건 대기열, 감정 조율 상태 머신, 도감 해금 조건 판정 |
| **Core · 입력/버프** | `BuffSet`, `BuffGauge`, `KeyRepeatFilter`, `KeyGroupMap`, `StrokeCounter`, `InputMinuteLog` | OS 키 반복 필터링, 1/4 무작위 구역 분배, 공용 5초 유지 + 3초 감쇠, 분당 입력 통계 집계 |
| **Core · 뷰/연출 수학** | `TrackProjection`, `ParallaxLayers`, `SkyLayout`, `FixedCanvasPolicy`, `HeightRevealAnimator`, `ViewCycle`, `MiniTabPlacement` | Core `DistanceProgress` 기반 단일 진실 소스(SSOT) 선로 투영 및 C¹ S-커브 감속, 고정 캔버스 클릭 투과 판정, 4단계 뷰 순환 및 다중 모니터 위치 보정 |
| **Core · 저장/오디오** | `SaveRepository`, `ISaveStore`, `AutosavePolicy`, `SessionEndCoordinator`, `AudioLogic`, `SessionFrameGuard` | 원자적 파일 저장·백업 복구·주기 저장·종료 핸드셰이크, SFX 쿨다운 및 앰비언트 재생 정책, 시스템 절전/잠금 복귀 시 델타타임 스파이크 차단 |
| **Windows · OS** | `DesktopListener`, `WindowStyles`, `Taskbar`, `Autostart`, `ScreenStripProbe`, `Native` | Raw Input 백그라운드 키 감지 & 재등록 워치독, `WS_EX_NOACTIVATE`/`LAYERED`/`TOPMOST` 확장 스타일 제어, 작업표시줄 위치 조회, 시작프로그램 레지스트리, 화면 섬광 측정 프로브 |
| **Game · 루트/연출** | `Main` *(14개 partial)*, `ExteriorView`, `InteriorView`, `SkyLayerRenderer`, `TrainWheelAnimator`, `CelebrationStage`, `BiomeTheme`, `ArtAssets`, `AudioController` | 창 생명주기·입력·레이아웃 조율, 6층 패럴랙스/PCG 구름/물리 동기화 바퀴·로드 렌더링, 16개 Control 장면(`.tscn`) 바인딩, Galmuri11 도트 폰트 테마·에셋 캐시 관리 |

---

# 🔬 핵심 기술 구현 & 트러블슈팅

포트폴리오에서 중점적으로 해결한 엔지니어링 과제와 실측 기반 개선 사례입니다.

### 1. OS 리사이즈 섬광 0.0% 달성 — 고정 크기 투명 창(`fixed-canvas`) + GL 시저 클리핑
- **문제**: Windows에서 데스크탑 오버레이 창의 높이를 전환(일반 바 18% ↔ 확장 45%)할 때, Win32 창 리사이즈와 Godot OpenGL 백버퍼 재할당 타이밍이 어긋나며 **흰색/검은색 프레임 섬광**이 발생했습니다.
- **해결**:
  1. 먼저 정량 측정 도구(`--dev-perf`, `ScreenStripProbe`, `tools/bench_resize.ps1`)를 구축해 61회 반복 전환 시 실제 픽셀 섬광률과 `apply_ms`를 계측했습니다.
  2. 리사이즈 동기화(`dwm-sync`)의 한계를 수치로 확인한 뒤, OS 창 크기를 최대 노출 높이로 고정하고 실제 가시 영역만 **GL 시저 클리핑 + 0.20초 `HeightRevealAnimator` 보간**으로 노출하는 `fixed-canvas` 구조를 도입했습니다.
  3. 위쪽 투명 여백은 `FixedCanvasPolicy.ShouldPassClickThrough`로 실시간 판정해 지연 없이 뒤 앱으로 클릭을 통과시킵니다.
- **실측 결과** *(61회 전환 · 고대비 배경 · 절전 방지 조건)*:

| 모드 | 전체 창 섬광률 | 전환 `apply_ms` (p95) | 비고 |
|---|---:|---:|---|
| `default` (기본 리사이즈) | 16.4% (`10/61`) | 8.46 ms | 창 확대 시 백버퍼 섬광 |
| `dwm-sync` (DWM 동기화 시도) | 59.0% (`36/61`) | — | 확대 방향 30/31 악화 확인 |
| **`fixed-canvas` (최종 기본값)** | **0.0% (`0/61`)** | **1.39 ms** *(6× 단축)* | 트레이드오프: VRAM +42.3 MB, GPU 3D +3.6%p |

### 2. 전역 키보드 감지 & 엔진 덮어쓰기 재등록 워치독
- **문제**: `RegisterRawInputDevices(RIDEV_INPUTSINK)`로 백그라운드 키 입력을 수신했으나, 실기 테스트 중 약 2분 뒤 키 감지가 끊기는 현상이 발생했습니다.
- **원인 추적**: 진단 로그로 `GetRegisteredRawInputDevices` 상태를 추적한 결과, Godot 엔진이 내부 포커스 이벤트 처리 중 키보드 Raw Input 등록을 `target=0x0, flags=0x0`으로 덮어쓰는 것을 발견했습니다.
- **해결**: 전용 메시지 펌프 스레드에서 1초 주기로 Raw Input 등록 무결성을 검사하고, 덮어쓰기가 감지되면 즉시 재등록하는 워치독을 구현했습니다. `--dev-steal-raw` 주입 옵션으로 덮어쓰기 상황을 인위 재현해 자동 복구를 검증했습니다.

### 3. 단일 진실 소스(`TrackProjection`) 선로 투영 & 물리 동기화 바퀴/로드
- **문제**: 초기 구현에서는 Core의 도착 판정과 뷰의 도착 연출이 이중 상태 머신(`ArrivalSequence` / `ArrivalPreview`)으로 분리되어, 고속 배속이나 뷰 전환 시 기차와 승강장 위치가 어긋나는 경계 버그가 발생했습니다.
- **해결**: 이중 상태 머신을 폐기하고 Core의 `DistanceProgress` 하나만을 입력으로 받는 순수 함수형 `TrackProjection`을 설계했습니다. C¹ 연속 S-커브 가감속으로 화면상 정차 프레임과 Core 도착 이벤트를 정확히 일치시키고, `TrainWheelAnimator`가 실제 이동 픽셀(`/ radiusPx`)에 맞춰 4량 바퀴 스포크와 기관차 사이드로드·크로스헤드 피스톤을 물리 동기화합니다.

### 4. 원자적 세이브 & Windows 로그오프/종료 동기화
- **문제**: 데스크탑 상시 구동 앱은 사용자가 직접 종료하지 않고 Windows를 종료하거나 강제 재부팅하는 경우가 잦아 세이브 파일 손상 위험이 높습니다.
- **해결**: `SaveRepository`가 임시 파일 기록 → 플러시 → 교체하는 **원자적 저장(Atomic Write)**과 백업 폴백을 수행하며, `DesktopListener`가 `WM_QUERYENDSESSION`/`WM_ENDSESSION`을 가로채 `SessionEndCoordinator`와 `ManualResetEventSlim`으로 OS 종료 전 1회 안전 저장을 보장합니다.

### 5. 데이터 드리븐 경제 시뮬레이터 & 품질 보증 체계
- `tools/economy_sim.py`로 6개 플레이어 프로파일(방치·평균·적극 × 최저가·효율 구매)의 구간별 도달 시간·자원 병목·연료 정지 빈도를 시뮬레이션하고, 기준선(`tools/economy_sim.expected.txt`)과 CI/로컬 스크립트에서 자동 회귀 검증합니다.
- **3단계 자동 검증 (`.\tools\run_checks.ps1`)**:
  1. **① 데이터 검증** (`[Trait("Category", "Data")]`, 9개): JSON 대본·도감·용어 무결성 및 0구간 전체 완주 검증
  2. **② 시뮬레이션 검증** (289개): 경제·서사·버프·선로 투영·고정 캔버스·저장·오디오 순수 로직 단위 테스트
  3. **③ Godot 실기 스모크** (`[Trait("Category", "Godot")]`, 4종): 실제 Godot 창을 띄워 `boot` · `window` · `party` · `save-roundtrip` 시나리오 자동 검증

### 6. 멀티 모델 AI 협업 & 독립 교차 검토 워크플로우
- 1인 개발 환경에서 생산성과 코드 품질을 동시에 확보하기 위해 **역할별 모델 분배 + 이종 모델 간 독립 교차 검토(23회, 지적 231건 중 208건 반영)** 워크플로우를 구축했습니다.
- 기획·설계·트러블슈팅·오너의 의사결정 기록 전 과정을 [`docs/ai-log/SUMMARY.md`](docs/ai-log/SUMMARY.md)에 투명하게 아카이빙했습니다.

---

## 🚀 실행 및 검증

### 요구 사항
- Windows 10 / 11
- [.NET SDK 8.0+](https://dotnet.microsoft.com/)
- [Godot 4.7.2 .NET](https://godotengine.org/) (`winget install --id GodotEngine.GodotEngine.Mono -e`)
- Python 3 *(경제 시뮬레이터 및 도트 시트 후처리용, 표준 라이브러리 기반)*

### 실행 명령어 (PowerShell)
```powershell
.\run.cmd          # 일반 진단 실행
.\run.cmd fast     # 20배속 + 초기 자원 (밸런스·연출 빠른 확인)
.\run.cmd story    # 스토리 테스트 단축 (0구간 서사·감정 해금 빠른 확인)
```

### 자동 검증 스위트
```powershell
.\tools\run_checks.ps1              # 데이터(9) + 시뮬레이션(289) + 빌드 경고 0 + KeyProbe + 경제 기준선
.\tools\run_checks.ps1 -Tier data   # 대본·도감 JSON 무결성만 빠르게 검증
.\tools\run_checks.ps1 -Tier godot  # Godot 실기 스모크 시나리오 4종 실행
python tools/economy_sim.py --verbose  # 경제 시뮬레이터 상세 구간 지표 출력
```

---

## 📁 프로젝트 구조 & 문서 지도

```text
project-rail/
├── game/                        # Godot 4.7.2 .NET 프로젝트
│   ├── ui/                      # Control UI 16개 장면 (.tscn / .cs)
│   ├── data/                    # 스토리 대본(story_ch0.json), 도감(codex_ch0.json), 용어집
│   ├── assets/                  # 도트 아트(초상화·열차·단면·배경·아이콘), 오디오, Galmuri11 폰트
│   └── Main.*.cs                # 루트 노드 (14개 역할별 partial class) & 2D 렌더러
├── src/
│   ├── DesktopRail.Core/        # 엔진 비의존 순수 게임 로직 (경제·서사·도감·저장·뷰 정책)
│   └── DesktopRail.Windows/     # Win32 P/Invoke (Raw Input, 창 스타일, 작업표시줄, 섬광 프로브)
├── tests/
│   └── DesktopRail.Core.Tests/  # xUnit 테스트 298개 + Godot 스모크 래퍼 4종
├── tools/                       # economy_sim.py, run_checks.ps1, bench_resize.ps1, KeyProbe 등
└── docs/                        # 설계 기준 문서 & AI 활용 로그
```

- **[docs/GDD.md](docs/GDD.md)**: 종합 게임 기획서 (Single Source of Truth)
- **[docs/HANDOFF.md](docs/HANDOFF.md)**: 프로젝트 진행 현황 및 환경 구성 가이드
- **[docs/ART_AND_CONTROL_UI_PLAN.md](docs/ART_AND_CONTROL_UI_PLAN.md)**: 도트 아트 명세 및 Control UI 13/13 전환 기록
- **[docs/VIEW_RENDER_STUDY.md](docs/VIEW_RENDER_STUDY.md)** · **[docs/V1_V2_TECH.md](docs/V1_V2_TECH.md)**: 뷰 렌더링 개편, `fixed-canvas`, 4단계 뷰 설계
- **[docs/ai-log/SUMMARY.md](docs/ai-log/SUMMARY.md)**: 멀티 AI 협업 및 교차 검토 포트폴리오 요약

---

## 🛠️ 개발 도구 & 서드파티 라이선스

- **도트 한글 폰트**: [Galmuri11](https://quiple.dev/galmuri) `v2.40.4` (SIL Open Font License 1.1)
- **Godot MCP**: [GoPeak (`HaD0Yun/Doyunha-Gopeak`)](https://github.com/HaD0Yun/Doyunha-Gopeak) (`v2.4.1`, MIT License, Bun 1.3.3+)
  - 기본 CLI 코어는 에디터 없이 단독 동작하며, `compact` 프로파일(`tool.catalog`/`tool.groups`)로 필요한 도구 그룹만 동적 활성화합니다.
  - 선택 애드온(`godot_mcp_editor`, `godot_mcp_runtime`, `auto_reload`)이 `game/addons/`에 포함되어 있습니다. 에디터 브리지·런타임 스크린샷 기능을 쓰려면 Godot 에디터의 **Project → Project Settings → Plugins**에서 필요한 플러그인을 활성화하세요.
