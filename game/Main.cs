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
/// - GameSession 파사드 + story_ch0.json / codex_ch0.json 로드 + 이벤트 정류장 정차 연장 연동.
/// - 일반 뷰(NormalBar, 18%): 기본 불투명(1.0) + 클릭 막음, 휠클릭으로 반투명(0.40) + 클릭 통과 토글(배지·알림 유지).
/// - 외부 주행 뷰(ExteriorView, 40~60% 공용): 불투명 유지, 우상단 호버 [◀ 패널] 버튼, 우클릭 뷰 메뉴로 전환.
/// - 확장 5탭(구역 상세 | 일지 | 승무원 | 자원 효율 | 도감): 40~60% 공용 높이(기본 45%) + 하단 HUD 숨김 + 패널 밖 클릭 투과.
/// - 접힘 미니 탭(64×64dp): 이벤트 대기/컷신 대기 맥동 알림 UI(12Hz) + 강제 컷신 비포커스 자동 확장.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public partial class Main : Node2D
{
    private enum DockState { Collapsed, Docked, Expanded }
    private enum ActiveView { NormalBar, ExteriorView, InteriorView, JournalView, CrewView, ResourceView, CodexView }

    // PopupMenu.AddSeparator / AddSubmenuNodeItem 기본 자동 ID(0..20)와 충돌을 원천 차단하기 위해
    // 메뉴 ID를 100/200/300번대 고유 대역으로 분리한다(오너 실기 피드백 1차 #1).
    private enum TrayMenuId
    {
        ToggleOpen = 101,
        ExteriorMode,
        HeightSubmenu,
        NormalBarPassThrough,
        AlwaysOnTop,
        Autostart,
        InputLog,
        Quit,
    }
    private enum ViewMenuId
    {
        ToNormal = 201,
        ToInterior,
        ToJournal,
        ToCrew,
        ToResource,
        ToCodex,
        ToLastPanel,
        ToggleSize,
        HeightSubmenu,
        ToggleStay,
        DepartNow,
        ToggleHud,
        NormalBarPassThrough,
        Collapse,
        DevSubmenu,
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

    private readonly record struct ViewSnapshot(DockState State, ActiveView View, bool HideHud);

    private const float DockedHeightRatio = 0.18f;
    private const float ExpandedHeightRatio = 0.55f;
    private const int CollapsedDp = 64;
    private static readonly Vector2 HudDp = new(476, 114);
    private const int MarginDp = 20;
    private const int HandleDp = 22;
    private const int HandleHitDp = 36;
    private const int FontDp = 11;
    private const int AutoHideGap = 2;
    private const float NormalBarPassThroughOpacity = 0.40f;
    private const string StoryChapter0ResPath = "res://data/story_ch0.json";
    private const string CodexChapter0ResPath = "res://data/codex_ch0.json";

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
    private readonly ResourceView _resourceView = new();
    private readonly CodexView _codexView = new();
    private readonly HoverTooltip _tooltip = new();
    private readonly CutsceneOverlay _cutscene = new();
    private readonly DialogueBubble _bubble = new();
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
    private ViewSnapshot? _preCutsceneState;
    private static readonly int[] ExteriorHeightOptions = { 40, 45, 50, 55, 60 };
    private int _exteriorHeightPercent = 45; // 확장 창 높이(패널 5탭·외부 주행 뷰 공용, 기본 45%, 5% 간격)
    private bool _hideHudInExterior;
    private bool _alwaysOnTop = true;
    private bool _normalBarPassThrough; // 일반 뷰 반투명(클릭 통과) 토글 상태(기본 false = 불투명·클릭 막음)
    private float _scale = 1f;
    private Vector2I _winSize;
    private float _currentOpacity = 1.0f;
    private float _exteriorReturnAlpha;
    private bool _collapsedHovered;

    // UI 히트 영역(창 로컬 좌표)
    private Rect2 _hudRect;
    private Rect2 _handleRect;
    private Rect2 _stayBtnRect;
    private Rect2 _exteriorBtnRect;
    private Rect2 _expandedRect;
    private Rect2 _expandedContentRect;
    private Rect2 _expandedCloseRect;
    private Rect2 _panelStayBtnRect;
    private Rect2 _panelExteriorBtnRect;
    private Rect2 _exteriorReturnBtnRect;
    private Rect2 _tabInteriorRect;
    private Rect2 _tabJournalRect;
    private Rect2 _tabCrewRect;
    private Rect2 _tabResourceRect;
    private Rect2 _tabCodexRect;
    private Rect2 _sceneBadgeRect;
    /// <summary>15.2절: 확인 대기 스토리 대화 알림 배지(일반 뷰·확장 패널·외부 주행 뷰 공통, 반투명 클릭 통과 중에도 클릭 수신).</summary>
    private Rect2 _dialogueBadgeRect;
    private Rect2 _journalBadgeRect;
    private Rect2 _offlineBadgeRect;
    private Rect2 _devBtnRect;
    private bool _clickThrough;

    private string? _statusToastText;
    private double _statusToastUntil;
    private string? _storyLoadError;
    private bool _expandedHeaderToastDrawn;
    private int _cachedUnreadDialogueCount;
    private bool _unreadCacheDirty = true;
    private readonly HashSet<string> _pendingCutsceneIdScratch = new(StringComparer.Ordinal);

    private bool HasPersistentError => _storyLoadError is not null || _listenerError is not null;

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

    private bool IsPanelExpandedView => _view is
        ActiveView.InteriorView or ActiveView.JournalView or ActiveView.CrewView
        or ActiveView.ResourceView or ActiveView.CodexView;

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
        bool devFastMode = userArgs.Contains("--dev-fast");
        if (devFastMode) _simSpeedScale = 20.0;
        if (_devStoryMode) _simSpeedScale = 40.0;
        // L-3: --dev-speed는 --dev-story 또는 --dev-fast와 함께 전달된 개발 실행에서만 허용
        if ((_devStoryMode || devFastMode) && TryParseDevSpeed(userArgs, out double customSpeed))
            _simSpeedScale = customSpeed;
        if (userArgs.Contains("--dev-log")) ToggleInputLog();
        if (userArgs.Contains("--dev-steal-raw"))
            GetTree().CreateTimer(5).Timeout += () => { DesktopListener.SimulateForeignRegistration(); GD.Print($"raw input: simulated foreign registration, now {_listener?.Describe()}"); };

        InitializeSession(userArgs);
        _glossary = UiGlossary.Load();

        InitDevPerf(userArgs);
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
        var codexChapters = LoadCodexChapters();
        // L-4: 시작 시 스토리-도감 교차 검증 결과를 경고 로그로 남기고, 중복 ID 등 생성 예외 시 빈 도감으로 안전 폴백
        var codexValidationErrors = CodexLoader.Validate(codexChapters, chapters);
        for (int i = 0; i < codexValidationErrors.Count; i++)
            GD.PushWarning($"도감 교차 검증 경고: {codexValidationErrors[i]}");

        CodexCatalog codex;
        try
        {
            codex = new CodexCatalog(codexChapters);
        }
        catch (Exception e)
        {
            GD.PushWarning($"도감 카탈로그 초기화 실패(빈 도감으로 계속 진행): {e.Message}");
            codex = CodexCatalog.Empty;
        }
        _session = GameSession.CreateNew(chapters, codex);
        _session.AutoHoldOnEventStation = true;
        _session.Story.StateMutated += OnStoryStateMutated;
        _unreadCacheDirty = true;
        _exteriorHeightPercent = SnapshotJson.SanitizeExteriorHeightPercent(_session.UiSettings.ExteriorHeightPercent);
        _alwaysOnTop = _session.UiSettings.AlwaysOnTop;
        _normalBarPassThrough = _session.UiSettings.NormalBarPassThrough;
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

    private static string? TryReadResOrAdjacentJson(string resPath, string fileName)
    {
        // 1순위: Godot 리소스 경로(개발 프로젝트 및 Export PCK 내부 모두 지원)
        if (Godot.FileAccess.FileExists(resPath))
        {
            using var file = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
            if (file is not null)
                return file.GetAsText();
        }

        // 2순위(개발 폴백): 프로젝트 실제 파일 경로
        string globalPath = ProjectSettings.GlobalizePath(resPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
            return File.ReadAllText(globalPath);

        // 3순위(Export 외부 파일 폴백, M-D): 실행 파일 옆 data/<fileName>
        string? exeDir = Path.GetDirectoryName(OS.GetExecutablePath());
        if (!string.IsNullOrWhiteSpace(exeDir))
        {
            string adjacentPath = Path.Combine(exeDir, "data", fileName);
            if (File.Exists(adjacentPath))
                return File.ReadAllText(adjacentPath);
        }

        return null;
    }

    private static IReadOnlyList<StoryChapterData> LoadStoryChapters(out string? loadError)
    {
        loadError = null;
        var chapters = new List<StoryChapterData>();
        try
        {
            string? json = TryReadResOrAdjacentJson(StoryChapter0ResPath, "story_ch0.json");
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

    private static IReadOnlyList<CodexChapterData> LoadCodexChapters()
    {
        var chapters = new List<CodexChapterData>();
        try
        {
            string? json = TryReadResOrAdjacentJson(CodexChapter0ResPath, "codex_ch0.json");
            if (!string.IsNullOrWhiteSpace(json))
                chapters.Add(CodexLoader.LoadFromJson(json));
            else
                GD.PushWarning($"도감 데이터 파일 없음({CodexChapter0ResPath}): 빈 도감으로 시작합니다.");
        }
        catch (Exception e)
        {
            GD.PushError($"도감 데이터 로드 실패({CodexChapter0ResPath}): {e.Message}");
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
        PerfFrame(delta);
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
                         $"gears={frameOutcome.Settlement.GearsProduced:0.0} autoClaimed={frameOutcome.AutoClaimedOffline} " +
                         $"storyHold={frameOutcome.Settlement.StoryHoldStationName ?? "-"}");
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
            _exterior.Update(visualDt, Sim, _scale, new Vector2(_winSize.X, _winSize.Y), _simSpeedScale);

        _cutscene.Update(visualDt);
        _cutscene.UpdateLayout(new Vector2(_winSize.X, _winSize.Y), _hudRect, _scale);

        // 15.2절: 말풍선은 사용자가 대화 알림을 눌러 연 뒤에만 보인다. 접힘·컷신 중에는 숨기되 열림 상태는 유지한다.
        bool canShowBubble = _state != DockState.Collapsed && !_cutscene.IsActive;
        _bubble.Update(visualDt, Story, canShowBubble);

        UpdateBadgeLayout();

        // 피드백 1차 #3: 클릭 통과(WS_EX_TRANSPARENT) + 비포커스(WS_EX_NOACTIVATE) 상태에서도
        // 일반 뷰 창 영역 안에서의 휠클릭을 감지해 반투명(클릭 통과) ↔ 불투명(클릭 막음)을 토글한다.
        if (_listener != null)
        {
            var middleClicks = _listener.DrainMiddleClicks();
            if (middleClicks.Count > 0 && _state == DockState.Docked && _view == ActiveView.NormalBar && !_cutscene.IsActive)
            {
                Vector2I winPos = DisplayServer.WindowGetPosition();
                for (int i = 0; i < middleClicks.Count; i++)
                {
                    var pt = middleClicks[i];
                    if (pt.X >= winPos.X && pt.X < winPos.X + _winSize.X
                        && pt.Y >= winPos.Y && pt.Y < winPos.Y + _winSize.Y)
                    {
                        ToggleNormalBarPassThrough(now);
                    }
                }
            }
        }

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
        else
        {
            // 3.5절: 접힘 중 평상시 2Hz(0.5s) 절전, 이벤트/컷신 맥동 알림 활성 시에만 12Hz(0.08s)
            double redrawInterval = (Sim.IsEventHoldActive || Story.PendingCutsceneCount > 0 || Story.PendingStoryDialogueCount > 0) ? 0.08 : 0.5;
            if ((_redrawTimer += delta) >= redrawInterval)
            {
                _redrawTimer = 0;
                QueueRedraw();
            }
        }
    }

    private void SyncForcedCutscene()
    {
        // 측정용 뷰 순환 중에는 강제 컷신(55% 고정)이 순환을 막지 않게 억제한다.
        if (_devWindowCycle || _cutscene.IsActive || _state == DockState.Collapsed) return;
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

    /// <summary>측정 기록에 남기는 창 크기 변경 방식 이름.</summary>
    private const string ResizeModeName = "legacy";

    private void ApplyState(DockState state)
    {
        long applyStart = Stopwatch.GetTimestamp();
        Vector2I oldWinSize = _winSize;
        bool wasCollapsed = _state == DockState.Collapsed;
        _state = state;
        _tooltip.Hide();
        int screen = DisplayServer.GetPrimaryScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        _scale = DisplayServer.ScreenGetDpi(screen) / 96f;
        if (Taskbar.IsAutoHide())
            usable = new Rect2I(usable.Position, usable.Size.X, usable.Size.Y - AutoHideGap);

        int collapsed = Px(CollapsedDp);
        // L-C: 720p·125% 등 작은 화면·고DPI에서 18% 높이가 HUD(108dp+여백)보다 작아 _hudRect.Y가 음수가 되지 않게 최소 높이 보장
        int minDockedH = Mathf.CeilToInt((HudDp.Y + 16f) * _scale);
        int dockedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * DockedHeightRatio), minDockedH));
        _dockedHeightPx = dockedH;

        // D2/M6/D6: 강제 컷신은 55% 고정 유지, 패널 5탭과 외부 주행 뷰는 40~60%(기본 45%) 공용 설정 적용
        int expandedH;
        if (_cutscene.IsActive)
        {
            expandedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * ExpandedHeightRatio), minDockedH));
        }
        else
        {
            int maxLegacyH = (int)(screenSize.Y * ExpandedHeightRatio);
            int targetH = (int)(screenSize.Y * (_exteriorHeightPercent / 100f));
            int minFloor = IsPanelExpandedView ? Mathf.Min(maxLegacyH, Px(340)) : minDockedH;
            expandedH = Mathf.Min(usable.Size.Y, Mathf.Max(targetH, minFloor));
        }

        Rect2I win = state switch
        {
            DockState.Collapsed => new Rect2I(usable.End.X - collapsed, usable.End.Y - collapsed, collapsed, collapsed),
            DockState.Expanded => BottomStrip(usable, expandedH),
            _ => BottomStrip(usable, dockedH),
        };
        _winSize = win.Size;
        DisplayServer.WindowSetSize(win.Size);
        DisplayServer.WindowSetPosition(win.Position);

        // 10.3절: 접힘 중 지난 도착은 감속 연출 없이 즉시 스냅하고 대기 말풍선을 바로 표시한다
        if (wasCollapsed && state != DockState.Collapsed)
            _exterior.SnapToCurrentState(Sim, _scale, new Vector2(_winSize.X, _winSize.Y));

        // 모든 확장/외부/보조 히트박스를 매 전환마다 명시적으로 초기화(H4 유령 클릭·M1 탭 잔류 차단)
        _expandedRect = _expandedContentRect = _expandedCloseRect = new Rect2();
        _panelStayBtnRect = _panelExteriorBtnRect = _exteriorReturnBtnRect = new Rect2();
        _tabInteriorRect = _tabJournalRect = _tabCrewRect = _tabResourceRect = _tabCodexRect = new Rect2();
        _devBtnRect = new Rect2();

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsed, collapsed);
            _handleRect = _hudRect;
            _stayBtnRect = _exteriorBtnRect = new Rect2();
        }
        else
        {
            bool isPanelExpanded = state == DockState.Expanded && IsPanelExpandedView && !_cutscene.IsActive;
            bool isPureExterior = !_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior;
            bool showCompactHud = !isPanelExpanded && !isPureExterior;

            if (showCompactHud)
            {
                var hud = HudDp * _scale;
                _hudRect = new Rect2(Px(MarginDp), Mathf.Max(Px(4), win.Size.Y - hud.Y - Px(8)), hud.X, hud.Y);
                float handle = Px(HandleDp);
                _handleRect = new Rect2(_hudRect.End.X - handle - Px(6), _hudRect.Position.Y + Px(6), handle, handle);

                float btnW = Px(62), btnH = Px(23);
                _stayBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _handleRect.End.Y + Px(5), btnW, btnH);
                _exteriorBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _stayBtnRect.End.Y + Px(5), btnW, btnH);
            }
            else
            {
                // H4: 컴팩트 HUD 숨김 시 모든 HUD 버튼 히트박스를 비워 유령 클릭 0건 보장
                _hudRect = _handleRect = _stayBtnRect = _exteriorBtnRect = new Rect2();
            }

            if (isPanelExpanded)
            {
                float panelW = Mathf.Min(win.Size.X - Px(MarginDp) * 2, Px(920));
                float topPad = Px(10);
                float bottomPad = Px(8);
                float panelH = Mathf.Max(Px(120), win.Size.Y - topPad - bottomPad);
                _expandedRect = new Rect2(Px(MarginDp), topPad, panelW, panelH);

                // M-2: 지속 오류(_storyLoadError/_listenerError)가 있으면 탭 바 아래 20dp 전용 스트립을 할당해 본문(푸터·도감 2행) 가림 0px 보장
                float contentTopOffset = HasPersistentError ? Px(66) : Px(46);
                _expandedContentRect = new Rect2(
                    _expandedRect.Position.X,
                    _expandedRect.Position.Y + contentTopOffset,
                    _expandedRect.Size.X,
                    Mathf.Max(Px(60), _expandedRect.Size.Y - contentTopOffset));

                float hdrY = _expandedRect.Position.Y + Px(7);
                float hdrH = Px(26);
                float closeW = Px(HandleDp);
                float extW = Px(70);
                float stayW = Px(82);
                float btnGap = Px(5);

                _expandedCloseRect = new Rect2(_expandedRect.End.X - closeW - Px(8), hdrY, closeW, hdrH);
                _panelExteriorBtnRect = new Rect2(_expandedCloseRect.Position.X - extW - btnGap, hdrY, extW, hdrH);
                _panelStayBtnRect = new Rect2(_panelExteriorBtnRect.Position.X - stayW - btnGap, hdrY, stayW, hdrH);

                // L-7: 개발 모드 [DEV] 버튼 폭을 헤더에서 먼저 확보해 본문 우측 상단(도감 [다음 ▶])과의 겹침 제거
                float devReserve = _devStoryMode ? Px(64) + Px(10) : 0f;
                float tabStartX = _expandedRect.Position.X + Px(12);
                float tabGap = Px(5);
                float availTabsW = Mathf.Max(Px(160), _panelStayBtnRect.Position.X - devReserve - tabStartX - Px(8));
                float tabW = Mathf.Clamp((availTabsW - tabGap * 4f) / 5f, Px(30), Px(80));

                _tabInteriorRect = new Rect2(tabStartX, hdrY, tabW, hdrH);
                _tabJournalRect = new Rect2(_tabInteriorRect.End.X + tabGap, hdrY, tabW, hdrH);
                _tabCrewRect = new Rect2(_tabJournalRect.End.X + tabGap, hdrY, tabW, hdrH);
                _tabResourceRect = new Rect2(_tabCrewRect.End.X + tabGap, hdrY, tabW, hdrH);
                _tabCodexRect = new Rect2(_tabResourceRect.End.X + tabGap, hdrY, tabW, hdrH);
            }

            if (!_cutscene.IsActive && _view == ActiveView.ExteriorView)
            {
                _exteriorReturnBtnRect = new Rect2(_winSize.X - Px(88), Px(10), Px(76), Px(24));
            }

            if (_devStoryMode)
            {
                float devW = Px(64), devH = Px(22);
                if (isPanelExpanded)
                {
                    float devX = Mathf.Max(_tabCodexRect.End.X + Px(4), _panelStayBtnRect.Position.X - devW - Px(6));
                    _devBtnRect = new Rect2(devX, _expandedRect.Position.Y + Px(9), devW, devH);
                }
                else if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && _exteriorReturnBtnRect.Size.X > 1f)
                {
                    _devBtnRect = new Rect2(_exteriorReturnBtnRect.Position.X - devW - Px(6), Px(11), devW, devH);
                }
                else if (state == DockState.Expanded)
                {
                    _devBtnRect = new Rect2(_winSize.X - devW - Px(14), Px(10), devW, devH);
                }
                else if (_hudRect.Size.X > 1f)
                {
                    float aboveY = _hudRect.Position.Y - devH - Px(4);
                    _devBtnRect = aboveY >= Px(2)
                        ? new Rect2(_hudRect.End.X - devW, aboveY, devW, devH)
                        : new Rect2(_hudRect.End.X + Px(8), _hudRect.Position.Y, devW, devH);
                }
            }
        }

        _cutscene.UpdateLayout(new Vector2(_winSize.X, _winSize.Y), _hudRect, _scale);
        UpdateBadgeLayout();
        ApplyOverlayStyle();
        _clickThrough = false;
        UpdateHoverOpacityAndClickThrough(0.1f, force: true);
        UpdateMenus();
        QueueRedraw();
        PerfNoteApply(oldWinSize, Stopwatch.GetElapsedTime(applyStart).TotalMilliseconds);
    }

    private int UnreadDialogueBadgeCount()
    {
        if (!_unreadCacheDirty)
            return _cachedUnreadDialogueCount;

        // 15.2절: 대화 알림(확인 대기 스토리 대화)·새 장면으로 이미 알리는 항목은 놓친 대사에서 빼 중복 집계를 막는다.
        int count = 0;
        var journal = Story.Journal;
        var pending = Story.PendingCutsceneIds;
        _pendingCutsceneIdScratch.Clear();
        for (int i = 0; i < pending.Count; i++)
            _pendingCutsceneIdScratch.Add(pending[i]);

        for (int i = 0; i < journal.Count; i++)
        {
            var entry = journal[i];
            if (entry.IsRead || _pendingCutsceneIdScratch.Contains(entry.SourceId)) continue;
            if (Story.PendingStoryDialogueCount > 0 && Story.IsPendingStoryDialogue(entry.EntryId)) continue;
            count++;
        }

        _cachedUnreadDialogueCount = count;
        _unreadCacheDirty = false;
        return count;
    }

    /// <summary>
    /// L-C / H4: 컴팩트 HUD 표시 중에는 HUD 우측에 3종 배지를 배치하고,
    /// 패널형 확장 뷰에서 HUD가 숨겨진 경우에는 패널 우측 하단(여유 부족 시 패널 우측 하단 안쪽 폴백)에
    /// 밤사이 정산·새 장면 배지를 배치한다(놓친 대사는 상단 일지 탭 배지로 대체).
    /// </summary>
    private void UpdateBadgeLayout()
    {
        _sceneBadgeRect = _journalBadgeRect = _offlineBadgeRect = _dialogueBadgeRect = new Rect2();
        if (_state == DockState.Collapsed) return;

        bool hasHud = _hudRect.Size.X > 1f;
        bool isPanelExpanded = !hasHud && _expandedRect.Size.X > 1f && IsPanelExpandedView && !_cutscene.IsActive;
        bool showDialogueBadge = ShouldShowDialogueBadge;
        if (!hasHud && !isPanelExpanded)
        {
            // 외부 주행 뷰(HUD 숨김): 우측 하단 조작 힌트 위에 대화 알림만 띄운다
            if (showDialogueBadge && !_cutscene.IsActive && _view == ActiveView.ExteriorView)
            {
                float w = Mathf.Min(Px(150), _winSize.X - Px(24));
                _dialogueBadgeRect = new Rect2(_winSize.X - w - Px(12), Mathf.Max(Px(40), _winSize.Y - Px(28) - Px(30)), w, Px(28));
            }
            return;
        }

        Rect2 anchor = hasHud ? _hudRect : _expandedRect;
        float rightStartX = anchor.End.X + Px(8);
        float maxRightX = _winSize.X - Px(8);
        float bh = Px(28);
        float rowGap = Px(4);
        float colGap = Px(6);

        float bx = rightStartX;
        float by = anchor.End.Y - bh;
        float innerFallbackY = anchor.End.Y - bh - Px(8);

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

            if (isPanelExpanded)
            {
                // H4: 패널 우측 여유가 부족하면 패널 우측 하단 안쪽 플로팅 배지로 폴백
                float w = Mathf.Min(preferredW, _expandedRect.Size.X - Px(24));
                var rect = new Rect2(_expandedRect.End.X - w - Px(10), Mathf.Max(_expandedContentRect.Position.Y + Px(4), innerFallbackY), w, bh);
                innerFallbackY -= bh + rowGap;
                return rect;
            }

            // 극단적으로 좁은 창 폴백: HUD 좌측 상단 위로 배치
            float fallbackY = Mathf.Max(Px(4), _hudRect.Position.Y - bh - rowGap);
            float fallbackW = Mathf.Min(preferredW, _winSize.X - Px(16));
            return new Rect2(Px(MarginDp), fallbackY, fallbackW, bh);
        }

        // 15.2절: 열차를 세워 두는 대화 알림을 가장 먼저 배치한다
        if (showDialogueBadge)
            _dialogueBadgeRect = PlaceBadge(Px(150));

        // 다른 UI 수령 경로가 없는 밤사이 정산 배지를 최우선 배치
        if (Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds)
            _offlineBadgeRect = PlaceBadge(Px(108));

        if (Story.CountPendingCutscenes(CutsceneDisplayMode.Notification) > 0)
            _sceneBadgeRect = PlaceBadge(Px(108));

        if (hasHud && UnreadDialogueBadgeCount() > 0)
            _journalBadgeRect = PlaceBadge(Px(112));
    }

    /// <summary>확인 대기 스토리 대화가 있고 말풍선을 아직 열지 않았으면 대화 알림을 띄운다.</summary>
    private bool ShouldShowDialogueBadge => Story.PendingStoryDialogueCount > 0 && !_bubble.IsOpen;

    private bool IsOverNotificationBadge(Vector2 local) =>
        (_dialogueBadgeRect.Size.X > 1f && _dialogueBadgeRect.HasPoint(local))
        || (_bubble.IsVisible && _bubble.HitRect.HasPoint(local))
        || (_sceneBadgeRect.Size.X > 1f && _sceneBadgeRect.HasPoint(local))
        || (_journalBadgeRect.Size.X > 1f && _journalBadgeRect.HasPoint(local))
        || (_offlineBadgeRect.Size.X > 1f && _offlineBadgeRect.HasPoint(local));

    /// <summary>대기 중인 스토리 대화 말풍선을 연다(대화 알림 클릭). 비강제 컷신이 열려 있으면 먼저 닫는다.</summary>
    private void OpenStoryDialogue()
    {
        DismissNonForcedCutsceneIfOpen();
        if (_bubble.Open(Story))
            _bubble.Update(0f, Story, canDisplay: _state != DockState.Collapsed && !_cutscene.IsActive);
        UpdateBadgeLayout();
        UpdateHoverOpacityAndClickThrough(0.1f, force: true);
        QueueRedraw();
    }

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
        if (IsPanelExpandedView)
            _lastPanelView = _view;
        _view = ActiveView.ExteriorView;
        _hideHudInExterior = hideHud;
        ApplyState(expanded ? DockState.Expanded : DockState.Docked);
    }

    private void SwitchToPanelView(ActiveView panelView)
    {
        DismissNonForcedCutsceneIfOpen();
        _view = panelView;
        _lastPanelView = panelView;
        _hideHudInExterior = false;
        ApplyState(DockState.Expanded);
    }

    private void SwitchToInteriorView() => SwitchToPanelView(ActiveView.InteriorView);
    private void SwitchToJournalView() => SwitchToPanelView(ActiveView.JournalView);
    private void SwitchToCrewView() => SwitchToPanelView(ActiveView.CrewView);
    private void SwitchToResourceView() => SwitchToPanelView(ActiveView.ResourceView);
    private void SwitchToCodexView() => SwitchToPanelView(ActiveView.CodexView);

    private void SwitchToLastPanelView()
    {
        ActiveView target = _lastPanelView is ActiveView.InteriorView or ActiveView.JournalView
            or ActiveView.CrewView or ActiveView.ResourceView or ActiveView.CodexView
            ? _lastPanelView
            : ActiveView.InteriorView;
        SwitchToPanelView(target);
    }

    private int Px(float dp) => Mathf.RoundToInt(dp * _scale);

    /// <summary>글자 크기(기준 dp + 피드백 2차 +2pt)를 픽셀로 바꾼다.</summary>
    private int Fs(float baseDp) => UiStyle.FontPx(baseDp, _scale);

    /// <summary>사각형 안에서 글자를 세로 가운데에 두는 기준선 Y(글자 크기와 무관하게 잘림 방지).</summary>
    private static float CenteredBaseline(Rect2 r, int fontSize) => r.Position.Y + (r.Size.Y + fontSize * 0.72f) * 0.5f;

    private static Rect2I BottomStrip(Rect2I usable, int height) =>
        new(usable.Position.X, usable.End.Y - height, usable.Size.X, height);

    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

    /// <summary>
    /// 창 상태 × 뷰 모드 × 불투명/클릭 투과 규칙(PHASE3B2_TECH 3.3·3.5·12.2·14절):
    /// - 접힘(Collapsed): 64×64 미니 탭 위만 클릭 수신.
    /// - 컷신 재생 중: 불투명(1.0), 컷신 카드·HUD·배지·[DEV] 영역만 클릭 수신하고 바깥은 투과.
    /// - 일반 뷰(NormalBar): 호버 자동 반투명 없음(깜빡임 제거). 기본값 불투명(1.0)+클릭 막음,
    ///   휠클릭 또는 메뉴로 반투명(0.40)+클릭 통과 전환(알림 배지·[DEV] 영역 클릭 및 대화 대기 알림·휠클릭 토글 유지).
    /// - 외부 주행 뷰(ExteriorView): 불투명 유지 + 창 전체 클릭 수신 + 커서 진입 시 우상단 [◀ 패널] 페이드인.
    /// - 확장 5탭(40~60% 공용): 불투명 유지, 패널·배지·[DEV] 영역만 클릭 수신하고 바깥 여백은 투과(HUD 숨김).
    /// </summary>
    private void UpdateHoverOpacityAndClickThrough(float dt, bool force = false)
    {
        Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        var windowRect = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        bool cursorInWindow = windowRect.HasPoint(local);
        bool overHudRect = _hudRect.Size.X > 1f && _hudRect.HasPoint(local);
        bool overBadge = IsOverNotificationBadge(local);
        bool overDevBtn = _devStoryMode && _devBtnRect.Size.X > 1f && _devBtnRect.HasPoint(local);

        _collapsedHovered = _state == DockState.Collapsed && overHudRect;

        float returnTarget = (!_cutscene.IsActive && _state != DockState.Collapsed && _view == ActiveView.ExteriorView && cursorInWindow)
            ? 1.0f : 0.0f;
        float returnBlend = force ? 1f : (1f - Mathf.Exp(-dt * 14f));
        _exteriorReturnAlpha = Mathf.Lerp(_exteriorReturnAlpha, returnTarget, returnBlend);
        if (Mathf.Abs(_exteriorReturnAlpha - returnTarget) < 0.01f)
            _exteriorReturnAlpha = returnTarget;

        float targetOpacity = 1.0f;
        bool clickThrough;

        if (_state == DockState.Collapsed)
        {
            clickThrough = !overHudRect;
        }
        else if (_cutscene.IsActive)
        {
            targetOpacity = 1.0f;
            clickThrough = !(_cutscene.PanelRect.HasPoint(local) || overHudRect || overBadge || overDevBtn);
        }
        else if (_view == ActiveView.ExteriorView)
        {
            targetOpacity = 1.0f;
            clickThrough = false;
        }
        else if (IsPanelExpandedView && _state == DockState.Expanded)
        {
            targetOpacity = 1.0f;
            clickThrough = !_interior.IsDragging && !(overHudRect || _expandedRect.HasPoint(local) || overBadge || overDevBtn);
        }
        else
        {
            if (_normalBarPassThrough)
            {
                targetOpacity = NormalBarPassThroughOpacity;
                // 반투명(클릭 통과) 상태에서도 알림 배지·[DEV] 버튼은 클릭 수신을 유지한다.
                clickThrough = !(overBadge || overDevBtn);
            }
            else
            {
                targetOpacity = 1.0f;
                clickThrough = false;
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
            GD.Print($"clickThrough -> {clickThrough} view={_view} passThrough={_normalBarPassThrough} cut={_cutscene.IsActive} opacity={_currentOpacity:0.00} mouseLocal={local}");
        _clickThrough = clickThrough;

        UpdateHoverTooltip(dt, local, cursorInWindow, _clock.Elapsed.TotalSeconds);
    }

    private void ToggleNormalBarPassThrough(double now)
    {
        _normalBarPassThrough = !_normalBarPassThrough;
        _session.UiSettings = _session.UiSettings with { NormalBarPassThrough = _normalBarPassThrough };
        ShowStatusToast(
            _normalBarPassThrough
                ? "반투명 · 클릭 통과 켜짐 (휠클릭으로 해제)"
                : "불투명 · 클릭 막음 (휠클릭으로 전환)",
            now,
            2.8);
        UpdateHoverOpacityAndClickThrough(0.1f, force: true);
        UpdateMenus();
        QueueRedraw();
    }

    private void UpdateHoverTooltip(float dt, Vector2 localMouse, bool cursorInWindow, double now)
    {
        if (!cursorInWindow || _clickThrough || _state == DockState.Collapsed || _cutscene.IsActive || _interior.IsDragging)
        {
            _tooltip.Hide();
            return;
        }

        // 11.3절: 헤더/컴팩트 HUD의 [머무르기] 버튼 호버 시 이벤트 대화 자동 정차 안내
        bool overStayBtn = (_state == DockState.Expanded && IsPanelExpandedView && _panelStayBtnRect.Size.X > 1f && _panelStayBtnRect.HasPoint(localMouse))
            || (_hudRect.Size.X > 1f && _stayBtnRect.Size.X > 1f && _stayBtnRect.HasPoint(localMouse));
        if (overStayBtn)
        {
            string live = Sim.IsEventHoldActive
                ? (Sim.StayOnNextStation ? "현재 상태: 대화 확인 대기 중 · 확인 후 역 머무름 예약됨" : "현재 상태: 대화 확인 대기 중 · 대화를 끝까지 확인하면 자동 출발")
                : (Sim.MotionState == TrainMotionState.StayingAtStation ? "현재 상태: 역에 머무르는 중 · 클릭하면 즉시 출발" : (Sim.StayOnNextStation ? "현재 상태: 다음 역 머무름 예약됨" : "현재 상태: 역에서 기본 정차 후 자동 출발"));
            var stayContent = new TooltipContent(
                "btn_stay_station",
                "역 머무르기",
                "운행 제어",
                "스토리 대화가 도착하면 대화 알림을 눌러 끝까지 확인할 때까지 역에 머무릅니다. 클릭하면 확인 후에도 계속 머무를지 예약할 수 있습니다.",
                "우클릭 메뉴의 '즉시 출발'로 대화 중에도 바로 출발할 수 있습니다.",
                live);
            _tooltip.Update(dt, localMouse, hasTarget: true, stayContent);
            return;
        }

        if (_state == DockState.Expanded && IsPanelExpandedView && _expandedRect.HasPoint(localMouse))
        {
            TooltipContent content = default;
            bool found = _view switch
            {
                ActiveView.InteriorView => _interior.TryGetHoverTooltip(localMouse, Sim, _buffs, _glossary, now, out content),
                ActiveView.ResourceView => _resourceView.TryGetHoverTooltip(localMouse, _session, _buffs, _glossary, now, out content),
                _ => false,
            };
            _tooltip.Update(dt, localMouse, found, content);
            return;
        }

        _tooltip.Hide();
    }

    // ---- 입력 처리 ----

    public override void _UnhandledInput(InputEvent e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        if (e is InputEventMouseButton { Pressed: true })
            _tooltip.Hide();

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

        // 1B. 15.2절: 열린 스토리 대화 말풍선 클릭 = 다음 줄 / 마지막 줄 뒤 닫기(확인 완료 → 정차 조건 충족 시 자동 출발)
        if (!_cutscene.IsActive && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } bubbleMb
            && _bubble.HandleClick(Story, bubbleMb.Position))
        {
            UpdateBadgeLayout();
            QueueRedraw();
            return;
        }

        // 2. 휠클릭(중간 버튼): 일반 뷰 반투명(클릭 통과) ↔ 불투명(클릭 막음) 토글
        // 정상 실행 시에는 DesktopListener의 Raw Input 마우스 경로가 클릭 통과 중에도 단일하게 처리하며,
        // 리스너 초기화 실패 시에만 Godot 입력 이벤트 폴백으로 처리한다.
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            if (_listener is null && !_cutscene.IsActive && _state == DockState.Docked && _view == ActiveView.NormalBar)
                ToggleNormalBarPassThrough(now);
            return;
        }

        // 3. 외부 주행 뷰: 우클릭 메뉴 / 우상단 호버 [◀ 패널] 버튼 좌클릭
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && e is InputEventMouseButton { Pressed: true } extMb)
        {
            if (extMb.ButtonIndex == MouseButton.Right)
            {
                ShowViewContextMenu();
                return;
            }
            if (extMb.ButtonIndex == MouseButton.Left && _exteriorReturnBtnRect.Size.X > 1f && _exteriorReturnBtnRect.HasPoint(extMb.Position))
            {
                SwitchToLastPanelView();
                return;
            }
        }

        // 4. 확장 패널 뷰별 입력 우선 처리(구역 상세 / 일지 / 승무원 / 자원 효율 / 도감)
        if (!_cutscene.IsActive && _state == DockState.Expanded && IsPanelExpandedView)
        {
            if (_view == ActiveView.InteriorView && _interior.HandleInput(e, _expandedContentRect, Sim, now, _scale))
            {
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.JournalView && _journal.HandleInput(e, _expandedContentRect, _session, _scale, out var requestedCut, out bool isReplay))
            {
                if (requestedCut is not null)
                    OpenCutscene(requestedCut, isReplay);
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.CrewView && _crew.HandleInput(e, _expandedContentRect, _session, now, _scale))
            {
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.CodexView && _codexView.HandleInput(e, _expandedContentRect, _session, now, _scale))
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
            // 15.2절: 접힌 탭의 대화 알림을 눌렀으면 펼치면서 바로 대화를 연다(강제 컷신이 먼저면 컷신 뒤에 알림으로 남음)
            if (!_cutscene.IsActive && Story.PendingStoryDialogueCount > 0)
                OpenStoryDialogue();
            return;
        }

        // 5. 확장 패널 상단 5탭 & 우측 3버튼([머무르기], [외부 뷰], [∨] 접기) — IsPanelExpandedView 가드 필수(3.4절)
        if (!_cutscene.IsActive && _state == DockState.Expanded && IsPanelExpandedView)
        {
            if (ExpandedCloseHitRect().HasPoint(mb.Position))
            {
                if (mb.ButtonIndex == MouseButton.Left)
                    SwitchToNormalBar();
                else if (mb.ButtonIndex == MouseButton.Right)
                    ApplyState(DockState.Collapsed);
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_panelStayBtnRect.Size.X > 1f && _panelStayBtnRect.HasPoint(mb.Position))
                {
                    Sim.ToggleStay();
                    QueueRedraw();
                    return;
                }
                if (_panelExteriorBtnRect.Size.X > 1f && _panelExteriorBtnRect.HasPoint(mb.Position))
                {
                    _lastPanelView = _view;
                    SwitchToExteriorView(expanded: true, hideHud: true);
                    return;
                }
                if (_tabInteriorRect.HasPoint(mb.Position))
                {
                    SwitchToInteriorView();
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
                if (_tabResourceRect.HasPoint(mb.Position))
                {
                    SwitchToResourceView();
                    return;
                }
                if (_tabCodexRect.HasPoint(mb.Position))
                {
                    SwitchToCodexView();
                    return;
                }
            }
        }

        // 6A. 알림/우체통 배지(HUD 표시 중 및 패널형 확장 뷰 공통)
        if (mb.ButtonIndex == MouseButton.Left)
        {
            if (_dialogueBadgeRect.Size.X > 1f && _dialogueBadgeRect.HasPoint(mb.Position))
            {
                if (!_cutscene.IsForcedActive)
                    OpenStoryDialogue();
                return;
            }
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
        }

        // 6B. 컴팩트 HUD 버튼들 — _hudRect.Size.X > 1f 단일 조건으로 유령 클릭 원천 차단(H4)
        bool hudVisible = _hudRect.Size.X > 1f;
        if (hudVisible)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_stayBtnRect.Size.X > 1f && _stayBtnRect.HasPoint(mb.Position))
                {
                    Sim.ToggleStay();
                    QueueRedraw();
                    return;
                }
                if (_exteriorBtnRect.Size.X > 1f && _exteriorBtnRect.HasPoint(mb.Position))
                {
                    if (_cutscene.IsForcedActive) return;
                    if (_view == ActiveView.ExteriorView)
                        SwitchToNormalBar();
                    else
                        SwitchToExteriorView(expanded: true, hideHud: true);
                    return;
                }
            }

            if (_handleRect.Size.X > 1f && HandleHitRect().HasPoint(mb.Position))
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (_cutscene.IsForcedActive) return;
                    if (_state == DockState.Docked)
                        SwitchToLastPanelView();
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

        // 7. 일반 뷰(불투명)·확장 패널 우클릭으로 뷰 컨텍스트 메뉴 열기(확장 창 높이·반투명 전환 등 접근)
        if (!_cutscene.IsActive && mb.ButtonIndex == MouseButton.Right)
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
        PerfBeginDraw();
        DrawFrame();
        PerfEndDraw();
    }

    private void DrawFrame()
    {
        double now = _clock.Elapsed.TotalSeconds;
        _expandedHeaderToastDrawn = false;
        var brass = UiStyle.Brass;
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.94f);

        if (_state == DockState.Collapsed)
        {
            DrawCollapsedMiniTab(brass, dark, now);
            return;
        }

        var winVec = new Vector2(_winSize.X, _winSize.Y);

        // 1. 외부 주행 배경 (기본 불투명; 일반 뷰 반투명 모드 시 Main.Modulate가 창 전체를 반투명화)
        var fullViewport = new Rect2(Vector2.Zero, winVec);
        _exterior.Draw(this, fullViewport, Sim, _buffs, now, _scale);

        // 외부 주행 뷰에서 HUD 숨김(순수 풍경) 시: 비방해 말풍선 + 은은한 조작 힌트 + 호버 [◀ 패널] 버튼만 표시
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior)
        {
            _bubble.Draw(this, winVec, _exterior.TrainBounds, new Rect2(), panelCoversCenter: false, _scale);
            DrawDialogueBadge(now);
            DrawString(ThemeDB.FallbackFont, new Vector2(_winSize.X - Px(260), _winSize.Y - Px(10)),
                "우클릭: 뷰 메뉴  |  우상단 [◀ 패널]: 복귀",
                HorizontalAlignment.Right, Px(248), Fs(FontDp - 1), new Color(0.95f, 0.90f, 0.78f, 0.65f));
            DrawExteriorReturnButton();
            if (_devStoryMode && _devBtnRect.Size.X > 1f)
                DrawDevButton();
            return;
        }

        // 2. 컷신 오버레이 또는 확장 5탭 패널 (IsPanelExpandedView 가드 필수 — 3.4절 M1)
        if (_cutscene.IsActive)
        {
            _cutscene.Draw(this, winVec, _hudRect, _scale);
        }
        else if (_state == DockState.Expanded && IsPanelExpandedView)
        {
            DrawExpandedChrome(brass, dark, now);
        }

        // 3. 비방해 말풍선 (컷신 재생 중엔 숨김, 일반 뷰 반투명 모드 시 창과 함께 반투명, 클릭 투과)
        if (!_cutscene.IsActive)
        {
            bool panelCoversCenter = _state == DockState.Expanded && IsPanelExpandedView;
            _bubble.Draw(this, winVec, _exterior.TrainBounds, _hudRect, panelCoversCenter, _scale, _expandedRect);
        }

        // 4. 컴팩트 HUD(숨김 상태 제외) + 알림/우체통 배지 + 외부 뷰 호버 복귀 버튼 + (--dev-story 전용) [DEV] 버튼
        if (_hudRect.Size.X > 1f)
            DrawCompactHud(brass, dark, now);
        DrawNotificationBadges(brass, now);
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView)
            DrawExteriorReturnButton();
        if (_devStoryMode && _devBtnRect.Size.X > 1f)
            DrawDevButton();

        DrawStatusOrErrorBanner(now);
        _tooltip.Draw(this, winVec, _scale);
    }

    private void DrawCollapsedMiniTab(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        bool eventHold = Sim.IsEventHoldActive;
        int pendingCutscenes = Story.PendingCutsceneCount;
        int pendingDialogue = Story.PendingStoryDialogueCount;
        bool urgentAlert = eventHold || pendingCutscenes > 0 || pendingDialogue > 0;
        int unreadDialogue = UnreadDialogueBadgeCount();
        bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;

        DrawRect(_hudRect, dark);

        float borderW = Mathf.Max(1f, Px(2));
        if (urgentAlert)
        {
            // 3.5절: 이벤트 역 대기 또는 컷신 대기 시 1.8초 주기의 완만한 맥동(알파 0.65~1.0)
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
            Color borderCol = brass.Lerp(UiStyle.BrassBright, _collapsedHovered ? 1f : pulse);
            borderCol.A = _collapsedHovered ? 1f : (0.65f + 0.35f * pulse);
            DrawRect(_hudRect, borderCol, filled: false, width: borderW);

            float pad = Px(7);
            float gaugeH = Mathf.Max(Px(16), _hudRect.Size.Y - pad * 2f - Px(13));
            DrawGaugeBars(new Rect2(pad, pad, _hudRect.Size.X - pad * 2f, gaugeH), compact: true);

            string statusLabel = eventHold ? "대화 대기" : (pendingDialogue > 0 ? "새 대화" : "새 장면");
            DrawString(font, new Vector2(Px(2), _hudRect.End.Y - Px(5)), statusLabel,
                HorizontalAlignment.Center, _hudRect.Size.X - Px(4), UiStyle.FontPx(8.5f, _scale, 7), UiStyle.BrassBright);

            int urgentCount = Math.Max(1, pendingDialogue + pendingCutscenes);
            string badgeText = urgentCount > 9 ? "9+" : urgentCount.ToString();
            Vector2 badgeCenter = new(_hudRect.End.X - Px(10), _hudRect.Position.Y + Px(10));
            float badgeR = Px(9);
            DrawCircle(badgeCenter, badgeR, UiStyle.UnreadDot);
            DrawArc(badgeCenter, badgeR, 0f, Mathf.Tau, 18, UiStyle.BrassBright, Mathf.Max(1f, Px(1.1f)));
            DrawString(font, new Vector2(badgeCenter.X - badgeR, badgeCenter.Y + Px(3.5f)), badgeText,
                HorizontalAlignment.Center, badgeR * 2f, UiStyle.FontPx(8.5f, _scale, 7), new Color(0.08f, 0.06f, 0.10f));
            return;
        }

        Color staticBorder = _collapsedHovered ? UiStyle.BrassBright : brass;
        DrawRect(_hudRect, staticBorder, filled: false, width: borderW);
        float basePad = Px(8);
        DrawGaugeBars(new Rect2(basePad, basePad, _hudRect.Size.X - basePad * 2f, _hudRect.Size.Y - basePad * 2f), compact: true);

        // 차순위: 일반 미확인 대사 또는 밤사이 정산(맥동 없는 정적 알림 점 + 건수)
        int passiveCount = unreadDialogue + (hasOffline ? 1 : 0);
        if (passiveCount > 0)
        {
            Vector2 dotCenter = new(_hudRect.End.X - Px(9), _hudRect.Position.Y + Px(9));
            float dotR = Px(6.5f);
            DrawCircle(dotCenter, dotR, UiStyle.AlertAmber);
            string passiveText = passiveCount > 9 ? "9+" : passiveCount.ToString();
            DrawString(font, new Vector2(dotCenter.X - dotR, dotCenter.Y + Px(3)), passiveText,
                HorizontalAlignment.Center, dotR * 2f, UiStyle.FontPx(7.5f, _scale, 6), new Color(0.08f, 0.06f, 0.10f));
        }
    }

    private void DrawExteriorReturnButton()
    {
        if (_exteriorReturnBtnRect.Size.X <= 1f || _exteriorReturnAlpha <= 0.02f) return;
        var font = ThemeDB.FallbackFont;
        float a = _exteriorReturnAlpha;
        DrawRect(_exteriorReturnBtnRect, new Color(0.11f, 0.10f, 0.16f, 0.86f * a));
        DrawRect(_exteriorReturnBtnRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, 0.85f * a),
            filled: false, width: Mathf.Max(1f, Px(1.3f)));
        int fs = Fs(FontDp - 1);
        DrawString(font, new Vector2(_exteriorReturnBtnRect.Position.X + Px(2), CenteredBaseline(_exteriorReturnBtnRect, fs)), "◀ 패널",
            HorizontalAlignment.Center, _exteriorReturnBtnRect.Size.X - Px(4), fs,
            new Color(UiStyle.TextPrimary.R, UiStyle.TextPrimary.G, UiStyle.TextPrimary.B, a));
    }

    private void DrawStatusOrErrorBanner(double now)
    {
        bool hasActiveToast = _statusToastText != null && now <= _statusToastUntil;
        string? text = null;
        Color color = UiStyle.BrassBright;
        if (hasActiveToast)
        {
            text = _statusToastText;
            color = UiStyle.BrassBright;
        }
        else if (_storyLoadError != null)
        {
            text = $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}";
            color = new Color(1f, 0.55f, 0.32f);
        }
        else if (_listenerError != null)
        {
            text = $"키보드 감지 실패: {_listenerError}";
            color = new Color(1f, 0.4f, 0.4f);
        }

        if (text is null) return;

        var font = ThemeDB.FallbackFont;
        if (_hudRect.Size.X > 1f)
        {
            int fs = Fs(FontDp - 1);
            float maxBannerW = Mathf.Max(Px(120), _winSize.X - Px(40));
            float textW = Mathf.Min(maxBannerW - Px(16), font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X);
            float bannerH = Px(20);
            float bannerY = Mathf.Max(Px(4), _hudRect.Position.Y - bannerH - Px(4));
            var banner = new Rect2(_hudRect.Position.X, bannerY, textW + Px(16), bannerH);
            DrawRect(banner, new Color(0.06f, 0.05f, 0.10f, 0.94f));
            DrawRect(banner, new Color(color.R, color.G, color.B, 0.70f), filled: false, width: Mathf.Max(1f, Px(1)));
            DrawString(font, banner.Position + new Vector2(Px(8), Px(14)),
                text, HorizontalAlignment.Left, banner.Size.X - Px(16), fs, color);
        }
        else if (_expandedRect.Size.X > 1f)
        {
            // M-2: 패널 뷰에서 지속 오류는 DrawExpandedChrome의 탭 바 아래 전용 20dp 스트립에 이미 표시됨(하단 푸터 가림 0px).
            // 일시 토스트도 헤더 중앙 요약 공간에 표시됐으면 건너뛰고, 좁은 창에서만 상단 경계에 짧게 폴백 표시한다.
            if (!hasActiveToast || _expandedHeaderToastDrawn) return;

            float bannerH = Px(20);
            float bannerW = Mathf.Min(_expandedRect.Size.X - Px(24), Px(460));
            var banner = new Rect2(_expandedRect.Position.X + Px(12), _expandedContentRect.Position.Y + Px(2), bannerW, bannerH);
            DrawRect(banner, new Color(0.06f, 0.05f, 0.10f, 0.92f));
            DrawRect(banner, new Color(color.R, color.G, color.B, 0.55f), filled: false, width: Mathf.Max(1f, Px(1)));
            DrawString(font, banner.Position + new Vector2(Px(8), Px(14)), text,
                HorizontalAlignment.Left, banner.Size.X - Px(16), Fs(FontDp - 1), color);
        }
    }

    private void DrawDevButton()
    {
        var font = ThemeDB.FallbackFont;
        DrawRect(_devBtnRect, new Color(0.24f, 0.14f, 0.08f, 0.94f));
        DrawRect(_devBtnRect, UiStyle.AlertAmber, filled: false, width: Mathf.Max(1f, Px(1.4f)));
        string label = $"DEV {_simSpeedScale:0}×";
        int fs = Fs(FontDp - 1.5f);
        DrawString(font, new Vector2(_devBtnRect.Position.X + Px(2), CenteredBaseline(_devBtnRect, fs)), label,
            HorizontalAlignment.Center, _devBtnRect.Size.X - Px(4), fs, UiStyle.BrassBright);
    }

    private void DrawExpandedChrome(Color brass, Color dark, double now)
    {
        if (!IsPanelExpandedView || _expandedRect.Size.X <= 1f) return;

        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2f));

        DrawRect(_expandedRect, UiStyle.PanelBg);
        DrawRect(_expandedRect, brass, filled: false, width: borderW);
        DrawLine(_expandedRect.Position + new Vector2(0, Px(40)),
            new Vector2(_expandedRect.End.X, _expandedRect.Position.Y + Px(40)),
            UiStyle.BrassDim, Mathf.Max(1, Px(1f)));

        if (HasPersistentError)
        {
            // M-2: 탭 바 아래 전용 20dp 경고 스트립(ApplyState에서 _expandedContentRect를 Px(62)로 내려 본문 겹침 없음)
            var errStrip = new Rect2(_expandedRect.Position.X + Px(6), _expandedRect.Position.Y + Px(42),
                _expandedRect.Size.X - Px(12), Px(21));
            string errText = _storyLoadError is not null
                ? $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}"
                : $"⚠ 키보드 감지 실패: {_listenerError}";
            Color errColor = _storyLoadError is not null
                ? new Color(1f, 0.55f, 0.32f)
                : new Color(1f, 0.45f, 0.42f);
            DrawRect(errStrip, new Color(0.18f, 0.08f, 0.08f, 0.92f));
            DrawRect(errStrip, new Color(errColor.R, errColor.G, errColor.B, 0.55f), filled: false, width: Mathf.Max(1f, Px(1)));
            DrawString(font, errStrip.Position + new Vector2(Px(8), Px(15)), errText,
                HorizontalAlignment.Left, errStrip.Size.X - Px(16), Fs(FontDp - 1.2f), errColor);
        }

        bool compactTabs = _expandedRect.Size.X < Px(640);
        int unreadDialogue = UnreadDialogueBadgeCount();
        string journalLabel = unreadDialogue > 0 ? $"일지 ({unreadDialogue})" : "일지";
        int unassignedCrew = Sim.Crew.Count(c => !c.IsAssigned);
        string crewLabel = compactTabs
            ? (unassignedCrew > 0 ? $"승무원!" : "승무원")
            : (unassignedCrew > 0 ? $"승무원 (!{unassignedCrew})" : $"승무원 ({Sim.Crew.Count})");
        bool fuelStalled = Sim.MotionState == TrainMotionState.StalledOutOfFuel;
        int unreadCodex = _session.Codex.CountUnread(Story);

        DrawTab(_tabInteriorRect, compactTabs ? "구역" : "구역 상세", _view == ActiveView.InteriorView, brass, font, highlightDot: false);
        DrawTab(_tabJournalRect, journalLabel, _view == ActiveView.JournalView, brass, font, highlightDot: unreadDialogue > 0);
        DrawTab(_tabCrewRect, crewLabel, _view == ActiveView.CrewView, brass, font, highlightDot: unassignedCrew > 0);
        DrawTab(_tabResourceRect, compactTabs ? "자원" : "자원 효율", _view == ActiveView.ResourceView, brass, font, highlightDot: fuelStalled);
        DrawTab(_tabCodexRect, "도감", _view == ActiveView.CodexView, brass, font, highlightDot: unreadCodex > 0);

        // M6 & M-2: 헤더 중앙 빈 공간에 핵심 자원·운행 요약 통합(일시 토스트 활성 시 임시 대체 표시해 본문 가림 제거)
        float infoLeft = _tabCodexRect.End.X + Px(10);
        bool devInHeader = _devStoryMode && _devBtnRect.Size.X > 1f && _devBtnRect.Position.Y < _expandedContentRect.Position.Y;
        float infoRight = devInHeader ? _devBtnRect.Position.X - Px(6) : _panelStayBtnRect.Position.X - Px(6);
        float infoMaxW = infoRight - infoLeft;
        bool hasActiveToast = _statusToastText != null && now <= _statusToastUntil;
        if (infoMaxW >= Px(140))
        {
            if (hasActiveToast)
            {
                DrawString(font, new Vector2(infoLeft, _expandedRect.Position.Y + Px(25)), _statusToastText!,
                    HorizontalAlignment.Left, infoMaxW, Fs(FontDp - 1), UiStyle.BrassBright);
                _expandedHeaderToastDrawn = true;
            }
            else
            {
                string summary = infoMaxW >= Px(240)
                    ? $"{Sim.Coins:N0}G | 톱니 {Sim.Gears:0} | 연료 {Sim.TankRatio * 100:0}% | {FormatMotionShort()}"
                    : $"{Sim.Coins:N0}G | 톱니 {Sim.Gears:0} | {Sim.TankRatio * 100:0}%";
                DrawString(font, new Vector2(infoLeft, _expandedRect.Position.Y + Px(25)), summary,
                    HorizontalAlignment.Left, infoMaxW, Fs(FontDp - 1), new Color(0.90f, 0.86f, 0.75f));
            }
        }

        // 우측 3버튼: [머무르기] [외부 뷰] [∨]
        DrawStayHeaderButton(_panelStayBtnRect, brass, font);
        DrawHeaderActionButton(_panelExteriorBtnRect, "외부 뷰", highlighted: false, eventAccent: false, brass, font);

        DrawRect(_expandedCloseRect, brass);
        var c = _expandedCloseRect.GetCenter();
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, -h), c + new Vector2(0, h), dark, borderW);
        DrawLine(c + new Vector2(0, h), c + new Vector2(w, -h), dark, borderW);

        switch (_view)
        {
            case ActiveView.InteriorView:
                _interior.Draw(this, _expandedContentRect, Sim, _buffs, now, _scale);
                break;
            case ActiveView.JournalView:
                _journal.Draw(this, _expandedContentRect, _session, _scale);
                break;
            case ActiveView.CrewView:
                _crew.Draw(this, _expandedContentRect, _session, now, _scale);
                break;
            case ActiveView.ResourceView:
                _resourceView.Draw(this, _expandedContentRect, _session, _buffs, _barDisplay, _barPeak, now, _scale);
                break;
            case ActiveView.CodexView:
                _codexView.Draw(this, _expandedContentRect, _session, now, _scale);
                break;
        }
    }

    private string FormatMotionShort() => Sim.MotionState switch
    {
        TrainMotionState.DockedAtStation when Sim.IsEventHoldActive => "대화 중",
        TrainMotionState.DockedAtStation => $"정차({Sim.DwellRemainingSeconds:0}s)",
        TrainMotionState.StayingAtStation => "머무르는 중",
        TrainMotionState.StalledOutOfFuel => "연료 정지",
        _ => $"→ {Sim.NextStationName} {Sim.LegProgressRatio * 100:0}%",
    };

    private (string Label, bool Highlighted, bool EventAccent) GetStayButtonVisual(bool compact)
    {
        if (Sim.IsEventHoldActive)
            return (Sim.StayOnNextStation ? (compact ? "대화✓" : "대화·머무름✓") : "대화 중", true, true);
        if (Sim.MotionState == TrainMotionState.StayingAtStation)
            return ("출발", true, false);
        if (Sim.StayOnNextStation)
            return ("머무름✓", true, false);
        return (compact ? "머무름" : "머무르기", false, false);
    }

    private void DrawStayHeaderButton(Rect2 r, Color brass, Font font)
    {
        var (label, highlighted, eventAccent) = GetStayButtonVisual(compact: false);
        DrawHeaderActionButton(r, label, highlighted, eventAccent, brass, font);
    }

    private void DrawHeaderActionButton(Rect2 r, string label, bool highlighted, bool eventAccent, Color brass, Font font)
    {
        Color bg = eventAccent
            ? new Color(0.16f, 0.28f, 0.34f, 0.96f)
            : (highlighted ? new Color(0.36f, 0.27f, 0.14f, 0.96f) : new Color(0.16f, 0.15f, 0.22f, 0.92f));
        Color border = eventAccent
            ? UiStyle.BrassBright
            : (highlighted ? brass : new Color(brass.R, brass.G, brass.B, 0.55f));
        Color textCol = eventAccent
            ? new Color(0.84f, 0.95f, 1.00f)
            : (highlighted ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);

        DrawRect(r, bg);
        DrawRect(r, border, filled: false, width: Mathf.Max(1f, Px(1.2f)));
        int fs = Fs(FontDp - 1);
        DrawString(font, new Vector2(r.Position.X + Px(2), CenteredBaseline(r, fs)), label,
            HorizontalAlignment.Center, r.Size.X - Px(4), fs, textCol);
    }

    private void DrawTab(Rect2 r, string text, bool active, Color brass, Font font, bool highlightDot)
    {
        DrawRect(r, active ? new Color(0.32f, 0.24f, 0.14f, 0.96f) : new Color(0.14f, 0.13f, 0.19f, 0.88f));
        DrawRect(r, active ? brass : new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1, Px(1.5f)));
        int fs = Fs(FontDp - 0.5f);
        DrawString(font, new Vector2(r.Position.X + Px(4), CenteredBaseline(r, fs)), text,
            HorizontalAlignment.Center, r.Size.X - Px(8), fs, active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
        if (highlightDot && !active)
            DrawCircle(new Vector2(r.End.X - Px(6), r.Position.Y + Px(6)), Px(2.8f), UiStyle.UnreadDot);
    }

    /// <summary>15.2절: 확인 대기 스토리 대화 알림(맥동 테두리 + 건수). 누르면 말풍선이 열린다.</summary>
    private void DrawDialogueBadge(double now)
    {
        int pending = Story.PendingStoryDialogueCount;
        if (_dialogueBadgeRect.Size.X <= 1f || pending <= 0 || _bubble.IsOpen) return;

        var font = ThemeDB.FallbackFont;
        float pulse = 0.65f + 0.35f * Mathf.Sin((float)(now * Math.Tau / 1.8));
        string label = Sim.IsEventHoldActive ? "💬 대화 대기" : "💬 새 대화";
        if (pending > 1) label += $" ({pending})";
        DrawRect(_dialogueBadgeRect, new Color(0.14f, 0.24f, 0.30f, 0.97f));
        DrawRect(_dialogueBadgeRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse),
            filled: false, width: Mathf.Max(1.5f, Px(1.8f)));
        DrawCircle(new Vector2(_dialogueBadgeRect.Position.X + Px(8), _dialogueBadgeRect.GetCenter().Y), Px(3), UiStyle.UnreadDot);
        DrawString(font, new Vector2(_dialogueBadgeRect.Position.X + Px(12), CenteredBaseline(_dialogueBadgeRect, Fs(FontDp - 1))), label,
            HorizontalAlignment.Center, _dialogueBadgeRect.Size.X - Px(16), Fs(FontDp - 1), new Color(0.88f, 0.97f, 1.00f));
    }

    private void DrawNotificationBadges(Color brass, double now)
    {
        var font = ThemeDB.FallbackFont;
        float pulse = 0.75f + 0.25f * Mathf.Sin((float)(now * 3.6));
        DrawDialogueBadge(now);

        int pendingNotifCutscenes = Story.CountPendingCutscenes(CutsceneDisplayMode.Notification);
        if (_sceneBadgeRect.Size.X > 1f && pendingNotifCutscenes > 0)
        {
            string label = pendingNotifCutscenes > 1 ? $"▶ 새 장면 ({pendingNotifCutscenes})" : "▶ 새 장면";
            DrawRect(_sceneBadgeRect, new Color(0.36f, 0.22f, 0.10f, 0.96f));
            DrawRect(_sceneBadgeRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse),
                filled: false, width: Mathf.Max(1.5f, Px(1.6f)));
            DrawString(font, new Vector2(_sceneBadgeRect.Position.X + Px(4), CenteredBaseline(_sceneBadgeRect, Fs(FontDp - 1))), label,
                HorizontalAlignment.Center, _sceneBadgeRect.Size.X - Px(8), Fs(FontDp - 1), UiStyle.BrassBright);
        }

        int unreadDialogue = UnreadDialogueBadgeCount();
        if (_journalBadgeRect.Size.X > 1f && unreadDialogue > 0)
        {
            string label = $"✉ 놓친 대사 {unreadDialogue}";
            DrawRect(_journalBadgeRect, new Color(0.16f, 0.14f, 0.22f, 0.95f));
            DrawRect(_journalBadgeRect, brass, filled: false, width: Mathf.Max(1f, Px(1.4f)));
            DrawCircle(new Vector2(_journalBadgeRect.Position.X + Px(8), _journalBadgeRect.GetCenter().Y), Px(3), UiStyle.UnreadDot);
            DrawString(font, new Vector2(_journalBadgeRect.Position.X + Px(12), CenteredBaseline(_journalBadgeRect, Fs(FontDp - 1))), label,
                HorizontalAlignment.Center, _journalBadgeRect.Size.X - Px(16), Fs(FontDp - 1), UiStyle.TextPrimary);
        }

        if (_offlineBadgeRect.Size.X > 1f && Sim.HasPendingOfflineRewards)
        {
            DrawRect(_offlineBadgeRect, new Color(0.14f, 0.19f, 0.24f, 0.95f));
            DrawRect(_offlineBadgeRect, UiStyle.SuccessMint, filled: false, width: Mathf.Max(1f, Px(1.4f)));
            DrawString(font, new Vector2(_offlineBadgeRect.Position.X + Px(4), CenteredBaseline(_offlineBadgeRect, Fs(FontDp - 1))), "🌙 밤사이 정산",
                HorizontalAlignment.Center, _offlineBadgeRect.Size.X - Px(8), Fs(FontDp - 1), UiStyle.SuccessMint);
        }
    }

    private void DrawCompactHud(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2f));
        DrawRect(_hudRect, dark);
        DrawRect(_hudRect, brass, filled: false, width: borderW);

        string motionText = FormatMotionShort();
        string topLine = $"{Sim.Coins:0}G  |  톱니 {Sim.Gears:0}  |  연료 {Sim.TankRatio * 100:0}%  |  {motionText}";
        DrawString(font, _hudRect.Position + new Vector2(Px(10), Px(17)), topLine,
            HorizontalAlignment.Left, _hudRect.Size.X - Px(76), Fs(FontDp - 1), new Color(0.95f, 0.90f, 0.76f));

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

        // 머무르기 버튼 (11.3절 이벤트 역 대화 중 상태 포함)
        var (stayLabel, staying, eventAccent) = GetStayButtonVisual(compact: true);
        DrawMiniButton(_stayBtnRect, stayLabel, staying, brass, font, eventAccent);

        // 외부 주행 뷰 / 일반 뷰 전환 버튼
        bool isExt = _view == ActiveView.ExteriorView;
        DrawMiniButton(_exteriorBtnRect, isExt ? "일반뷰" : "외부뷰", isExt, brass, font);
    }

    private void DrawMiniButton(Rect2 r, string label, bool highlighted, Color brass, Font font, bool eventAccent = false)
    {
        Color bg = eventAccent
            ? new Color(0.16f, 0.28f, 0.34f, 0.96f)
            : (highlighted ? new Color(0.36f, 0.27f, 0.14f, 0.95f) : new Color(0.16f, 0.15f, 0.21f, 0.92f));
        Color border = eventAccent ? UiStyle.BrassBright : (highlighted ? brass : new Color(brass.R, brass.G, brass.B, 0.55f));
        Color fg = eventAccent ? new Color(0.84f, 0.95f, 1.00f) : (highlighted ? new Color(1f, 0.95f, 0.80f) : Colors.White);
        DrawRect(r, bg);
        DrawRect(r, border, filled: false, width: Mathf.Max(1, Px(1f)));
        int fs = Fs(FontDp - 1);
        DrawString(font, new Vector2(r.Position.X + Px(2), CenteredBaseline(r, fs)), label,
            HorizontalAlignment.Center, r.Size.X - Px(4), fs, fg);
    }

    private void DrawGaugeBars(Rect2 area, bool compact)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var font = ThemeDB.FallbackFont;
        int fontSize = Fs(FontDp - 1);
        float groupGap = compact ? Px(3) : Px(8);
        float colW = (area.Size.X - groupGap * 3) / 4f;
        float labelH = compact ? 0f : Px(17);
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
        _trayHeightMenu = BuildHeightSubmenu("TrayExpandedHeight");
        _trayMenu.AddChild(_trayHeightMenu);

        _trayMenu.AddItem("열기/접기", (int)TrayMenuId.ToggleOpen);
        _trayMenu.AddCheckItem("외부 주행 뷰", (int)TrayMenuId.ExteriorMode);
        // 피드백 1차 #1: AddSubmenuNodeItem에 id=-1(기본값)을 쓰면 항목 인덱스(0..N)가 ID로 자동 부여되어
        // 다른 항목 ID와 충돌하므로 101+ 대역의 명시적 ID를 항상 지정한다.
        _trayMenu.AddSubmenuNodeItem("확장 창 높이", _trayHeightMenu, (int)TrayMenuId.HeightSubmenu);
        _trayMenu.AddCheckItem("반투명 · 클릭 통과 (휠클릭)", (int)TrayMenuId.NormalBarPassThrough);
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
        _viewHeightMenu = BuildHeightSubmenu("ViewExpandedHeight");
        _viewMenu.AddChild(_viewHeightMenu);

        _viewMenu.AddItem("일반 뷰로 전환", (int)ViewMenuId.ToNormal);
        _viewMenu.AddItem("이전 확장 탭으로 돌아가기", (int)ViewMenuId.ToLastPanel);
        _viewMenu.AddSeparator();
        _viewMenu.AddItem("구역 상세 뷰 열기", (int)ViewMenuId.ToInterior);
        _viewMenu.AddItem("일지 열기", (int)ViewMenuId.ToJournal);
        _viewMenu.AddItem("승무원 관리 열기", (int)ViewMenuId.ToCrew);
        _viewMenu.AddItem("자원 효율 열기", (int)ViewMenuId.ToResource);
        _viewMenu.AddItem("도감 열기", (int)ViewMenuId.ToCodex);
        _viewMenu.AddSeparator();
        _viewMenu.AddCheckItem("창 크게 보기 (확장)", (int)ViewMenuId.ToggleSize);
        _viewMenu.AddSubmenuNodeItem("확장 창 높이", _viewHeightMenu, (int)ViewMenuId.HeightSubmenu);
        _viewMenu.AddCheckItem("반투명 · 클릭 통과 (휠클릭)", (int)ViewMenuId.NormalBarPassThrough);
        _viewMenu.AddCheckItem("정류장 머무르기", (int)ViewMenuId.ToggleStay);
        _viewMenu.AddItem("즉시 출발", (int)ViewMenuId.DepartNow);
        _viewMenu.AddCheckItem("HUD 숨기기 (순수 풍경)", (int)ViewMenuId.ToggleHud);
        _viewMenu.AddSeparator();
        _viewMenu.AddItem("미니 탭으로 접기", (int)ViewMenuId.Collapse);
        if (_devStoryMode)
        {
            _viewDevMenu = BuildDevMenu("ViewDevMenu");
            _viewMenu.AddChild(_viewDevMenu);
            _viewMenu.AddSeparator();
            _viewMenu.AddSubmenuNodeItem("[DEV] 테스트 단축", _viewDevMenu, (int)ViewMenuId.DevSubmenu);

            _devMenu = BuildDevMenu("DevMenu");
            AddChild(_devMenu);
            _devMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();
        }
        _viewMenu.IdPressed += OnViewMenu;
        _viewMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();

        // 피드백 2차: 메뉴 글자도 기존 테마 크기에서 +2pt 키운다
        foreach (var menu in new[] { _trayMenu, _trayHeightMenu, _viewMenu, _viewHeightMenu, _viewDevMenu, _devMenu })
        {
            if (menu is null) continue;
            int baseSize = menu.GetThemeFontSize("font_size");
            menu.AddThemeFontSizeOverride("font_size", baseSize + (int)UiStyle.FontBoostDp); // PopupMenu 테마는 DPI 배율을 따로 받지 않으므로 픽셀 그대로 더한다
        }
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
            menu.AddRadioCheckItem(pct == 45 ? $"{pct}% (기본)" : $"{pct}%", pct);
        menu.IdPressed += OnExteriorHeightSelected;
        return menu;
    }

    private void OnExteriorHeightSelected(long percent)
    {
        _exteriorHeightPercent = SnapshotJson.SanitizeExteriorHeightPercent((int)percent);
        _session.UiSettings = _session.UiSettings with { ExteriorHeightPercent = _exteriorHeightPercent };
        if ((_view == ActiveView.ExteriorView || IsPanelExpandedView) && _state == DockState.Expanded && !_cutscene.IsActive)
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
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.NormalBarPassThrough), _normalBarPassThrough);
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
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.NormalBarPassThrough), _normalBarPassThrough);
            bool staying = Sim.MotionState == TrainMotionState.StayingAtStation || Sim.StayOnNextStation;
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleStay), staying);
            bool canDepartNow = Sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation || Sim.IsEventHoldActive;
            _viewMenu.SetItemDisabled(_viewMenu.GetItemIndex((int)ViewMenuId.DepartNow), !canDepartNow);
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
            case TrayMenuId.NormalBarPassThrough:
                ToggleNormalBarPassThrough(_clock.Elapsed.TotalSeconds);
                return;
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
            case ViewMenuId.ToLastPanel:
                SwitchToLastPanelView();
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
            case ViewMenuId.ToResource:
                SwitchToResourceView();
                break;
            case ViewMenuId.ToCodex:
                SwitchToCodexView();
                break;
            case ViewMenuId.ToggleSize:
                // L-2: 패널·확장 외부 뷰에서 해제하면 기본 바로 복귀, 기본 바에서 켜면 다른 외부 뷰 진입 경로와 동일하게 HUD 숨김 외부 뷰로 진입
                if (IsPanelExpandedView || _state == DockState.Expanded)
                    SwitchToNormalBar();
                else if (_view == ActiveView.NormalBar)
                    SwitchToExteriorView(expanded: true, hideHud: true);
                else
                    SwitchToExteriorView(expanded: true, hideHud: _hideHudInExterior);
                break;
            case ViewMenuId.NormalBarPassThrough:
                ToggleNormalBarPassThrough(_clock.Elapsed.TotalSeconds);
                return;
            case ViewMenuId.ToggleStay:
                Sim.ToggleStay();
                break;
            case ViewMenuId.DepartNow:
                // M4: 비상 출발은 GameSession.DepartNow()로 스토리 홀드 추적과 시뮬레이션을 원자적으로 정리
                _session.DepartNow();
                break;
            case ViewMenuId.ToggleHud:
                // M1: HUD 표시 토글 후 ApplyState를 반드시 재실행해 HUD/배지/클릭 영역을 즉시 재계산
                _hideHudInExterior = !_hideHudInExterior;
                ApplyState(_state);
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
        ShutdownDevPerf();
        GetTree().Quit();
    }
}
