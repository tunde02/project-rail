using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 루트 노드(docs/PHASE2_TECH.md 3절, docs/PHASE3_TECH.md 4.1·4.3절).
/// - GameSession 파사드 + story_ch0.json 로드 + SessionFrameGuard(H1 프레임 순서·5초 델타 상한·벽시계 오프라인·잠금 부재 모드).
/// - 일반 뷰(NormalBar, 18%): 기본 불투명(1.0), HUD·배지 바깥 호버 시 창 전체 반투명(0.40) + 클릭 투과.
/// - 외부 주행 뷰(ExteriorView, 40~60%): 불투명 유지, 우클릭 뷰 메뉴, 휠클릭 일반 뷰 복귀.
/// - 확장 4탭(구역 상세 | 외부 주행 | 일지 | 승무원): 구역 상세·일지·승무원은 55% 높이 + 패널 밖 클릭 투과(M9).
/// - 강제 컷신(오프닝·튜토리얼) 비포커스 자동 확장 + 우체통 알림 배지 + 비방해 말풍선.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public partial class Main : Node2D
{
    private enum DockState { Collapsed, Docked, Expanded }
    private enum ActiveView { NormalBar, ExteriorView, InteriorView, JournalView, CrewView }
    private enum TrayMenuId { ToggleOpen = 1, ExteriorMode, AlwaysOnTop, Autostart, InputLog, Quit }
    private enum ViewMenuId { ToNormal = 1, ToInterior, ToJournal, ToCrew, ToggleSize, ToggleStay, ToggleHud, Collapse }
    private enum DevMenuId
    {
        Speed1 = 1,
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

    private readonly record struct ViewSnapshot(DockState State, ActiveView View, bool HideHud);

    private const float DockedHeightRatio = 0.18f;
    private const float ExpandedHeightRatio = 0.55f;
    private const int CollapsedDp = 64;
    private static readonly Vector2 HudDp = new(448, 108);
    private const int MarginDp = 20;
    private const int HandleDp = 22;
    private const int HandleHitDp = 36;
    private const int FontDp = 11;
    private const int AutoHideGap = 2;
    private const float HoverFadeOpacity = 0.40f;
    private const string StoryChapter0ResPath = "res://data/story_ch0.json";

    private const string InstanceMutexName = @"Local\DesktopRail.Phase1";

    private const int BarsPerGroup = 5;
    private const int CompactBarsPerGroup = 3;
    private const int SegmentCount = 10;
    private static readonly float[] BarShape = { 0.72f, 0.90f, 1.00f, 0.90f, 0.72f };
    private readonly float[,] _barDisplay = new float[4, BarsPerGroup];
    private readonly float[,] _barPulse = new float[4, BarsPerGroup];
    private readonly float[,] _barPeak = new float[4, BarsPerGroup];
    private readonly float[,] _barPeakHold = new float[4, BarsPerGroup];
    private readonly Random _rng = new();
    private bool _visualizerActive;

    private static readonly string[] GroupNames = { "연료실", "기관실", "여관", "공방" };
    private static readonly Color[] GroupColors =
    {
        new(0.85f, 0.45f, 0.20f), new(0.85f, 0.70f, 0.30f), new(0.55f, 0.75f, 0.85f), new(0.70f, 0.55f, 0.85f),
    };

    private readonly StrokeCounter _counter = new();
    private readonly BuffSet _buffs = new();
    private readonly ExteriorView _exterior = new();
    private readonly InteriorView _interior = new();
    private readonly JournalView _journal = new();
    private readonly CrewView _crew = new();
    private readonly CutsceneOverlay _cutscene = new();
    private readonly DialogueBubble _bubble = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private GameSession _session = null!;
    private SessionFrameGuard _frameGuard = new(DateTimeOffset.UtcNow);
    private TrainSimulation Sim => _session.Simulation;
    private StoryEngine Story => _session.Story;

    private DesktopListener? _listener;
    private string? _listenerError;
    private Mutex? _instanceMutex;

    private DockState _state = DockState.Docked;
    private ActiveView _view = ActiveView.NormalBar;
    private ViewSnapshot? _preCutsceneState;
    private static readonly int[] ExteriorHeightOptions = { 40, 45, 50, 55, 60 };
    private int _exteriorHeightPercent = 40; // 외부 주행 뷰 확장 높이(기본 40%, 5% 간격 최대 60%)
    private bool _hideHudInExterior;
    private bool _alwaysOnTop = true;
    private float _scale = 1f;
    private Vector2I _winSize;
    private float _currentOpacity = 1.0f;

    // UI 히트 영역(창 로컬 좌표)
    private Rect2 _hudRect;
    private Rect2 _handleRect;
    private Rect2 _stayBtnRect;
    private Rect2 _exteriorBtnRect;
    private Rect2 _expandedRect;
    private Rect2 _expandedCloseRect;
    private Rect2 _tabInteriorRect;
    private Rect2 _tabExteriorRect;
    private Rect2 _tabJournalRect;
    private Rect2 _tabCrewRect;
    private Rect2 _sceneBadgeRect;
    private Rect2 _journalBadgeRect;
    private Rect2 _offlineBadgeRect;
    private Rect2 _devBtnRect;
    private bool _clickThrough;

    private string? _statusToastText;
    private double _statusToastUntil;
    private string? _storyLoadError;
    private int _cachedUnreadDialogueCount;
    private bool _unreadCacheDirty = true;
    private readonly HashSet<string> _pendingCutsceneIdScratch = new(StringComparer.Ordinal);

    private InputMinuteLog? _log;
    private StatusIndicator? _tray;
    private PopupMenu? _trayMenu;
    private PopupMenu? _trayHeightMenu;
    private PopupMenu? _viewMenu;
    private PopupMenu? _viewHeightMenu;
    private PopupMenu? _devMenu;
    private PopupMenu? _viewDevMenu;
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

    private bool IsPanelExpandedView => _view is ActiveView.InteriorView or ActiveView.JournalView or ActiveView.CrewView;

    /// <summary>
    /// M-D / 12.1절: Phase 3D 자동 저장 안전 모드 판정용.
    /// --no-save 격리 모드이거나 대본 로드 실패로 장이 0개인 세션은 기존 세이브 덮어쓰기를 막기 위해 자동 저장을 비활성화한다.
    /// </summary>
    public bool CanAutoSave => !_noSaveMode && _session is not null && _session.Story.GetLoadedChapters().Count > 0;

    public override void _Ready()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        if (!userArgs.Contains("--dev-multi") && !AcquireSingleInstance())
        {
            GD.Print("DesktopRail이 이미 실행 중이다. 이 인스턴스는 종료한다.");
            GetTree().Quit();
            return;
        }
        _devStrokes = userArgs.Contains("--dev-strokes");
        _devDiag = userArgs.Contains("--dev-diag");
        _devCycle = userArgs.Contains("--dev-cycle");
        _devStoryMode = userArgs.Contains("--dev-story");
        _noSaveMode = userArgs.Contains("--no-save");
        if (userArgs.Contains("--dev-fast")) _simSpeedScale = 20.0;
        if (_devStoryMode) _simSpeedScale = 40.0;
        if (TryParseDevSpeed(userArgs, out double customSpeed)) _simSpeedScale = customSpeed;
        if (userArgs.Contains("--dev-log")) ToggleInputLog();
        if (userArgs.Contains("--dev-steal-raw"))
            GetTree().CreateTimer(5).Timeout += () => { DesktopListener.SimulateForeignRegistration(); GD.Print($"raw input: simulated foreign registration, now {_listener?.Describe()}"); };

        InitializeSession(userArgs);

        Engine.MaxFps = 30;
        GetViewport().TransparentBg = true;
        TextureFilter = TextureFilterEnum.Nearest;
        GetTree().AutoAcceptQuit = false;
        StartListener();
        SetupMenus();
        ApplyState(DockState.Docked);
        SyncForcedCutscene();
        Callable.From(ReleaseStartupFocus).CallDeferred();
    }

    private static bool TryParseDevSpeed(string[] userArgs, out double speed)
    {
        speed = 1.0;
        for (int i = 0; i < userArgs.Length; i++)
        {
            string arg = userArgs[i];
            const string prefix = "--dev-speed=";
            string? raw = null;
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                raw = arg[prefix.Length..];
            else if (string.Equals(arg, "--dev-speed", StringComparison.OrdinalIgnoreCase) && i + 1 < userArgs.Length)
                raw = userArgs[i + 1];

            if (raw is not null && double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed)
                && !double.IsNaN(parsed) && !double.IsInfinity(parsed))
            {
                speed = Math.Clamp(parsed, 1.0, 200.0);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 스토리 대본 로드 및 GameSession 파사드 초기화.
    /// Phase 3D 세이브/로드(SaveService → GameSession.LoadAndSettle)가 이 메서드 경계에 바로 결합된다.
    /// </summary>
    private void InitializeSession(string[] userArgs)
    {
        var chapters = LoadStoryChapters(out _storyLoadError);
        _session = GameSession.CreateNew(chapters);
        _session.Story.StateMutated += OnStoryStateMutated;
        _unreadCacheDirty = true;
        _exteriorHeightPercent = SnapshotJson.SanitizeExteriorHeightPercent(_session.UiSettings.ExteriorHeightPercent);
        _alwaysOnTop = _session.UiSettings.AlwaysOnTop;
        _frameGuard = new SessionFrameGuard(DateTimeOffset.UtcNow);

        if (userArgs.Contains("--dev-rich"))
            Sim.GrantResources(50_000, 5_000);
        else if (_devStoryMode)
            Sim.GrantResources(3_000, 200);

        _session.Start();

        if (_storyLoadError is not null)
            ShowStatusToast($"⚠ 스토리 대본 로드 실패: {_storyLoadError}", _clock.Elapsed.TotalSeconds, 10.0);
    }

    private void OnStoryStateMutated() => _unreadCacheDirty = true;

    private static IReadOnlyList<StoryChapterData> LoadStoryChapters(out string? loadError)
    {
        loadError = null;
        var chapters = new List<StoryChapterData>();
        try
        {
            string? json = null;

            // 1순위: Godot 리소스 경로(개발 프로젝트 및 Export PCK 내부 모두 지원)
            if (Godot.FileAccess.FileExists(StoryChapter0ResPath))
            {
                using var file = Godot.FileAccess.Open(StoryChapter0ResPath, Godot.FileAccess.ModeFlags.Read);
                if (file is not null)
                    json = file.GetAsText();
            }

            // 2순위(개발 폴백): 프로젝트 실제 파일 경로
            if (string.IsNullOrWhiteSpace(json))
            {
                string globalPath = ProjectSettings.GlobalizePath(StoryChapter0ResPath);
                if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
                    json = File.ReadAllText(globalPath);
            }

            // 3순위(Export 외부 파일 폴백, M-D): 실행 파일 옆 data/story_ch0.json
            if (string.IsNullOrWhiteSpace(json))
            {
                string? exeDir = Path.GetDirectoryName(OS.GetExecutablePath());
                if (!string.IsNullOrWhiteSpace(exeDir))
                {
                    string adjacentPath = Path.Combine(exeDir, "data", "story_ch0.json");
                    if (File.Exists(adjacentPath))
                        json = File.ReadAllText(adjacentPath);
                }
            }

            if (!string.IsNullOrWhiteSpace(json))
            {
                var ch0 = StoryScriptLoader.LoadFromJson(json);
                chapters.Add(ch0);
            }
            else
            {
                loadError = $"{StoryChapter0ResPath} 파일을 찾을 수 없습니다(PCK/data 폴더 확인 필요).";
                GD.PushError($"스토리 대본 로드 실패: {loadError}");
            }
        }
        catch (Exception e)
        {
            loadError = e.Message;
            GD.PushError($"스토리 대본 로드 실패({StoryChapter0ResPath}): {e.Message}");
        }

        return chapters;
    }

    private void ReleaseStartupFocus()
    {
        IntPtr to = WindowStyles.ReleaseForeground(NativeHandle());
        if (_devStrokes)
            GD.Print(to == IntPtr.Zero ? "focus: not taken or not released" : $"focus: released to window 0x{to:X}");
    }

    private bool AcquireSingleInstance()
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool createdNew);
        if (createdNew) return true;
        _instanceMutex.Dispose();
        _instanceMutex = null;
        return false;
    }

    private static IntPtr NativeHandle() =>
        (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);

    private void StartListener()
    {
        _listener = new DesktopListener(_counter);
        try
        {
            _listener.Start();
        }
        catch (Exception e)
        {
            _listenerError = e.Message;
            GD.PushError($"전역 키보드 감지 시작 실패: {e.Message}");
            _listener.Dispose();
            _listener = null;
        }
    }

    public override void _Process(double delta)
    {
        int[] strokes = _counter.Drain();
        double now = _clock.Elapsed.TotalSeconds;
        _buffs.Add(strokes, now);

        double[] mults =
        {
            _buffs[KeyGroup.Fuel].Multiplier(now),
            _buffs[KeyGroup.Engine].Multiplier(now),
            _buffs[KeyGroup.Inn].Multiplier(now),
            _buffs[KeyGroup.Workshop].Multiplier(now),
        };

        // H1 프레임 처리 계약: (1) 시스템 이벤트 드레인 → (2) 벽시계 30초/잠금 60분 오프라인 판정 → (3) 5초 상한 실시간 Tick
        DateTimeOffset utcNow = DateTimeOffset.UtcNow;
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

        if (_log != null && _log.Add(strokes, DateTime.Now) is { } record)
            AppendLog(record);

        if (_listener?.ConsumeLayoutChanged() == true)
            ApplyState(_state);

        // 강제 컷신(오프닝·튜토리얼) 감지 및 비포커스 자동 확장
        SyncForcedCutscene();

        float visualDt = (float)Math.Clamp(delta, 0.0, 0.25);
        UpdateVisualizer(strokes, now, visualDt);
        if (_state != DockState.Collapsed)
            _exterior.Update(visualDt, Sim, _scale, new Vector2(_winSize.X, _winSize.Y));

        _cutscene.Update(visualDt);
        _cutscene.UpdateLayout(new Vector2(_winSize.X, _winSize.Y), _hudRect, _scale);

        // L-G: 접힘 중엔 말풍선만 보류해 펼쳤을 때 대사 유실을 막는다. Phase 3D 오디오 결합 시 접힘 알림음 정책(M4)을 확정한다.
        bool canShowBubble = _state != DockState.Collapsed && !_cutscene.IsActive;
        _bubble.Update(visualDt, Story, canShowBubble);

        UpdateBadgeLayout();
        UpdateHoverOpacityAndClickThrough(visualDt);

        if (_devStrokes) DevPrintStrokes(strokes, delta);
        if (_devDiag && (_diagTimer += delta) >= 3)
        {
            _diagTimer = 0;
            Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
            string levels = string.Join("/", Enumerable.Range(1, 4).Select(g => _buffs[(KeyGroup)g].Level(now).ToString("0.00")));
            GD.Print($"diag t={now:0} state={_state} view={_view} cut={_cutscene.IsActive} opacity={_currentOpacity:0.00} motion={Sim.MotionState} " +
                     $"sec={Sim.Section} stops={Sim.SectionStops} coins={Sim.Coins:0} gears={Sim.Gears:0} leg={Sim.LegProgressRatio * 100:0}% " +
                     $"crew={Sim.Crew.Count} unread={Story.UnreadJournalCount} pendingCut={Story.PendingCutsceneCount} bub={Story.PendingBubbleCount} away={_session.IsAway} " +
                     $"{WindowStyles.Describe(NativeHandle())} clickThrough={_clickThrough} mouseLocal={local} levels={levels} " +
                     $"{_listener?.Describe() ?? "listener=none"}");
        }
        if (_devCycle && (_cycleTimer += delta) >= 4)
        {
            _cycleTimer = 0;
            ApplyState(_state switch { DockState.Docked => DockState.Expanded, DockState.Expanded => DockState.Collapsed, _ => DockState.Docked });
        }

        if (_state != DockState.Collapsed || _visualizerActive)
        {
            _redrawTimer = 0;
            QueueRedraw();
        }
        else if ((_redrawTimer += delta) >= 0.5)
        {
            _redrawTimer = 0;
            QueueRedraw();
        }
    }

    private void SyncForcedCutscene()
    {
        if (_cutscene.IsActive || _state == DockState.Collapsed) return;
        if (Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var forced) && forced is not null)
        {
            OpenCutscene(forced, isReplay: false);
        }
    }

    private void OpenCutscene(NarrativePresentation presentation, bool isReplay)
    {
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

    // ---- 창 상태 & 레이아웃 ----

    private void ApplyState(DockState state)
    {
        _state = state;
        int screen = DisplayServer.GetPrimaryScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        _scale = DisplayServer.ScreenGetDpi(screen) / 96f;
        if (Taskbar.IsAutoHide())
            usable = new Rect2I(usable.Position, usable.Size.X, usable.Size.Y - AutoHideGap);

        int collapsed = Px(CollapsedDp);
        // M9: 구역 상세·일지·승무원 탭과 컷신 오버레이는 55% 높이, 외부 주행 뷰만 40~60% 가변 높이
        float expandedRatio = (!_cutscene.IsActive && _view == ActiveView.ExteriorView)
            ? _exteriorHeightPercent / 100f
            : ExpandedHeightRatio;

        // L-C: 720p·125% 등 작은 화면·고DPI에서 18% 높이가 HUD(108dp+여백)보다 작아 _hudRect.Y가 음수가 되지 않게 최소 높이 보장
        int minDockedH = Mathf.CeilToInt((HudDp.Y + 16f) * _scale);
        int dockedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * DockedHeightRatio), minDockedH));
        int expandedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * expandedRatio), minDockedH));

        Rect2I win = state switch
        {
            DockState.Collapsed => new Rect2I(usable.End.X - collapsed, usable.End.Y - collapsed, collapsed, collapsed),
            DockState.Expanded => BottomStrip(usable, expandedH),
            _ => BottomStrip(usable, dockedH),
        };
        _winSize = win.Size;
        DisplayServer.WindowSetSize(win.Size);
        DisplayServer.WindowSetPosition(win.Position);

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsed, collapsed);
            _handleRect = _hudRect;
            _stayBtnRect = _exteriorBtnRect = _expandedRect = _expandedCloseRect = new Rect2();
            _tabInteriorRect = _tabExteriorRect = _tabJournalRect = _tabCrewRect = new Rect2();
            _devBtnRect = new Rect2();
        }
        else
        {
            var hud = HudDp * _scale;
            _hudRect = new Rect2(Px(MarginDp), Mathf.Max(Px(4), win.Size.Y - hud.Y - Px(8)), hud.X, hud.Y);
            float handle = Px(HandleDp);
            _handleRect = new Rect2(_hudRect.End.X - handle - Px(6), _hudRect.Position.Y + Px(6), handle, handle);

            float btnW = Px(58), btnH = Px(22);
            _stayBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _handleRect.End.Y + Px(5), btnW, btnH);
            _exteriorBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _stayBtnRect.End.Y + Px(5), btnW, btnH);

            if (state == DockState.Expanded)
            {
                float panelW = Mathf.Min(win.Size.X - Px(MarginDp) * 2, Px(920));
                float topPad = Px(10);
                float gap = Px(8);
                float availableH = _hudRect.Position.Y - topPad - gap;
                float panelH = Mathf.Max(Px(80), availableH);
                if (panelH > availableH && availableH > 0) panelH = availableH;
                _expandedRect = new Rect2(Px(MarginDp), topPad, panelW, panelH);
                _expandedCloseRect = new Rect2(_expandedRect.End.X - handle - Px(8), _expandedRect.Position.Y + Px(8), handle, handle);

                float tabY = _expandedRect.Position.Y + Px(8);
                float tabH = Px(24);
                float tabW = Px(88);
                float tabGap = Px(6);
                _tabInteriorRect = new Rect2(_expandedRect.Position.X + Px(12), tabY, tabW, tabH);
                _tabExteriorRect = new Rect2(_tabInteriorRect.End.X + tabGap, tabY, tabW, tabH);
                _tabJournalRect = new Rect2(_tabExteriorRect.End.X + tabGap, tabY, tabW, tabH);
                _tabCrewRect = new Rect2(_tabJournalRect.End.X + tabGap, tabY, tabW, tabH);
            }
            else
            {
                _expandedRect = _expandedCloseRect = new Rect2();
                _tabInteriorRect = _tabExteriorRect = _tabJournalRect = _tabCrewRect = new Rect2();
            }

            if (_devStoryMode)
            {
                float devW = Px(58), devH = Px(20);
                if (state == DockState.Expanded && !_cutscene.IsActive && IsPanelExpandedView)
                {
                    _devBtnRect = new Rect2(_expandedCloseRect.Position.X - devW - Px(6), _expandedRect.Position.Y + Px(9), devW, devH);
                }
                else if (state == DockState.Expanded)
                {
                    _devBtnRect = new Rect2(_winSize.X - devW - Px(14), Px(10), devW, devH);
                }
                else
                {
                    float aboveY = _hudRect.Position.Y - devH - Px(4);
                    _devBtnRect = aboveY >= Px(2)
                        ? new Rect2(_hudRect.End.X - devW, aboveY, devW, devH)
                        : new Rect2(_hudRect.End.X + Px(8), _hudRect.Position.Y, devW, devH);
                }
            }
            else
            {
                _devBtnRect = new Rect2();
            }
        }

        _cutscene.UpdateLayout(new Vector2(_winSize.X, _winSize.Y), _hudRect, _scale);
        UpdateBadgeLayout();
        ApplyOverlayStyle();
        _clickThrough = false;
        UpdateHoverOpacityAndClickThrough(0.1f, force: true);
        UpdateMenus();
        QueueRedraw();
    }

    private int UnreadDialogueBadgeCount()
    {
        if (!_unreadCacheDirty)
            return _cachedUnreadDialogueCount;

        int count = 0;
        var journal = Story.Journal;
        var pending = Story.PendingCutsceneIds;
        if (pending.Count == 0)
        {
            for (int i = 0; i < journal.Count; i++)
            {
                if (!journal[i].IsRead) count++;
            }
        }
        else
        {
            _pendingCutsceneIdScratch.Clear();
            for (int i = 0; i < pending.Count; i++)
                _pendingCutsceneIdScratch.Add(pending[i]);

            for (int i = 0; i < journal.Count; i++)
            {
                if (!journal[i].IsRead && !_pendingCutsceneIdScratch.Contains(journal[i].SourceId))
                    count++;
            }
        }

        _cachedUnreadDialogueCount = count;
        _unreadCacheDirty = false;
        return count;
    }

    /// <summary>
    /// L-C: 우측 공간이 부족한 작은 해상도·고DPI에서도 배지(특히 밤사이 정산)가 숨겨지지 않도록
    /// HUD 우측 1단 → 우측 상단 2/3단 줄바꿈 → 폭 축약 순으로 배치한다.
    /// </summary>
    private void UpdateBadgeLayout()
    {
        _sceneBadgeRect = _journalBadgeRect = _offlineBadgeRect = new Rect2();
        bool hudVisible = _state != DockState.Collapsed && !(_view == ActiveView.ExteriorView && _hideHudInExterior && !_cutscene.IsActive);
        if (!hudVisible) return;

        float rightStartX = _hudRect.End.X + Px(8);
        float maxRightX = _winSize.X - Px(8);
        float bh = Px(28);
        float rowGap = Px(4);
        float colGap = Px(6);

        float bx = rightStartX;
        float by = _hudRect.End.Y - bh;

        Rect2 PlaceBadge(float preferredW)
        {
            float availRowW = maxRightX - rightStartX;
            if (availRowW >= Px(72))
            {
                float w = Mathf.Min(preferredW, availRowW);
                if (bx + w > maxRightX)
                {
                    float nextY = by - bh - rowGap;
                    if (nextY >= Px(4))
                    {
                        by = nextY;
                        bx = rightStartX;
                    }
                    else
                    {
                        w = Mathf.Max(Px(60), maxRightX - bx);
                    }
                }
                if (bx + Px(48) <= maxRightX)
                {
                    var rect = new Rect2(bx, by, Mathf.Min(w, maxRightX - bx), bh);
                    bx = rect.End.X + colGap;
                    return rect;
                }
            }

            // 극단적으로 좁은 창 폴백: HUD 좌측 상단 위로 배치
            float fallbackY = Mathf.Max(Px(4), _hudRect.Position.Y - bh - rowGap);
            float fallbackW = Mathf.Min(preferredW, _winSize.X - Px(16));
            return new Rect2(Px(MarginDp), fallbackY, fallbackW, bh);
        }

        // 다른 UI 수령 경로가 없는 밤사이 정산 배지를 최우선 배치
        if (Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds)
            _offlineBadgeRect = PlaceBadge(Px(108));

        if (Story.CountPendingCutscenes(CutsceneDisplayMode.Notification) > 0)
            _sceneBadgeRect = PlaceBadge(Px(108));

        if (UnreadDialogueBadgeCount() > 0)
            _journalBadgeRect = PlaceBadge(Px(112));
    }

    private bool IsOverNotificationBadge(Vector2 local) =>
        (_sceneBadgeRect.Size.X > 1f && _sceneBadgeRect.HasPoint(local))
        || (_journalBadgeRect.Size.X > 1f && _journalBadgeRect.HasPoint(local))
        || (_offlineBadgeRect.Size.X > 1f && _offlineBadgeRect.HasPoint(local));

    private void DismissNonForcedCutsceneIfOpen()
    {
        if (_cutscene.IsActive && !_cutscene.IsForcedActive)
        {
            _cutscene.CloseWithoutComplete();
            _preCutsceneState = null;
        }
    }

    private void SwitchToNormalBar()
    {
        DismissNonForcedCutsceneIfOpen();
        _view = ActiveView.NormalBar;
        _hideHudInExterior = false;
        ApplyState(DockState.Docked);
    }

    private void SwitchToExteriorView(bool expanded, bool hideHud = true)
    {
        DismissNonForcedCutsceneIfOpen();
        _view = ActiveView.ExteriorView;
        _hideHudInExterior = hideHud;
        ApplyState(expanded ? DockState.Expanded : DockState.Docked);
    }

    private void SwitchToInteriorView()
    {
        DismissNonForcedCutsceneIfOpen();
        _view = ActiveView.InteriorView;
        _hideHudInExterior = false;
        ApplyState(DockState.Expanded);
    }

    private void SwitchToJournalView()
    {
        DismissNonForcedCutsceneIfOpen();
        _view = ActiveView.JournalView;
        _hideHudInExterior = false;
        ApplyState(DockState.Expanded);
    }

    private void SwitchToCrewView()
    {
        DismissNonForcedCutsceneIfOpen();
        _view = ActiveView.CrewView;
        _hideHudInExterior = false;
        ApplyState(DockState.Expanded);
    }

    private int Px(float dp) => Mathf.RoundToInt(dp * _scale);

    private static Rect2I BottomStrip(Rect2I usable, int height) =>
        new(usable.Position.X, usable.End.Y - height, usable.Size.X, height);

    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

    /// <summary>
    /// 창 상태 × 뷰 모드 × 불투명/클릭 투과 규칙(PHASE2_TECH 3절, PHASE3_TECH 4.1절 M9):
    /// - 컷신 재생 중: 불투명(1.0), 컷신 카드·HUD·배지 영역만 클릭 수신하고 바깥은 투과.
    /// - 일반 뷰(NormalBar): HUD·배지 위 불투명 + 클릭 수신, 그 외 창 영역 호버 시 반투명(0.40) + 클릭 투과(말풍선도 투과).
    /// - 외부 주행 뷰(ExteriorView): 불투명 유지 + 창 전체 클릭 수신.
    /// - 구역 상세·일지·승무원 뷰(55%): 불투명 유지, 패널·HUD·배지 영역만 클릭 수신하고 바깥 여백은 투과.
    /// </summary>
    private void UpdateHoverOpacityAndClickThrough(float dt, bool force = false)
    {
        Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        var windowRect = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        bool cursorInWindow = windowRect.HasPoint(local);
        bool overBadge = IsOverNotificationBadge(local);
        bool overDevBtn = _devStoryMode && _devBtnRect.Size.X > 1f && _devBtnRect.HasPoint(local);

        float targetOpacity = 1.0f;
        bool clickThrough;

        if (_state == DockState.Collapsed)
        {
            clickThrough = !_hudRect.HasPoint(local);
        }
        else if (_cutscene.IsActive)
        {
            targetOpacity = 1.0f;
            clickThrough = !(_cutscene.PanelRect.HasPoint(local) || _hudRect.HasPoint(local) || overBadge || overDevBtn);
        }
        else if (_view == ActiveView.ExteriorView)
        {
            targetOpacity = 1.0f;
            clickThrough = false;
        }
        else if (IsPanelExpandedView && _state == DockState.Expanded)
        {
            targetOpacity = 1.0f;
            clickThrough = !_interior.IsDragging && !(_hudRect.HasPoint(local) || _expandedRect.HasPoint(local) || overBadge || overDevBtn);
        }
        else
        {
            bool overHud = _hudRect.HasPoint(local) || overBadge || overDevBtn;
            if (overHud)
            {
                targetOpacity = 1.0f;
                clickThrough = false;
            }
            else if (cursorInWindow)
            {
                targetOpacity = HoverFadeOpacity;
                clickThrough = true;
            }
            else
            {
                targetOpacity = 1.0f;
                clickThrough = true;
            }
        }

        // 부드러운 알파 전환 (약 0.12초)
        float blend = force ? 1f : (1f - Mathf.Exp(-dt * 18f));
        _currentOpacity = Mathf.Lerp(_currentOpacity, targetOpacity, blend);
        if (Mathf.Abs(_currentOpacity - targetOpacity) < 0.01f)
            _currentOpacity = targetOpacity;
        Modulate = new Color(1f, 1f, 1f, _currentOpacity);

        bool restored = WindowStyles.SetClickThrough(NativeHandle(), clickThrough);
        if (restored && (_devDiag || _devStrokes))
            GD.Print($"style: overlay style was stripped and restored (state={_state})");
        if (_devDiag && (force || clickThrough != _clickThrough))
            GD.Print($"clickThrough -> {clickThrough} view={_view} cut={_cutscene.IsActive} opacity={_currentOpacity:0.00} mouseLocal={local}");
        _clickThrough = clickThrough;
    }

    // ---- 입력 처리 ----

    public override void _UnhandledInput(InputEvent e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        // 0. --dev-story 전용 [DEV] 미니 버튼 클릭 (컷신/확장/외부/기본 바 공통)
        if (_devStoryMode && _state != DockState.Collapsed
            && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } devMb
            && _devBtnRect.Size.X > 1f && _devBtnRect.HasPoint(devMb.Position))
        {
            ShowDevMenu();
            return;
        }

        // 1. 컷신 오버레이 활성 시 컷신 입력 최우선 처리
        if (_cutscene.IsActive)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
            {
                if (!_cutscene.IsForcedActive)
                {
                    _cutscene.CloseWithoutComplete();
                    FinishCutsceneSession();
                }
                return;
            }

            if (_cutscene.HandleInput(e, out var completedCut, out bool dismissed, out bool wasReplay))
            {
                if (completedCut is not null)
                {
                    if (!wasReplay)
                    {
                        Story.CompleteCutscene(completedCut.SourceId);
                        Story.MarkJournalRead(completedCut.EntryId);
                    }
                    FinishCutsceneSession();
                }
                else if (dismissed)
                {
                    FinishCutsceneSession();
                }
                QueueRedraw();
                return;
            }
        }

        // 2. 휠클릭(중간 버튼): 확장/외부 뷰에서 즉시 일반 뷰로 전환
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            if (_view != ActiveView.NormalBar || _state != DockState.Docked)
                SwitchToNormalBar();
            return;
        }

        // 3. 외부 주행 뷰에서 우클릭: 커서 위치에 뷰 전용 메뉴 팝업
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            ShowViewContextMenu();
            return;
        }

        // 4. 확장 패널 뷰별 입력 우선 처리(구역 상세 / 일지 / 승무원)
        if (!_cutscene.IsActive && _state == DockState.Expanded)
        {
            if (_view == ActiveView.InteriorView && _interior.HandleInput(e, _expandedRect, Sim, now, _scale))
            {
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.JournalView && _journal.HandleInput(e, _expandedRect, _session, _scale, out var requestedCut, out bool isReplay))
            {
                if (requestedCut is not null)
                    OpenCutscene(requestedCut, isReplay);
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.CrewView && _crew.HandleInput(e, _expandedRect, _session, now, _scale))
            {
                QueueRedraw();
                return;
            }
        }

        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (_devDiag)
        {
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} view={_view} cut={_cutscene.IsActive} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }

        if (_state == DockState.Collapsed)
        {
            SwitchToNormalBar();
            SyncForcedCutscene();
            return;
        }

        // 5. 확장 상태 상단 4탭 & 축소 버튼
        if (!_cutscene.IsActive && _state == DockState.Expanded && mb.ButtonIndex == MouseButton.Left && !(_view == ActiveView.ExteriorView && _hideHudInExterior))
        {
            if (ExpandedCloseHitRect().HasPoint(mb.Position))
            {
                SwitchToNormalBar();
                return;
            }
            if (_tabInteriorRect.HasPoint(mb.Position))
            {
                SwitchToInteriorView();
                return;
            }
            if (_tabExteriorRect.HasPoint(mb.Position))
            {
                SwitchToExteriorView(expanded: true, hideHud: false);
                return;
            }
            if (_tabJournalRect.HasPoint(mb.Position))
            {
                SwitchToJournalView();
                return;
            }
            if (_tabCrewRect.HasPoint(mb.Position))
            {
                SwitchToCrewView();
                return;
            }
        }

        // 6. 우체통/알림 배지 & HUD 버튼들
        bool hudVisible = !(_view == ActiveView.ExteriorView && _hideHudInExterior && !_cutscene.IsActive);
        if (hudVisible)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_sceneBadgeRect.Size.X > 1f && _sceneBadgeRect.HasPoint(mb.Position))
                {
                    if (!_cutscene.IsForcedActive && Story.TryPeekCutscene(CutsceneDisplayMode.Notification, out var notif) && notif is not null)
                    {
                        OpenCutscene(notif, isReplay: false);
                        QueueRedraw();
                    }
                    return;
                }
                if (_journalBadgeRect.Size.X > 1f && _journalBadgeRect.HasPoint(mb.Position))
                {
                    if (!_cutscene.IsForcedActive)
                    {
                        _journal.FocusUnread(Story);
                        SwitchToJournalView();
                        QueueRedraw();
                    }
                    return;
                }
                if (_offlineBadgeRect.Size.X > 1f && _offlineBadgeRect.HasPoint(mb.Position))
                {
                    var claim = _session.ClaimOfflineRewards();
                    double totalFuel = claim.FuelToTank + claim.FuelToSurplus;
                    ShowStatusToast($"밤사이 정산 수령 완료 (+연료 {totalFuel:0.0}, +톱니 {claim.GearsClaimed:0.0})", now);
                    UpdateBadgeLayout();
                    QueueRedraw();
                    return;
                }
                if (_stayBtnRect.HasPoint(mb.Position))
                {
                    Sim.ToggleStay();
                    QueueRedraw();
                    return;
                }
                if (_exteriorBtnRect.HasPoint(mb.Position))
                {
                    if (_cutscene.IsForcedActive) return;
                    if (_view == ActiveView.ExteriorView)
                        SwitchToNormalBar();
                    else
                        SwitchToExteriorView(expanded: true, hideHud: true);
                    return;
                }
            }

            if (HandleHitRect().HasPoint(mb.Position))
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (_cutscene.IsForcedActive) return;
                    if (_state == DockState.Docked)
                        SwitchToInteriorView();
                    else
                        SwitchToNormalBar();
                }
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    if (_cutscene.IsActive)
                    {
                        _cutscene.CloseWithoutComplete();
                        _preCutsceneState = null;
                    }
                    ApplyState(DockState.Collapsed);
                }
                return;
            }
        }

        // 7. --dev-story 모드에서는 기본 바/확장 패널 우클릭으로도 뷰 메뉴([DEV] 테스트 단축 포함) 열기
        if (_devStoryMode && !_cutscene.IsActive && mb.ButtonIndex == MouseButton.Right)
        {
            ShowViewContextMenu();
        }
    }

    private void ShowStatusToast(string text, double now, double durationSeconds = 4.0)
    {
        _statusToastText = text;
        _statusToastUntil = now + durationSeconds;
    }

    private void ShowViewContextMenu()
    {
        if (_viewMenu == null) return;
        UpdateMenus();
        Vector2I screenPos = DisplayServer.MouseGetPosition();
        _viewMenu.Position = screenPos;
        _viewMenu.ResetSize();
        _viewMenu.Popup();
    }

    private Rect2 HandleHitRect()
    {
        float grow = (Px(HandleHitDp) - _handleRect.Size.X) / 2f;
        return _handleRect.Grow(grow).Intersection(_hudRect);
    }

    private Rect2 ExpandedCloseHitRect()
    {
        float grow = (Px(HandleHitDp) - _expandedCloseRect.Size.X) / 2f;
        return _expandedCloseRect.Grow(grow);
    }

    // ---- 렌더링 ----

    public override void _Draw()
    {
        double now = _clock.Elapsed.TotalSeconds;
        var brass = UiStyle.Brass;
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.94f);

        if (_state == DockState.Collapsed)
        {
            DrawRect(_hudRect, dark);
            DrawRect(_hudRect, brass, filled: false, width: Mathf.Max(1, Px(2)));
            float pad = Px(8);
            DrawGaugeBars(new Rect2(pad, pad, _hudRect.Size.X - pad * 2, _hudRect.Size.Y - pad * 2), compact: true);

            // 접힌 미니 탭에서도 새 장면/미확인 대사/오프라인 정산이 있으면 우측 상단 알림 점 표시
            bool hasAlert = Story.PendingCutsceneCount > 0 || UnreadDialogueBadgeCount() > 0
                || (Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds);
            if (hasAlert)
                DrawCircle(new Vector2(_hudRect.End.X - Px(8), _hudRect.Position.Y + Px(8)), Px(4), UiStyle.AlertAmber);
            return;
        }

        var winVec = new Vector2(_winSize.X, _winSize.Y);

        // 1. 외부 주행 배경 (기본 불투명; 일반 뷰 호버 시 Main.Modulate가 창 전체를 반투명화)
        var fullViewport = new Rect2(Vector2.Zero, winVec);
        _exterior.Draw(this, fullViewport, Sim, _buffs, now, _scale);

        // 외부 주행 뷰에서 HUD 숨김(순수 풍경) 시: 비방해 말풍선 + 은은한 조작 힌트만 표시
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior)
        {
            _bubble.Draw(this, winVec, _exterior.TrainBounds, new Rect2(), panelCoversCenter: false, _scale);
            DrawString(ThemeDB.FallbackFont, new Vector2(_winSize.X - Px(230), _winSize.Y - Px(10)),
                "우클릭: 뷰 메뉴  |  휠클릭: 일반 뷰",
                HorizontalAlignment.Right, Px(218), Px(FontDp - 1), new Color(0.95f, 0.90f, 0.78f, 0.65f));
            if (_devStoryMode && _devBtnRect.Size.X > 1f)
                DrawDevButton();
            return;
        }

        // 2. 컷신 오버레이 또는 확장 4탭 패널
        if (_cutscene.IsActive)
        {
            _cutscene.Draw(this, winVec, _hudRect, _scale);
        }
        else if (_state == DockState.Expanded)
        {
            DrawExpandedChrome(brass, dark, now);
        }

        // 3. 비방해 말풍선 (컷신 재생 중엔 숨김, 일반 뷰 호버 시 창과 함께 반투명, 클릭 투과)
        if (!_cutscene.IsActive)
        {
            bool panelCoversCenter = _state == DockState.Expanded && IsPanelExpandedView;
            _bubble.Draw(this, winVec, _exterior.TrainBounds, _hudRect, panelCoversCenter, _scale);
        }

        // 4. 좌측 하단 컴팩트 HUD + 우측 알림/우체통 배지 + (--dev-story 전용) [DEV] 버튼
        DrawCompactHud(brass, dark, now);
        DrawNotificationBadges(brass, now);
        if (_devStoryMode && _devBtnRect.Size.X > 1f)
            DrawDevButton();

        if (_statusToastText != null && now <= _statusToastUntil)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(_hudRect.Position.X + Px(4), _hudRect.Position.Y - Px(6)),
                _statusToastText, HorizontalAlignment.Left, _winSize.X - Px(40), Px(FontDp - 1), UiStyle.BrassBright);
        }
        else if (_storyLoadError != null)
        {
            DrawString(ThemeDB.FallbackFont, _hudRect.Position + new Vector2(Px(4), -Px(6)),
                $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}",
                HorizontalAlignment.Left, _winSize.X - Px(40), Px(FontDp - 1), new Color(1f, 0.55f, 0.32f));
        }
        else if (_listenerError != null)
        {
            DrawString(ThemeDB.FallbackFont, _hudRect.Position + new Vector2(Px(10), -Px(6)), $"키보드 감지 실패: {_listenerError}",
                HorizontalAlignment.Left, -1, Px(FontDp + 1), new Color(1, 0.4f, 0.4f));
        }
    }

    private void DrawDevButton()
    {
        var font = ThemeDB.FallbackFont;
        DrawRect(_devBtnRect, new Color(0.24f, 0.14f, 0.08f, 0.94f));
        DrawRect(_devBtnRect, UiStyle.AlertAmber, filled: false, width: Mathf.Max(1f, Px(1.4f)));
        string label = $"DEV {_simSpeedScale:0}×";
        DrawString(font, _devBtnRect.Position + new Vector2(Px(2), Px(14)), label,
            HorizontalAlignment.Center, _devBtnRect.Size.X - Px(4), Px(FontDp - 1.5f), UiStyle.BrassBright);
    }

    private void DrawExpandedChrome(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2));

        if (IsPanelExpandedView)
        {
            DrawRect(_expandedRect, UiStyle.PanelBg);
            DrawRect(_expandedRect, brass, filled: false, width: borderW);
            DrawLine(_expandedRect.Position + new Vector2(0, Px(38)),
                new Vector2(_expandedRect.End.X, _expandedRect.Position.Y + Px(38)),
                UiStyle.BrassDim, Mathf.Max(1, Px(1)));
        }

        int unreadDialogue = UnreadDialogueBadgeCount();
        string journalLabel = unreadDialogue > 0 ? $"일지 ({unreadDialogue})" : "일지";
        int unassignedCrew = Sim.Crew.Count(c => !c.IsAssigned);
        string crewLabel = unassignedCrew > 0 ? $"승무원 (!{unassignedCrew})" : $"승무원 ({Sim.Crew.Count})";

        DrawTab(_tabInteriorRect, "구역 상세", _view == ActiveView.InteriorView, brass, font, highlightDot: false);
        DrawTab(_tabExteriorRect, "외부 주행", _view == ActiveView.ExteriorView, brass, font, highlightDot: false);
        DrawTab(_tabJournalRect, journalLabel, _view == ActiveView.JournalView, brass, font, highlightDot: unreadDialogue > 0);
        DrawTab(_tabCrewRect, crewLabel, _view == ActiveView.CrewView, brass, font, highlightDot: unassignedCrew > 0);

        if (IsPanelExpandedView)
        {
            string info = _view switch
            {
                ActiveView.InteriorView => $"보유 {Sim.TotalCarCount}칸 | 하중 ×{Sim.LoadMultiplier:0.0} | 속도 ×{Sim.CurrentSpeedMultiplier:0.00}",
                ActiveView.JournalView => $"{Sim.Section}구간 정차 {Sim.SectionStops}/{Sim.RequiredStopsForCurrentSection} | 기억 조각 {Story.MemoryFragments}",
                ActiveView.CrewView => $"합류 {Sim.Crew.Count}명 | 배치 {Sim.Crew.Count(c => c.IsAssigned)}명",
                _ => "",
            };
            float infoLeft = _tabCrewRect.End.X + Px(12);
            float infoRight = (_devStoryMode && _devBtnRect.Size.X > 1f) ? _devBtnRect.Position.X : _expandedCloseRect.Position.X;
            float infoMaxW = infoRight - infoLeft - Px(10);
            if (infoMaxW > Px(60))
            {
                DrawString(font, new Vector2(infoLeft, _expandedRect.Position.Y + Px(24)), info,
                    HorizontalAlignment.Left, infoMaxW, Px(FontDp - 0.5f), new Color(0.86f, 0.82f, 0.72f));
            }
        }

        DrawRect(_expandedCloseRect, brass);
        var c = _expandedCloseRect.GetCenter();
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, -h), c + new Vector2(0, h), dark, borderW);
        DrawLine(c + new Vector2(0, h), c + new Vector2(w, -h), dark, borderW);

        switch (_view)
        {
            case ActiveView.InteriorView:
                _interior.Draw(this, _expandedRect, Sim, _buffs, now, _scale);
                break;
            case ActiveView.JournalView:
                _journal.Draw(this, _expandedRect, _session, _scale);
                break;
            case ActiveView.CrewView:
                _crew.Draw(this, _expandedRect, _session, now, _scale);
                break;
        }
    }

    private void DrawTab(Rect2 r, string text, bool active, Color brass, Font font, bool highlightDot)
    {
        DrawRect(r, active ? new Color(0.32f, 0.24f, 0.14f, 0.96f) : new Color(0.14f, 0.13f, 0.19f, 0.88f));
        DrawRect(r, active ? brass : new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1, Px(1.5f)));
        DrawString(font, r.Position + new Vector2(Px(4), Px(16)), text,
            HorizontalAlignment.Center, r.Size.X - Px(8), Px(FontDp - 0.5f), active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
        if (highlightDot && !active)
            DrawCircle(new Vector2(r.End.X - Px(6), r.Position.Y + Px(6)), Px(2.8f), UiStyle.UnreadDot);
    }

    private void DrawNotificationBadges(Color brass, double now)
    {
        var font = ThemeDB.FallbackFont;
        float pulse = 0.75f + 0.25f * Mathf.Sin((float)(now * 3.6));

        int pendingNotifCutscenes = Story.CountPendingCutscenes(CutsceneDisplayMode.Notification);
        if (_sceneBadgeRect.Size.X > 1f && pendingNotifCutscenes > 0)
        {
            string label = pendingNotifCutscenes > 1 ? $"▶ 새 장면 ({pendingNotifCutscenes})" : "▶ 새 장면";
            DrawRect(_sceneBadgeRect, new Color(0.36f, 0.22f, 0.10f, 0.96f));
            DrawRect(_sceneBadgeRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse),
                filled: false, width: Mathf.Max(1.5f, Px(1.6f)));
            DrawString(font, _sceneBadgeRect.Position + new Vector2(Px(4), Px(18)), label,
                HorizontalAlignment.Center, _sceneBadgeRect.Size.X - Px(8), Px(FontDp - 1), UiStyle.BrassBright);
        }

        int unreadDialogue = UnreadDialogueBadgeCount();
        if (_journalBadgeRect.Size.X > 1f && unreadDialogue > 0)
        {
            string label = $"✉ 놓친 대사 {unreadDialogue}";
            DrawRect(_journalBadgeRect, new Color(0.16f, 0.14f, 0.22f, 0.95f));
            DrawRect(_journalBadgeRect, brass, filled: false, width: Mathf.Max(1f, Px(1.4f)));
            DrawCircle(new Vector2(_journalBadgeRect.Position.X + Px(8), _journalBadgeRect.GetCenter().Y), Px(3), UiStyle.UnreadDot);
            DrawString(font, _journalBadgeRect.Position + new Vector2(Px(12), Px(18)), label,
                HorizontalAlignment.Center, _journalBadgeRect.Size.X - Px(16), Px(FontDp - 1), UiStyle.TextPrimary);
        }

        if (_offlineBadgeRect.Size.X > 1f && Sim.HasPendingOfflineRewards)
        {
            DrawRect(_offlineBadgeRect, new Color(0.14f, 0.19f, 0.24f, 0.95f));
            DrawRect(_offlineBadgeRect, UiStyle.SuccessMint, filled: false, width: Mathf.Max(1f, Px(1.4f)));
            DrawString(font, _offlineBadgeRect.Position + new Vector2(Px(4), Px(18)), "🌙 밤사이 정산",
                HorizontalAlignment.Center, _offlineBadgeRect.Size.X - Px(8), Px(FontDp - 1), UiStyle.SuccessMint);
        }
    }

    private void DrawCompactHud(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2));
        DrawRect(_hudRect, dark);
        DrawRect(_hudRect, brass, filled: false, width: borderW);

        string motionText = Sim.MotionState switch
        {
            TrainMotionState.DockedAtStation => $"정차({Sim.DwellRemainingSeconds:0}s)",
            TrainMotionState.StayingAtStation => "머무르는 중",
            TrainMotionState.StalledOutOfFuel => "연료 정지",
            _ => $"→ {Sim.NextStationName} {Sim.LegProgressRatio * 100:0}%",
        };
        string topLine = $"{Sim.Coins:0}G  |  톱니 {Sim.Gears:0}  |  연료 {Sim.TankRatio * 100:0}%  |  {motionText}";
        DrawString(font, _hudRect.Position + new Vector2(Px(10), Px(17)), topLine,
            HorizontalAlignment.Left, _hudRect.Size.X - Px(76), Px(FontDp - 1), new Color(0.95f, 0.90f, 0.76f));

        float inset = Px(10);
        float rightControlsW = Px(68);
        DrawGaugeBars(new Rect2(
            _hudRect.Position + new Vector2(inset, Px(24)),
            new Vector2(_hudRect.Size.X - rightControlsW - inset * 2, _hudRect.Size.Y - Px(30))), compact: false);

        // 손잡이 (좌클릭 확장/복귀, 우클릭 접기)
        DrawRect(_handleRect, brass);
        var c = _handleRect.GetCenter();
        float a = _state == DockState.Docked ? 1 : -1;
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, h * a), c + new Vector2(0, -h * a), dark, borderW);
        DrawLine(c + new Vector2(0, -h * a), c + new Vector2(w, h * a), dark, borderW);

        // 머무르기 버튼
        bool staying = Sim.MotionState == TrainMotionState.StayingAtStation || Sim.StayOnNextStation;
        string stayLabel = Sim.MotionState == TrainMotionState.StayingAtStation ? "출발" : (staying ? "머무름✓" : "머무름");
        DrawMiniButton(_stayBtnRect, stayLabel, staying, brass, font);

        // 외부 주행 뷰 / 일반 뷰 전환 버튼
        bool isExt = _view == ActiveView.ExteriorView;
        DrawMiniButton(_exteriorBtnRect, isExt ? "일반뷰" : "외부뷰", isExt, brass, font);
    }

    private void DrawMiniButton(Rect2 r, string label, bool highlighted, Color brass, Font font)
    {
        DrawRect(r, highlighted ? new Color(0.36f, 0.27f, 0.14f, 0.95f) : new Color(0.16f, 0.15f, 0.21f, 0.92f));
        DrawRect(r, highlighted ? brass : new Color(brass.R, brass.G, brass.B, 0.55f), filled: false, width: Mathf.Max(1, Px(1)));
        DrawString(font, r.Position + new Vector2(Px(2), Px(14)), label,
            HorizontalAlignment.Center, r.Size.X - Px(4), Px(FontDp - 1), highlighted ? new Color(1f, 0.95f, 0.80f) : Colors.White);
    }

    private void DrawGaugeBars(Rect2 area, bool compact)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var font = ThemeDB.FallbackFont;
        int fontSize = Px(FontDp - 1);
        float groupGap = compact ? Px(3) : Px(8);
        float colW = (area.Size.X - groupGap * 3) / 4f;
        float labelH = compact ? 0f : Px(15);
        float specH = Mathf.Max(Px(16), area.Size.Y - labelH);
        int barCount = compact ? CompactBarsPerGroup : BarsPerGroup;
        int segs = compact ? 8 : SegmentCount;
        float barGap = Mathf.Max(1f, Px(2));
        float segGap = Mathf.Max(1f, Px(1.5f));
        float segH = (specH - segGap * (segs - 1)) / segs;

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            float colX = area.Position.X + g * (colW + groupGap);
            float barW = (colW - barGap * (barCount - 1)) / barCount;
            Color baseCol = GroupColors[g];
            Color brightCol = baseCol.Lightened(0.45f);
            Color dimCol = new(baseCol.R, baseCol.G, baseCol.B, 0.12f);
            Color peakCol = new(1f, 0.96f, 0.85f, 0.95f);

            for (int b = 0; b < barCount; b++)
            {
                int srcBar = compact ? b * 2 : b;
                float val = _barDisplay[g, srcBar];
                float peak = _barPeak[g, srcBar];
                int litSegs = val > 0.005f ? Mathf.Clamp(Mathf.CeilToInt(val * segs), 1, segs) : 0;
                int peakSeg = peak > 0.01f ? Mathf.Clamp(Mathf.CeilToInt(peak * segs) - 1, 0, segs - 1) : -1;
                float bx = colX + b * (barW + barGap);

                for (int s = 0; s < segs; s++)
                {
                    float sy = area.Position.Y + specH - (s + 1) * segH - s * segGap;
                    var segRect = new Rect2(bx, sy, barW, segH);
                    if (s < litSegs)
                    {
                        float t = (float)s / (segs - 1);
                        DrawRect(segRect, baseCol.Lerp(brightCol, t * 0.75f));
                    }
                    else
                    {
                        DrawRect(segRect, dimCol);
                    }
                }

                if (peakSeg >= 0)
                {
                    float py = area.Position.Y + specH - (peakSeg + 1) * segH - peakSeg * segGap;
                    DrawRect(new Rect2(bx, py, barW, Mathf.Max(1.5f, segH * 0.55f)), peakCol);
                }
            }

            if (!compact)
            {
                float textY = area.Position.Y + specH + labelH - Px(2);
                string label = $"{GroupNames[g]} ×{_buffs[group].Multiplier(now):0.00}";
                DrawString(font, new Vector2(colX, textY), label, HorizontalAlignment.Left, colW + Px(4), fontSize, Colors.White);
            }
        }
    }

    // ---- 트레이 & 외부 뷰 우클릭 메뉴 ----

    private void SetupMenus()
    {
        _trayMenu = new PopupMenu();
        AddChild(_trayMenu);
        _trayHeightMenu = BuildHeightSubmenu("TrayExteriorHeight");
        _trayMenu.AddChild(_trayHeightMenu);

        _trayMenu.AddItem("열기/접기", (int)TrayMenuId.ToggleOpen);
        _trayMenu.AddCheckItem("외부 주행 뷰", (int)TrayMenuId.ExteriorMode);
        _trayMenu.AddSubmenuNodeItem("외부 뷰 확장 높이", _trayHeightMenu);
        _trayMenu.AddCheckItem("항상 위", (int)TrayMenuId.AlwaysOnTop);
        _trayMenu.AddCheckItem("Windows 시작 시 자동 실행", (int)TrayMenuId.Autostart);
        _trayMenu.AddCheckItem("입력 기록 (개발용)", (int)TrayMenuId.InputLog);
        _trayMenu.AddSeparator();
        _trayMenu.AddItem("종료", (int)TrayMenuId.Quit);
        _trayMenu.IdPressed += OnTrayMenu;

        _tray = new StatusIndicator { Tooltip = "DesktopRail", Icon = MakeTrayIcon() };
        AddChild(_tray);
        _tray.Menu = _tray.GetPathTo(_trayMenu);

        _viewMenu = new PopupMenu();
        AddChild(_viewMenu);
        _viewHeightMenu = BuildHeightSubmenu("ViewExteriorHeight");
        _viewMenu.AddChild(_viewHeightMenu);

        _viewMenu.AddItem("일반 뷰로 전환 (휠클릭)", (int)ViewMenuId.ToNormal);
        _viewMenu.AddItem("구역 상세 뷰 열기", (int)ViewMenuId.ToInterior);
        _viewMenu.AddItem("일지 열기", (int)ViewMenuId.ToJournal);
        _viewMenu.AddItem("승무원 관리 열기", (int)ViewMenuId.ToCrew);
        _viewMenu.AddSeparator();
        _viewMenu.AddCheckItem("창 크게 보기 (확장)", (int)ViewMenuId.ToggleSize);
        _viewMenu.AddSubmenuNodeItem("외부 뷰 확장 높이", _viewHeightMenu);
        _viewMenu.AddCheckItem("정류장 머무르기", (int)ViewMenuId.ToggleStay);
        _viewMenu.AddCheckItem("HUD 숨기기 (순수 풍경)", (int)ViewMenuId.ToggleHud);
        _viewMenu.AddSeparator();
        _viewMenu.AddItem("미니 탭으로 접기", (int)ViewMenuId.Collapse);
        if (_devStoryMode)
        {
            _viewDevMenu = BuildDevMenu("ViewDevMenu");
            _viewMenu.AddChild(_viewDevMenu);
            _viewMenu.AddSeparator();
            _viewMenu.AddSubmenuNodeItem("[DEV] 테스트 단축", _viewDevMenu);

            _devMenu = BuildDevMenu("DevMenu");
            AddChild(_devMenu);
            _devMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();
        }
        _viewMenu.IdPressed += OnViewMenu;
        _viewMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();
    }

    private PopupMenu BuildDevMenu(string name)
    {
        var menu = new PopupMenu { Name = name };
        menu.AddRadioCheckItem("배속 1×", (int)DevMenuId.Speed1);
        menu.AddRadioCheckItem("배속 5×", (int)DevMenuId.Speed5);
        menu.AddRadioCheckItem("배속 20×", (int)DevMenuId.Speed20);
        menu.AddRadioCheckItem("배속 40×", (int)DevMenuId.Speed40);
        menu.AddRadioCheckItem("배속 100×", (int)DevMenuId.Speed100);
        menu.AddSeparator();
        menu.AddItem("다음 역 직전으로 이동 (92%)", (int)DevMenuId.Leg92);
        menu.AddItem("다음 역 즉시 도착", (int)DevMenuId.NextStation);
        menu.AddItem("다음 사연/이벤트 정류장으로 점프", (int)DevMenuId.NextStoryStop);
        menu.AddItem("+1시간 경과 (첫 승무원 등)", (int)DevMenuId.Plus1Hour);
        menu.AddItem("자원 지급 (+5,000G / +500톱니)", (int)DevMenuId.GrantResources);
        menu.AddItem("연료 부족 정지 유발", (int)DevMenuId.TriggerFuelStall);
        menu.AddItem("0구간 사연 4 완료 직전 점프 (28정차)", (int)DevMenuId.SectionClimaxReady);
        menu.IdPressed += OnDevMenu;
        return menu;
    }

    private void ShowDevMenu()
    {
        if (!_devStoryMode || _devMenu == null) return;
        UpdateMenus();
        Vector2I screenPos = DisplayServer.MouseGetPosition();
        _devMenu.Position = screenPos;
        _devMenu.ResetSize();
        _devMenu.Popup();
    }

    private PopupMenu BuildHeightSubmenu(string name)
    {
        var menu = new PopupMenu { Name = name };
        foreach (int pct in ExteriorHeightOptions)
            menu.AddRadioCheckItem(pct == 40 ? $"{pct}% (기본)" : $"{pct}%", pct);
        menu.IdPressed += OnExteriorHeightSelected;
        return menu;
    }

    private void OnExteriorHeightSelected(long percent)
    {
        _exteriorHeightPercent = SnapshotJson.SanitizeExteriorHeightPercent((int)percent);
        _session.UiSettings = _session.UiSettings with { ExteriorHeightPercent = _exteriorHeightPercent };
        if (_view == ActiveView.ExteriorView && _state == DockState.Expanded && !_cutscene.IsActive)
            ApplyState(DockState.Expanded);
        else
            UpdateMenus();
    }

    private static ImageTexture MakeTrayIcon()
    {
        var img = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        var brass = new Color(0.80f, 0.60f, 0.25f);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                float d = new Vector2(x - 7.5f, y - 7.5f).Length();
                img.SetPixel(x, y, d < 7 ? (d > 4.5f ? brass : new Color(0.25f, 0.18f, 0.10f)) : Colors.Transparent);
            }
        return ImageTexture.CreateFromImage(img);
    }

    private void UpdateMenus()
    {
        if (_trayMenu != null)
        {
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.ExteriorMode), _view == ActiveView.ExteriorView);
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.AlwaysOnTop), _alwaysOnTop);
            int autoIdx = _trayMenu.GetItemIndex((int)TrayMenuId.Autostart);
            bool exported = !OS.HasFeature("editor");
            _trayMenu.SetItemDisabled(autoIdx, !exported);
            _trayMenu.SetItemChecked(autoIdx, exported && Autostart.IsEnabled());
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.InputLog), _log != null);
        }
        if (_viewMenu != null)
        {
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleSize), _state == DockState.Expanded);
            bool staying = Sim.MotionState == TrainMotionState.StayingAtStation || Sim.StayOnNextStation;
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleStay), staying);
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleHud), _hideHudInExterior);
        }
        foreach (var hm in new[] { _trayHeightMenu, _viewHeightMenu })
        {
            if (hm == null) continue;
            foreach (int pct in ExteriorHeightOptions)
                hm.SetItemChecked(hm.GetItemIndex(pct), pct == _exteriorHeightPercent);
        }
        foreach (var dm in new[] { _devMenu, _viewDevMenu })
        {
            if (dm == null) continue;
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed1), Math.Abs(_simSpeedScale - 1.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed5), Math.Abs(_simSpeedScale - 5.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed20), Math.Abs(_simSpeedScale - 20.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed40), Math.Abs(_simSpeedScale - 40.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed100), Math.Abs(_simSpeedScale - 100.0) < 0.01);
        }
    }

    private void OnTrayMenu(long id)
    {
        switch ((TrayMenuId)id)
        {
            case TrayMenuId.ToggleOpen:
                if (_state == DockState.Collapsed)
                {
                    SwitchToNormalBar();
                    SyncForcedCutscene();
                }
                else
                {
                    if (_cutscene.IsActive)
                    {
                        _cutscene.CloseWithoutComplete();
                        _preCutsceneState = null;
                    }
                    ApplyState(DockState.Collapsed);
                }
                break;
            case TrayMenuId.ExteriorMode:
                if (_cutscene.IsForcedActive) break;
                if (_view == ActiveView.ExteriorView) SwitchToNormalBar();
                else SwitchToExteriorView(expanded: true, hideHud: true);
                break;
            case TrayMenuId.AlwaysOnTop:
                _alwaysOnTop = !_alwaysOnTop;
                _session.UiSettings = _session.UiSettings with { AlwaysOnTop = _alwaysOnTop };
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, _alwaysOnTop);
                ApplyOverlayStyle();
                break;
            case TrayMenuId.Autostart:
                if (Autostart.IsEnabled()) Autostart.Disable();
                else Autostart.Enable(OS.GetExecutablePath());
                break;
            case TrayMenuId.InputLog:
                ToggleInputLog();
                break;
            case TrayMenuId.Quit:
                Quit();
                return;
        }
        UpdateMenus();
    }

    private void OnViewMenu(long id)
    {
        switch ((ViewMenuId)id)
        {
            case ViewMenuId.ToNormal:
                SwitchToNormalBar();
                break;
            case ViewMenuId.ToInterior:
                SwitchToInteriorView();
                break;
            case ViewMenuId.ToJournal:
                SwitchToJournalView();
                break;
            case ViewMenuId.ToCrew:
                SwitchToCrewView();
                break;
            case ViewMenuId.ToggleSize:
                SwitchToExteriorView(expanded: _state != DockState.Expanded, hideHud: _hideHudInExterior);
                break;
            case ViewMenuId.ToggleStay:
                Sim.ToggleStay();
                break;
            case ViewMenuId.ToggleHud:
                _hideHudInExterior = !_hideHudInExterior;
                break;
            case ViewMenuId.Collapse:
                ApplyState(DockState.Collapsed);
                break;
        }
        UpdateMenus();
        QueueRedraw();
    }

    private void OnDevMenu(long id)
    {
        if (!_devStoryMode) return;
        double now = _clock.Elapsed.TotalSeconds;

        switch ((DevMenuId)id)
        {
            case DevMenuId.Speed1:
                _simSpeedScale = 1.0;
                ShowStatusToast("[DEV] 배속 1×", now, 2.5);
                break;
            case DevMenuId.Speed5:
                _simSpeedScale = 5.0;
                ShowStatusToast("[DEV] 배속 5×", now, 2.5);
                break;
            case DevMenuId.Speed20:
                _simSpeedScale = 20.0;
                ShowStatusToast("[DEV] 배속 20×", now, 2.5);
                break;
            case DevMenuId.Speed40:
                _simSpeedScale = 40.0;
                ShowStatusToast("[DEV] 배속 40×", now, 2.5);
                break;
            case DevMenuId.Speed100:
                _simSpeedScale = 100.0;
                ShowStatusToast("[DEV] 배속 100×", now, 2.5);
                break;
            case DevMenuId.Leg92:
                DevJumps.SetLegProgressRatio(_session, 0.92);
                ShowStatusToast($"[DEV] {Sim.NextStationName} 직전(92%) 이동", now, 3.0);
                break;
            case DevMenuId.NextStation:
                DevJumps.JumpToNextStation(_session);
                ShowStatusToast($"[DEV] 다음 역 도착 (정차 {Sim.SectionStops}/{Sim.RequiredStopsForCurrentSection})", now, 3.0);
                break;
            case DevMenuId.NextStoryStop:
                bool found = DevJumps.JumpToNextStoryStop(_session);
                ShowStatusToast(found
                    ? $"[DEV] 사연/이벤트 정류장 도착 (정차 {Sim.SectionStops}/{Sim.RequiredStopsForCurrentSection})"
                    : "[DEV] 추가 사연/이벤트 정류장 없음", now, 3.5);
                break;
            case DevMenuId.Plus1Hour:
                DevJumps.AdvanceElapsed(_session, 3600.0);
                ShowStatusToast($"[DEV] +1시간 경과 (누적 {UiStyle.FormatElapsed(Sim.ElapsedSeconds)})", now, 3.5);
                break;
            case DevMenuId.GrantResources:
                Sim.GrantResources(5_000, 500);
                ShowStatusToast($"[DEV] +5,000G / +500톱니 지급 (보유 {Sim.Coins:0}G, {Sim.Gears:0}톱니)", now, 3.0);
                break;
            case DevMenuId.TriggerFuelStall:
                DevJumps.TriggerFuelStall(_session);
                ShowStatusToast("[DEV] 연료 부족 정지 유발", now, 3.5);
                break;
            case DevMenuId.SectionClimaxReady:
                bool reached = DevJumps.JumpToSectionClimaxReady(_session);
                ShowStatusToast(reached
                    ? $"[DEV] 0구간 사연 4 완료 도달 (정차 {Sim.SectionStops}, 재료 {Story.CollectedMaterials.Count}종)"
                    : "[DEV] 0구간 사연 4 도달 실패", now, 4.0);
                break;
        }

        SyncForcedCutscene();
        UpdateBadgeLayout();
        UpdateMenus();
        QueueRedraw();
    }

    // ---- 입력 기록 ----

    private void ToggleInputLog()
    {
        if (_log != null)
        {
            if (_log.Flush() is { } last) AppendLog(last);
            _log = null;
            return;
        }
        _log = new InputMinuteLog();
        GD.Print($"input log: on, folder {ProjectSettings.GlobalizePath("user://input_log")}");
    }

    private static void AppendLog(MinuteRecord record)
    {
        string dir = ProjectSettings.GlobalizePath("user://input_log");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"{record.Minute:yyyy-MM-dd}.csv");
        bool isNew = !File.Exists(path);
        using var w = new StreamWriter(path, append: true);
        if (isNew) w.WriteLine(InputMinuteLog.CsvHeader);
        w.WriteLine(record.ToCsv());
        GD.Print($"input log: wrote {record.ToCsv()} -> {path}");
    }

    private void DevPrintStrokes(int[] strokes, double delta)
    {
        for (int i = 0; i < 4; i++) _devTotals[i] += strokes[i];
        _devTimer += delta;
        if (_devTimer < 1) return;
        _devTimer = 0;
        if (_devTotals.Any(n => n > 0))
            GD.Print($"strokes {string.Join(",", _devTotals)}");
        _devTotals = new int[4];
    }

    // ---- 종료 ----

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
            Quit();
    }

    private void Quit()
    {
        if (_log?.Flush() is { } last) AppendLog(last);
        _listener?.Dispose();
        _listener = null;
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        _instanceMutex = null;
        GetTree().Quit();
    }
}
