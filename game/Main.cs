using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B-2 루트 노드(docs/PHASE3B2_TECH.md 3·11·12·14절).
/// - GameSession 파사드 + story_ch0.json / codex_ch0.json 로드. 스토리 대화는 알림만 띄우고 정차를 늘리지 않는다(PHASE3E_TECH 3.1절).
/// - 일반 뷰(NormalBar, 18%): 불투명 + 창 전체 클릭 수신. 창 위 휠클릭 = 4단계 순환(일반 → 확대 → 최소화 → 중간 → 일반, V1_V2_TECH).
/// - 외부 주행 뷰(ExteriorView, 40~60% 공용): 불투명 유지, 좌상단 호버 [◀ 패널] 버튼, 우클릭 뷰 메뉴로 전환.
/// - 확장 5탭(구역 상세 | 일지 | 승무원 | 자원 효율 | 도감): 40~60% 공용 높이(기본 45%) + 하단 HUD 숨김. 패널 밖 여백도 클릭을 받는다(2026-11-27, 클릭 투과는 최소화 뷰 미니 탭 바깥에만).
/// - 최소화 뷰(접힘 미니 탭, 208×64dp): 좌측 4구역 스펙트럼 + 우측 다음 역 진행 막대·자원 현황. 드래그 이동(위치 저장), 좌클릭 일반 뷰, 휠클릭 중간 뷰.
/// - 중간 뷰(Medium, 480×160dp): 기관차 앞부분 중심 + 정류장 역명판 전체 표시 + 기차 앞쪽 여백 말풍선 사연 알림. 드래그 이동(위치 저장), 배경 좌클릭 무시(오너 결정 D-V1-1 B), 휠클릭 일반 뷰.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public partial class Main : Node2D
{
    private enum DockState { Collapsed, Medium, Docked, Expanded }
    private enum ActiveView { NormalBar, ExteriorView, InteriorView, JournalView, CrewView, ResourceView, CodexView }

    // PopupMenu.AddSeparator / AddSubmenuNodeItem 기본 자동 ID(0..20)와 충돌을 원천 차단하기 위해
    // 메뉴 ID를 100/200/300번대 고유 대역으로 분리한다(오너 실기 피드백 1차 #1).
    private enum TrayMenuId
    {
        ViewNormal = 101,
        ViewExpanded,
        ViewMedium,
        ViewCollapsed,
        AudioSubmenu,
        SettingsSubmenu,
        HeightSubmenu,
        AlwaysOnTop,
        Autostart,
        InputLog,
        Quit,
    }
    private enum ViewMenuId
    {
        ViewNormal = 201,
        ViewExpanded,
        ViewMedium,
        ViewCollapsed,
        FocusSubmenu,
        SoundSettings,
        SettingsSubmenu,
        HeightSubmenu,
        AlwaysOnTop,
        ToggleHud,
        ToggleRealTimeSky,
        ToggleAutonomousChatter,
        DevSubmenu,
        Quit,
    }
    private enum DevMenuId
    {
        Speed1 = 301,
        Speed5,
        Speed20,
        Speed40,
        Speed100,
        Leg92,
        NextStation,
        NextStoryStop,
        Plus1Hour,
        GrantResources,
        TriggerFuelStall,
        SectionClimaxReady,
    }
    private enum MiniMenuId
    {
        ViewNormal = 401,
        ViewExpanded,
        ViewMedium,
        ViewCollapsed,
        FocusSubmenu,
        AudioSubmenu,
        SettingsSubmenu,
        HeightSubmenu,
        AlwaysOnTop,
        ToggleHud,
        ToggleRealTimeSky,
        ToggleAutonomousChatter,
        DevSubmenu,
        Quit,
    }
    private enum AudioMenuId
    {
        AsmrSubmenu = 501,
        BgmSubmenu,
        SfxSubmenu,
        KeyClickSfx,
    }
    private enum FocusMenuId
    {
        Start25 = 601,
        Start50,
        TogglePause,
        Stop,
    }

    private readonly record struct ViewSnapshot(DockState State, ActiveView View, bool HideHud);

    private const float DockedHeightRatio = 0.18f;
    private const float ExpandedHeightRatio = 0.55f;
    private const int LegacyCollapsedDp = 64;
    private static readonly Vector2I CollapsedSizeDp = new(208, 64);
    private static readonly Vector2I MediumSizeDp = new(480, 196);
    private double _collapsedEnteredSec = -100.0;
    private static readonly Vector2 HudDp = new(476, 114);
    private const int MarginDp = 20;
    private const int HandleDp = 22;
    private const int FontDp = 11;
    private const int AutoHideGap = 2;

    private const string InstanceMutexName = @"Local\DesktopRail.Phase1";

    private const int BarsPerGroup = 5;
    private const int SegmentCount = 10;
    private static readonly float[] BarShape = { 0.72f, 0.90f, 1.00f, 0.90f, 0.72f };
    private readonly float[,] _barDisplay = new float[4, BarsPerGroup];
    private readonly float[,] _barPulse = new float[4, BarsPerGroup];
    private readonly float[,] _barPeak = new float[4, BarsPerGroup];
    private readonly float[,] _barPeakHold = new float[4, BarsPerGroup];
    private readonly Random _rng = new();
    private bool _visualizerActive;

    private readonly StrokeCounter _counter = new();
    private readonly BuffSet _buffs = new();
    private readonly ExteriorView _exterior = new();
    private readonly InteriorView _interior = new();
    private readonly HoverTooltip _tooltip = new();
    private readonly CutsceneOverlay _cutscene = new();
    private readonly DialogueBubble _bubble = new();
    private GirlChatCatalog _girlChat = GirlChatCatalog.Empty;
    private GirlChatCatalog _ambientChatter = GirlChatCatalog.Empty;
    private DesktopRail.Core.Companion.AmbientChatterScheduler _ambientChatterScheduler = new(GirlChatCatalog.Empty);
    private readonly DesktopRail.Core.Companion.WeatherDirector _weatherDirector = new();
    private readonly DesktopRail.Core.Companion.RareSightingDirector _rareSightingDirector = new();
    private DesktopRail.Core.Companion.AtmosphereTint _currentAtmosphere = DesktopRail.Core.Companion.AtmosphereTint.NeutralTwilight;
    private double? _devTimeHours;
    private bool _devWeatherForced;
    private bool _devSightingForced;
    private double _lastAmbientEventSec = -1000.0;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private UiGlossary _glossary = null!;
    private GameSession _session = null!;
    private SessionFrameGuard _frameGuard = new(DateTimeOffset.UtcNow);
    private TrainSimulation Sim => _session.Simulation;
    private StoryEngine Story => _session.Story;

    private DesktopListener? _listener;
    private string? _listenerError;
    private Mutex? _instanceMutex;

    private DockState _state = DockState.Docked;
    private ActiveView _view = ActiveView.NormalBar;
    private ActiveView _lastPanelView = ActiveView.InteriorView;
    private ExpandedViewTarget _lastExpandedTarget = ExpandedViewTarget.Panel;
    private bool _lastExteriorHideHud = true;
    private bool _panelOpenedFromExterior;
    private ViewSnapshot? _preCutsceneState;
    private static readonly int[] ExteriorHeightOptions = { 40, 45, 50, 55, 60 };
    private int _exteriorHeightPercent = 45; // 확장 창 높이(패널 5탭·외부 주행 뷰 공용, 기본 45%, 5% 간격)
    private bool _hideHudInExterior;
    private bool _alwaysOnTop = true;
    private float _scale = 1f;
    private Vector2I _winSize;
    private Vector2I _osWinSize;
    private int _canvasOffsetY;
    private readonly HeightRevealAnimator _revealAnim = new();
    private bool _devAnimEnabled = true;
    private float _fullViewportWidthPx;
    private float _exteriorReturnAlpha;
    private bool _collapsedHovered;
    private bool _mediumHovered;

    // UI 히트 영역(창 로컬 좌표)
    private Rect2 _hudRect;
    private Rect2 _mediumRect;
    private Rect2 _expandedRect;
    private Rect2 _expandedContentRect;
    private Rect2 _exteriorReturnBtnRect;
    private Rect2 _exteriorTalkBtnRect;
    private Rect2 _exteriorMemoBtnRect;
    private Rect2 _sceneBadgeRect;
    /// <summary>15.2절: 확인 대기 스토리 대화 알림 배지(일반 뷰·확장 패널·외부 주행 뷰 공통).</summary>
    private Rect2 _dialogueBadgeRect;
    private Rect2 _journalBadgeRect;
    private Rect2 _devBtnRect;
    private bool _clickThrough;

    private string? _statusToastText;
    private double _statusToastUntil;
    private string? _storyLoadError;
    private int _cachedUnreadDialogueCount;
    private bool _unreadCacheDirty = true;
    private readonly HashSet<string> _pendingCutsceneIdScratch = new(StringComparer.Ordinal);

    private bool HasPersistentError => _storyLoadError is not null || _listenerError is not null || _saveReadOnlyReason is not null;

    private InputMinuteLog? _log;
    private AudioController? _audio;
    private StatusIndicator? _tray;
    private PopupMenu? _trayMenu;
    private PopupMenu? _traySettingsMenu;
    private PopupMenu? _trayHeightMenu;
    private PopupMenu? _miniMenu;
    private PopupMenu? _miniSettingsMenu;
    private PopupMenu? _miniHeightMenu;
    private PopupMenu? _miniFocusMenu;
    private PopupMenu? _miniDevMenu;
    private PopupMenu? _viewMenu;
    private PopupMenu? _viewSettingsMenu;
    private PopupMenu? _viewHeightMenu;
    private PopupMenu? _focusMenu;
    private PopupMenu? _devMenu;
    private PopupMenu? _viewDevMenu;
    private readonly List<AudioSubmenuGroup> _audioMenuGroups = new();
    private double _redrawTimer;
    private double _simSpeedScale = 1.0;

    private bool _devStrokes;
    private int[] _devTotals = new int[4];
    private double _devTimer;
    private bool _devDiag;
    private bool _devCycle;
    private bool _devStoryMode;
    private bool _noSaveMode;
    private double _diagTimer, _cycleTimer;

    private bool IsPanelExpandedView => _view is
        ActiveView.InteriorView or ActiveView.JournalView or ActiveView.CrewView
        or ActiveView.ResourceView or ActiveView.CodexView;

    /// <summary>
    /// M-D / 12.1절 / PHASE3D_TECH 4.1절: 자동 저장 안전 모드 판정.
    /// --no-save 격리 모드, 대본 로드 실패(장 0개), 미래 스키마 읽기 전용 모드에서는 디스크에 쓰지 않는다.
    /// </summary>
    public bool CanAutoSave => CanSaveRepositoryWrite(_session);

    public override void _Process(double delta)
    {
        PerfFrame(delta);
        UpdateDevShot();
        int[] strokes = _counter.Drain();
        double now = _clock.Elapsed.TotalSeconds;
        int totalStrokes = strokes.Sum();
        int[] dealt = _buffs.AddRandom(totalStrokes, now);
        _audio?.OnKeyStrokes(totalStrokes);

        double[] mults =
        {
            _buffs[KeyGroup.Fuel].Multiplier(now),
            _buffs[KeyGroup.Engine].Multiplier(now),
            _buffs[KeyGroup.Inn].Multiplier(now),
            _buffs[KeyGroup.Workshop].Multiplier(now),
        };

        // H1 프레임 처리 계약: (1) 시스템 이벤트 드레인 → (2) 벽시계 30초/잠금 60분 오프라인 판정 → (3) 5초 상한 실시간 Tick
        DateTimeOffset utcNow = DateTimeOffset.UtcNow;
        _session.RecordDailyKeystrokes(totalStrokes, utcNow);
        // 단위 ②: 프레임 가드를 먼저 돌려 이번 프레임의 배속 미적용 실경과(AppliedWallDeltaSeconds)를 얻은 뒤
        // 집중 타이머 95% 검증·게임 내 시각·하늘 계산이 같은 값을 쓴다(차고·부재·오프라인 정산 프레임은 0).
        bool hadReportableOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
        double prevPendingOfflineSec = Sim.PendingOfflineSeconds;

        var sysEvents = _listener?.DrainSystemEvents();
        var frameOutcome = _frameGuard.ProcessFrame(
            _session,
            rawDeltaSeconds: delta,
            speedScale: _simSpeedScale,
            groupMultipliers: mults,
            utcNow: utcNow,
            systemEvents: sysEvents,
            autoClaimBelowReportThreshold: true);

        // M-C: WM_QUERYENDSESSION/WM_ENDSESSION 수신 시 차고 진입을 유지한다.
        // Phase 3D에서 DesktopListener.OnSessionEndingSync + SaveService 동기 저장 핸드셰이크를 연결하며,
        // 다른 앱이 종료를 취소하면 WM_ENDSESSION(wParam=FALSE) → SessionEndingCancelled로 차고에서 자동 복귀한다.
        if (frameOutcome.SessionEndingRequested && _devDiag)
            GD.Print("session ending: entered garage and awaiting OS shutdown or cancel");

        if (frameOutcome.SettledOffline)
        {
            if (_devDiag)
            {
                GD.Print($"offline settled: applied={frameOutcome.Settlement.AppliedSeconds:0}s fuel={frameOutcome.Settlement.FuelProduced:0.0} " +
                         $"gears={frameOutcome.Settlement.GearsProduced:0.0} autoClaimed={frameOutcome.AutoClaimedOffline}");
            }

            // L-B: 이전 미수령 밤사이 정산(5분 이상)이 새 짧은 정산에 의해 자동 수령된 경우 토스트 안내
            if (hadReportableOffline && frameOutcome.AutoClaimedOffline && !Sim.HasPendingOfflineRewards)
            {
                ShowStatusToast($"이전 밤사이 정산({UiStyle.FormatElapsed(prevPendingOfflineSec)})을 자동 수령했습니다.", now);
            }
        }

        double wallDt = frameOutcome.AppliedWallDeltaSeconds;
        var focusEvent = _session.UpdateFocusTimer(utcNow, wallDt);
        if (focusEvent == DesktopRail.Core.Companion.FocusTimerEvent.FocusCompleted)
            OnFocusTimerCompleted();
        else if (focusEvent == DesktopRail.Core.Companion.FocusTimerEvent.BreakCompleted)
            OnFocusBreakCompleted();
        _session.AdvanceGameTime(wallDt, _simSpeedScale);

        bool isCompactOrPanel = _state is DockState.Collapsed or DockState.Medium || IsPanelExpandedView;
        bool allowTwoLines = _state == DockState.Expanded && _view == ActiveView.ExteriorView;

        double localHours = _devTimeHours ?? _session.GameTimeHours;
        string skyMode = _devTimeHours.HasValue
            ? DesktopRail.Core.Companion.CompanionStateSnapshot.SkyModeGameCycle
            : _session.CompanionSettings.SkyTimeMode;
        _currentAtmosphere = DesktopRail.Core.Companion.AtmosphereDirector.Evaluate(
            skyMode, localHours, _devTimeHours.HasValue || _session.IsCompanionUnlocked);

        bool weatherStarted = _weatherDirector.Update(
            deltaSeconds: delta,
            nowSeconds: now,
            lastAmbientSeconds: ref _lastAmbientEventSec,
            isCompanionUnlocked: _devWeatherForced || _session.IsCompanionUnlocked,
            isAway: _session.IsAway,
            isInGarage: _session.IsInGarage,
            // 중간 뷰도 날씨를 그리므로 이미 온 날씨의 타이머·페이드는 흐르게 하고(멈추면 반투명인 채 고정된다), 새 날씨 시작만 막는다.
            isCompactOrMinimized: _state is DockState.Collapsed
                || (_state is DockState.Medium && _weatherDirector.ActiveKind == DesktopRail.Core.Companion.WeatherKind.Clear),
            isCutsceneActive: _cutscene.IsActive,
            isAnyBubbleOpen: _bubble.IsOpen || _bubble.IsCasualOpen,
            phase: _currentAtmosphere.Phase,
            rng: _rng);
        if (weatherStarted && _session.CompanionSettings.AutonomousChatterEnabled)
            _ambientChatterScheduler.RequestTrigger("weather_start");
        // 조율 기상 남은 시간을 세션 저장 상태에 맞춘다(dirty 미발행, 60초 주기 저장이 담당).
        _session.SyncTunedWeather(_weatherDirector.TunedKindForSave, _weatherDirector.ActiveRemainingSeconds);
        // 단위 ③: 승객 의뢰 타이머도 비배속 실경과로만 흐른다(감상 의뢰는 최소화·중간 뷰에서 멈춤).
        UpdateQuestsFrame(wallDt);

        bool sightingExposed = _view is ActiveView.NormalBar or ActiveView.ExteriorView
            && _state is not (DockState.Collapsed or DockState.Medium)
            && !_cutscene.IsActive;
        // 조율 기상은 크로스페이드 중에도 끊기지 않게 저장용 종류로 넘긴다(에지가 두 번 잡히지 않도록).
        var tunedKind = _weatherDirector.TunedKindForSave;
        var sightingCtx = new DesktopRail.Core.Companion.SightingUpdateContext(
            DeltaSeconds: delta,
            NowSeconds: now,
            IsCompanionUnlocked: _devSightingForced || _session.IsCompanionUnlocked,
            IsAway: _session.IsAway,
            IsInGarage: _session.IsInGarage,
            // 중간 뷰도 바깥 풍경을 그리므로, 이미 지나가는 풍경은 시계를 멈추지 않는다(멈추면 그 자리에 얼어붙는다). 새 풍경 시작만 막는다.
            IsCompactOrMinimized: _state is DockState.Collapsed
                || (_state is DockState.Medium && !_rareSightingDirector.IsActive),
            IsCutsceneActive: _cutscene.IsActive,
            IsAnyBubbleOpen: _bubble.IsOpen || _bubble.IsCasualOpen,
            IsExposedInViewport: sightingExposed,
            Phase: _currentAtmosphere.Phase,
            DiscoveredIds: _session.CompanionSettings.DiscoveredPostcardIds,
            ActiveWeather: tunedKind ?? _weatherDirector.ActiveKind,
            IsWeatherTunedByPlayer: tunedKind is not null,
            ActiveMusicTrackId: _session.CompanionSettings.SelectedTrackId);
        _rareSightingDirector.Update(in sightingCtx, ref _lastAmbientEventSec, out var autoPostcard, _rng);
        if (autoPostcard is not null && _session.DiscoverPostcard(autoPostcard.Id))
        {
            AudioController.TryPlaySfx("unlock", 0.28f);
            ShowStatusToast($"★ 희귀 풍경 엽서 수집: {autoPostcard.Title} (도감에서 확인)", now, 5.5);
            TryPlaySightingObservationScript(autoPostcard, fromUserClick: false);
        }

        _ambientChatterScheduler.Update(
            deltaSeconds: delta,
            nowSeconds: now,
            lastAmbientSeconds: ref _lastAmbientEventSec,
            isCompanionUnlocked: _session.IsCompanionUnlocked,
            autonomousEnabled: _session.CompanionSettings.AutonomousChatterEnabled,
            isAway: _session.IsAway,
            isInGarage: _session.IsInGarage,
            isCompactOrMinimized: isCompactOrPanel,
            isCutsceneActive: _cutscene.IsActive,
            isAnyBubbleOpen: _bubble.IsOpen || _bubble.IsCasualOpen,
            allowTwoLines: allowTwoLines,
            keystrokesToday: _session.DailyStats.KeystrokesToday,
            ctx: BuildGirlChatContext(),
            rng: _rng);

        // Phase 3D-1a: 정산 직후·차고 진입·OS 종료 즉시 저장 + 5초 dirty 디바운스 + 60초 주기 저장
        ProcessPersistenceFrame(frameOutcome, sysEvents, utcNow);

        if (_log != null && _log.Add(strokes, DateTime.Now) is { } record)
            AppendLog(record);

        if (_listener?.ConsumeLayoutChanged() == true)
            ApplyState(_state);

        // 강제 컷신(오프닝·튜토리얼) 감지 및 비포커스 자동 확장
        SyncForcedCutscene();

        float visualDt = (float)Math.Clamp(delta, 0.0, 0.25);
        if (IsFixedCanvasActive && _revealAnim.Update(visualDt))
            ApplyFixedCanvasClipAndFade();

        _audio?.UpdatePlayback(visualDt, _weatherDirector.IsRainAudioActive ? _weatherDirector.Intensity : 0f);
        UpdateVisualizer(dealt, now, visualDt);
        if (_state != DockState.Collapsed)
        {
            var extViewport = IsFixedCanvasActive
                ? new Vector2(_osWinSize.X, _osWinSize.Y)
                : new Vector2(_winSize.X, _winSize.Y);
            _exterior.Update(visualDt, Sim, _scale, extViewport, _simSpeedScale, _fullViewportWidthPx);
        }

        _cutscene.Update(visualDt);
        // 효과가 꺼진 뒤 한동안 쓰지 않은 pixelfx 시트 텍스처를 내린다. 접힘 상태(그리기 없음)에서도 내리도록 _Process에서 부른다.
        PixelFxSheet.Sweep();
        Vector2 cutWinSize = IsFixedCanvasActive ? new Vector2(_osWinSize.X, _osWinSize.Y) : new Vector2(_winSize.X, _winSize.Y);
        float cutOffsetY = IsFixedCanvasActive ? -_canvasOffsetY : 0f;
        _cutscene.UpdateLayout(cutWinSize, _hudRect, _scale, cutOffsetY);

        // 15.2절: 말풍선은 사용자가 대화 알림을 눌러 연 뒤에만 보인다. 접힘·중간 뷰·컷신 중에는 숨기되 열림 상태는 유지한다(검토 #3).
        bool canShowBubble = _state is not (DockState.Collapsed or DockState.Medium) && !_cutscene.IsActive;
        _bubble.Update(visualDt, _session, canShowBubble);

        UpdateBadgeLayout();
        UpdateControlUiLayout(visualDt);

        UpdateMiniTabDrag();
        UpdateActivePopupDismiss();
        UpdateHoverAndClickThrough(visualDt);

        if (_devStrokes) DevPrintStrokes(strokes, delta);
        if (_devDiag && (_diagTimer += delta) >= 3)
        {
            _diagTimer = 0;
            Vector2 osLocal = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
            Vector2 local = osLocal - new Vector2(0, _canvasOffsetY);
            string levels = string.Join("/", Enumerable.Range(1, 4).Select(g => _buffs[(KeyGroup)g].Level(now).ToString("0.00")));
            GD.Print($"diag t={now:0} state={_state} view={_view} cut={_cutscene.IsActive} motion={Sim.MotionState} " +
                     $"sec={Sim.Section} stops={Sim.SectionStops} coins={Sim.Coins:0} gears={Sim.Gears:0} leg={Sim.LegProgressRatio * 100:0}% " +
                     $"crew={Sim.Crew.Count} unread={Story.UnreadJournalCount} pendingCut={Story.PendingCutsceneCount} bub={Story.PendingBubbleCount} away={_session.IsAway} " +
                     $"{WindowStyles.Describe(NativeHandle())} clickThrough={_clickThrough} osMouse={osLocal} mouseLocal={local} levels={levels} " +
                     $"{_listener?.Describe() ?? "listener=none"}");
        }
        if (_devCycle && (_cycleTimer += delta) >= 4)
        {
            _cycleTimer = 0;
            ApplyState(_state switch { DockState.Docked => DockState.Expanded, DockState.Expanded => DockState.Collapsed, _ => DockState.Docked });
        }

        if (_state != DockState.Collapsed || _visualizerActive || (_activePopupMenu?.Visible ?? false))
        {
            _redrawTimer = 0;
            QueueRedraw();
            QueueWorldRedraw();
        }
        else
        {
            // 3.5절: 접힘 중 평상시 2Hz(0.5s) 절전, 대화/컷신 맥동 알림 활성 시에만 12Hz(0.08s)
            double redrawInterval = (Story.PendingCutsceneCount > 0 || Story.PendingStoryDialogueCount > 0) ? 0.08 : 0.5;
            if ((_redrawTimer += delta) >= redrawInterval)
            {
                _redrawTimer = 0;
                QueueRedraw();
                QueueWorldRedraw();
            }
        }
    }

    private void SyncForcedCutscene()
    {
        // 측정(--dev-perf)·뷰 순환·스모크 시나리오 중에는 강제 컷신(55% 고정)이 순환·상주 측정·단언을 막지 않게 억제한다.
        // 최소화·중간 뷰는 작업 방해를 막기 위해 자동 확장을 억제하고 펼칠 때 연다(V1_V2_TECH 3.4절).
        if (_perf is not null || _devWindowCycle || _devCaptureTimes is not null || (_activeSmokeScenario?.SuppressForcedCutscene ?? false) || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium) return;
        if (Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var forced) && forced is not null)
        {
            OpenCutscene(forced, isReplay: false);
        }
    }

    private void OpenCutscene(NarrativePresentation presentation, bool isReplay)
    {
        _soundPanel?.CloseImmediate();
        if (_preCutsceneState is null)
            _preCutsceneState = new ViewSnapshot(_state, _view, _hideHudInExterior);

        _cutscene.Start(presentation, isReplay);
        ApplyState(DockState.Expanded);
        // 자동 확장 시 Windows가 예기치 않게 포커스를 주지 않도록 비포커스 안전망
        WindowStyles.ReleaseForeground(NativeHandle());
    }

    private void FinishCutsceneSession()
    {
        // 대기 중인 다음 강제 컷신이 있으면 창을 접지 않고 이어서 재생
        if (_state != DockState.Collapsed
            && Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var nextForced)
            && nextForced is not null)
        {
            _cutscene.Start(nextForced, isReplay: false);
            ApplyState(DockState.Expanded);
            return;
        }

        if (_preCutsceneState is { } prev)
        {
            _preCutsceneState = null;
            _view = prev.View;
            _hideHudInExterior = prev.HideHud;
            ApplyState(prev.State);
        }
        else
        {
            ApplyState(_state);
        }
    }

    private void UpdateVisualizer(int[] strokes, double now, float dt)
    {
        bool anyActive = false;
        float pulseDecay = Mathf.Exp(-dt * 9.5f);
        float riseRate = 1f - Mathf.Exp(-dt * 32f);
        float fallRate = 1f - Mathf.Exp(-dt * 7.5f);

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            float baseLevel = (float)_buffs[group].Level(now);

            if (strokes[g] > 0)
            {
                float kick = Mathf.Clamp(0.24f + 0.12f * strokes[g], 0.24f, 0.65f);
                int center = _rng.Next(BarsPerGroup);
                for (int b = 0; b < BarsPerGroup; b++)
                {
                    float distWeight = 1f - 0.18f * Math.Abs(b - center);
                    float jitter = 0.75f + (float)_rng.NextDouble() * 0.50f;
                    _barPulse[g, b] = Mathf.Min(1f, _barPulse[g, b] + kick * distWeight * jitter);
                }
            }

            for (int b = 0; b < BarsPerGroup; b++)
            {
                _barPulse[g, b] *= pulseDecay;
                if (_barPulse[g, b] < 0.002f) _barPulse[g, b] = 0f;

                float wave = baseLevel > 0.005f
                    ? (0.045f * baseLevel) * (0.5f + 0.5f * Mathf.Sin((float)(now * (7.0 + b * 1.9 + g * 1.3) + b * 1.4)))
                    : 0f;

                float target = Mathf.Clamp(baseLevel * BarShape[b] + _barPulse[g, b] + wave, 0f, 1f);
                float cur = _barDisplay[g, b];
                cur += (target - cur) * (target > cur ? riseRate : fallRate);
                if (cur < 0.002f && target == 0f) cur = 0f;
                _barDisplay[g, b] = cur;

                if (cur >= _barPeak[g, b])
                {
                    _barPeak[g, b] = cur;
                    _barPeakHold[g, b] = 0.22f;
                }
                else if (_barPeakHold[g, b] > 0f)
                {
                    _barPeakHold[g, b] -= dt;
                }
                else
                {
                    _barPeak[g, b] = Mathf.Max(cur, _barPeak[g, b] - dt * 0.9f);
                    if (_barPeak[g, b] < 0.002f) _barPeak[g, b] = 0f;
                }

                if (baseLevel > 0.001f || cur > 0.002f || _barPeak[g, b] > 0.002f || _barPulse[g, b] > 0.002f)
                    anyActive = true;
            }
        }
        _visualizerActive = anyActive;
    }

    // ---- 종료 ----

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
            Quit();
    }

    private void Quit(int exitCode = 0, bool save = true)
    {
        if (save)
        {
            // 예열 중 종료면 비용을 낸 조율 기상을 확정한 뒤 저장한다(평상시 자동 저장은 확정하지 않음, 2.3절 5항).
            _session?.FinalizePendingWeatherTunerForOffline();
            SaveNow(DateTimeOffset.UtcNow, "quit");
        }
        if (_log?.Flush() is { } last) AppendLog(last);
        _listener?.Dispose();
        _listener = null;
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        _instanceMutex = null;
        ShutdownDevPerf();
        GetTree().Quit(exitCode);
    }
}
