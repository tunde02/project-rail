using System;
using System.Collections.Generic;
using System.Threading;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Persistence;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3D-1a 저장·복구·OS 종료 핸드셰이크·오프라인 정산 배지(Control 장면) 제어(docs/PHASE3D_TECH.md 4절).
/// </summary>
public partial class Main
{
    private const string OfflineBadgeScenePath = "res://ui/OfflineReportBadge.tscn";
    private const string SoundPanelScenePath = "res://ui/SoundPanel.tscn";
    private const string MediumOverlayScenePath = "res://ui/MediumOverlay.tscn";
    private const string MiniTabPanelScenePath = "res://ui/MiniTabPanel.tscn";
    private const string CompactHudScenePath = "res://ui/CompactHud.tscn";
    private const string HudOverlaysScenePath = "res://ui/HudOverlays.tscn";
    private const string DialogueBubbleScenePath = "res://ui/DialogueBubble.tscn";
    private const string CutsceneOverlayScenePath = "res://ui/CutsceneOverlay.tscn";
    private const string ExpandedShellScenePath = "res://ui/ExpandedShell.tscn";
    private const string JournalTabScenePath = "res://ui/JournalTab.tscn";
    private const string CrewTabScenePath = "res://ui/CrewTab.tscn";
    private const string ResourceTabScenePath = "res://ui/ResourceTab.tscn";
    private const string CodexTabScenePath = "res://ui/CodexTab.tscn";
    private const string HoverTooltipScenePath = "res://ui/HoverTooltip.tscn";
    private const string InteriorPanelScenePath = "res://ui/InteriorPanel.tscn";
    private const string EmotionTunerCardScenePath = "res://ui/EmotionTunerCard.tscn";

    private SaveRepository? _saveRepo;
    private AutosavePolicy _autosavePolicy = new(DateTimeOffset.UtcNow);
    private readonly SessionEndCoordinator _sessionEndCoordinator = new();
    private readonly ManualResetEventSlim _sessionEndSaveSignal = new(false);
    private string? _saveReadOnlyReason;
    private bool _startedFreshGame = true;
    private OfflineSettlement? _startupSettlement;
    private int _startupRestoredStops;
    private double _startupRestoredCoins;
    private double _startupRestoredGears;
    private int _runtimeOfflineSettleCount;

    private CanvasLayer? _controlLayer;
    private OfflineReportBadge? _offlineBadge;
    private SoundPanel? _soundPanel;
    private MediumOverlay? _mediumOverlay;
    private MiniTabPanel? _miniTabPanel;
    private CompactHud? _compactHud;
    private HudOverlays? _hudOverlays;
    private DialogueBubblePanel? _bubblePanel;
    private CutscenePanel? _cutscenePanel;
    private ExpandedShell? _expandedShell;
    private JournalTab? _journalTab;
    private CrewTab? _crewTab;
    private ResourceTab? _resourceTab;
    private CodexTab? _codexTab;
    private HoverTooltipPanel? _tooltipPanel;
    private InteriorPanel? _interiorPanel;
    private EmotionTunerCard? _tunerCard;

    private static string? TryParseSaveDir(string[] userArgs)
    {
        for (int i = 0; i < userArgs.Length; i++)
        {
            string arg = userArgs[i];
            const string prefix = "--save-dir=";
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string val = arg[prefix.Length..].Trim();
                if (!string.IsNullOrEmpty(val)) return val;
            }
            else if (string.Equals(arg, "--save-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < userArgs.Length)
            {
                string val = userArgs[i + 1].Trim();
                if (!string.IsNullOrEmpty(val)) return val;
            }
        }
        return null;
    }

    private GameSession LoadOrCreateSession(
        string[] userArgs,
        IReadOnlyList<StoryChapterData> chapters,
        CodexCatalog codex,
        DateTimeOffset utcNow,
        out bool isFreshGame,
        out string? startupToast)
    {
        isFreshGame = true;
        _startedFreshGame = true;
        _startupSettlement = null;
        _startupRestoredStops = 0;
        _startupRestoredCoins = 0.0;
        _startupRestoredGears = 0.0;
        _runtimeOfflineSettleCount = 0;
        startupToast = null;
        _saveReadOnlyReason = null;
        _saveRepo = null;
        _autosavePolicy = new AutosavePolicy(utcNow);

        if (_noSaveMode)
            return GameSession.CreateNew(chapters, codex);

        string saveDir = TryParseSaveDir(userArgs) ?? ProjectSettings.GlobalizePath("user://");
        var store = new UserDirSaveStore(saveDir);
        _saveRepo = new SaveRepository(store);

        var loadResult = _saveRepo.Load(utcNow);
        switch (loadResult.Kind)
        {
            case SaveLoadKind.Loaded:
            case SaveLoadKind.RecoveredFromBackup:
                isFreshGame = false;
                _startedFreshGame = false;
                var (loadedSession, settlement) = GameSession.LoadAndSettle(
                    loadResult.Snapshot!,
                    chapters,
                    utcNow,
                    autoClaimIfBelowReportThreshold: true,
                    codex: codex);
                _startupSettlement = settlement;
                _startupRestoredStops = loadedSession.Simulation.SectionStops;
                _startupRestoredCoins = loadedSession.Simulation.Coins;
                _startupRestoredGears = loadedSession.Simulation.Gears;

                if (loadResult.Kind == SaveLoadKind.RecoveredFromBackup)
                    startupToast = "⚠ 세이브 파일 손상으로 백업(.bak)에서 복구했습니다.";

                if (settlement.AppliedSeconds > 0.0 && CanSaveRepositoryWrite(loadedSession))
                {
                    // 정산 직후 즉시 저장해 재실행 시 이중 정산을 차단한다(PHASE3D_TECH 4.2절)
                    TrySaveSnapshot(loadedSession, utcNow, "startup_settle");
                }
                return loadedSession;

            case SaveLoadKind.FutureSchema:
                _saveReadOnlyReason = "상위 버전 세이브 감지(읽기 전용 안전 모드 — 자동 저장 꺼짐)";
                GD.PushWarning($"세이브 읽기 전용 안전 모드: {loadResult.Detail}");
                return GameSession.CreateNew(chapters, codex);

            case SaveLoadKind.Corrupt:
                startupToast = "⚠ 세이브가 손상되어 새 여정으로 시작합니다(원본 격리됨).";
                GD.PushWarning($"세이브 손상 격리({loadResult.QuarantinedAs}): {loadResult.Detail}");
                return GameSession.CreateNew(chapters, codex);

            default: // Fresh
                var fresh = GameSession.CreateNew(chapters, codex);
                var legacyUi = _saveRepo.TryReadLegacyUiSettings();
                if (legacyUi is not null)
                    fresh.UiSettings = legacyUi;
                return fresh;
        }
    }

    private bool CanSaveRepositoryWrite(GameSession? session) =>
        !_noSaveMode
        && _saveReadOnlyReason is null
        && _saveRepo is not null
        && !_saveRepo.IsReadOnly
        && session is not null
        && session.Story.GetLoadedChapters().Count > 0;

    private string? TrySaveSnapshot(GameSession session, DateTimeOffset utcNow, string reason)
    {
        if (!CanSaveRepositoryWrite(session)) return null;
        try
        {
            string? json = _saveRepo!.Save(session.CaptureSnapshot(utcNow));
            if (json is not null)
            {
                session.ClearDirty();
                _autosavePolicy.MarkSaved(utcNow);
                _sessionEndCoordinator.RecordLastSavedJson(json);
                if (_devDiag)
                    GD.Print($"save[{reason}]: ok ({json.Length} bytes)");
            }
            return json;
        }
        catch (Exception e)
        {
            _autosavePolicy.MarkFailed(utcNow);
            GD.PushError($"세이브 저장 실패({reason}, 연속 {_autosavePolicy.ConsecutiveFailures}회): {e.Message}");
            if (_autosavePolicy.ConsecutiveFailures == 1 || _autosavePolicy.ConsecutiveFailures == 3)
                ShowStatusToast($"⚠ 자동 저장 실패(재시도 대기 중): {e.Message}", _clock.Elapsed.TotalSeconds, 6.0);
            return null;
        }
    }

    private void SaveNow(DateTimeOffset utcNow, string reason)
    {
        if (_session is null) return;
        TrySaveSnapshot(_session, utcNow, reason);
    }

    private void WireSessionEndingHook()
    {
        if (_listener is null || !CanAutoSave) return;

        _listener.OnSessionEndingSync = isFinal =>
        {
            var outcome = _sessionEndCoordinator.HandleSessionEndingSync(
                isFinal,
                resetMainSaveSignal: () => _sessionEndSaveSignal.Reset(),
                waitForMainThreadSave: timeout => _sessionEndSaveSignal.Wait(timeout),
                writeFallback: json =>
                {
                    try
                    {
                        _saveRepo?.WriteRawFallback(json);
                    }
                    catch (Exception e)
                    {
                        GD.PushError($"OS 종료 폴백 저장 실패: {e.Message}");
                    }
                });

            if (_devDiag)
                GD.Print($"session-end sync(isFinal={isFinal}): {outcome}");
        };
    }

    private void ProcessPersistenceFrame(
        FrameStepOutcome frameOutcome,
        IReadOnlyList<DesktopSystemEvent>? sysEvents,
        DateTimeOffset utcNow)
    {
        if (sysEvents is not null)
        {
            for (int i = 0; i < sysEvents.Count; i++)
            {
                if (sysEvents[i] == DesktopSystemEvent.SessionEndingCancelled)
                    _sessionEndCoordinator.NotifyCancelled();
            }
        }

        bool forceImmediate = frameOutcome.SettledOffline || frameOutcome.EnteredGarage || frameOutcome.SessionEndingRequested;
        if (_autosavePolicy.ShouldSave(CanAutoSave, _session.IsDirty, forceImmediate, utcNow))
        {
            string reason = frameOutcome.SessionEndingRequested ? "session_ending"
                : frameOutcome.SettledOffline ? "offline_settled"
                : frameOutcome.EnteredGarage ? "entered_garage"
                : _session.IsDirty ? "dirty_debounce"
                : "periodic";
            string? json = TrySaveSnapshot(_session, utcNow, reason);
            if (frameOutcome.SessionEndingRequested)
            {
                _sessionEndCoordinator.NotifyMainThreadSaved(json);
                _sessionEndSaveSignal.Set();
            }
        }
        else if (frameOutcome.SessionEndingRequested)
        {
            _sessionEndSaveSignal.Set();
        }
    }

    private void SetupControlUi()
    {
        _controlLayer = new CanvasLayer { Name = "ControlOverlayLayer", Layer = 10 };
        AddChild(_controlLayer);

        var compactPacked = ResourceLoader.Load<PackedScene>(CompactHudScenePath);
        if (compactPacked is not null)
        {
            _compactHud = compactPacked.Instantiate<CompactHud>();
            _compactHud.HandleLeftPressed += OnCompactHandleLeft;
            _compactHud.HandleRightPressed += OnCompactHandleRight;
            _compactHud.StayPressed += OnCompactStayPressed;
            _compactHud.ExteriorPressed += OnCompactExteriorPressed;
            _compactHud.ContextMenuRequested += ShowViewContextMenu;
            _compactHud.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_compactHud);
        }
        else
            GD.PushWarning($"컴팩트 HUD 장면 로드 실패: {CompactHudScenePath}");

        var overlaysPacked = ResourceLoader.Load<PackedScene>(HudOverlaysScenePath);
        if (overlaysPacked is not null)
        {
            _hudOverlays = overlaysPacked.Instantiate<HudOverlays>();
            _hudOverlays.DialogueBadgePressed += OnDialogueBadgePressed;
            _hudOverlays.SceneBadgePressed += OnSceneBadgePressed;
            _hudOverlays.JournalBadgePressed += OnJournalBadgePressed;
            _hudOverlays.ExteriorReturnPressed += SwitchToLastPanelView;
            _hudOverlays.DevButtonPressed += ShowDevMenu;
            _hudOverlays.ContextMenuRequested += ShowViewContextMenu;
            _hudOverlays.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_hudOverlays);
        }
        else
            GD.PushWarning($"HUD 오버레이 장면 로드 실패: {HudOverlaysScenePath}");

        var bubblePacked = ResourceLoader.Load<PackedScene>(DialogueBubbleScenePath);
        if (bubblePacked is not null)
        {
            _bubblePanel = bubblePacked.Instantiate<DialogueBubblePanel>();
            _bubblePanel.AdvanceRequested += OnDialogueBubbleAdvance;
            _bubblePanel.ContextMenuRequested += ShowViewContextMenu;
            _bubblePanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_bubblePanel);
        }
        else
            GD.PushWarning($"말풍선 장면 로드 실패: {DialogueBubbleScenePath}");

        var cutscenePacked = ResourceLoader.Load<PackedScene>(CutsceneOverlayScenePath);
        if (cutscenePacked is not null)
        {
            _cutscenePanel = cutscenePacked.Instantiate<CutscenePanel>();
            _cutscenePanel.AdvanceRequested += OnCutsceneAdvance;
            _cutscenePanel.SkipRequested += OnCutsceneSkip;
            _cutscenePanel.LaterRequested += OnCutsceneLater;
            _cutscenePanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_cutscenePanel);
        }
        else
            GD.PushWarning($"컷신 오버레이 장면 로드 실패: {CutsceneOverlayScenePath}");

        var packed = ResourceLoader.Load<PackedScene>(OfflineBadgeScenePath);
        if (packed is not null)
        {
            _offlineBadge = packed.Instantiate<OfflineReportBadge>();
            _offlineBadge.ClaimRequested += OnOfflineBadgeClaimed;
            _controlLayer.AddChild(_offlineBadge);
        }
        else
        {
            GD.PushWarning($"오프라인 배지 장면 로드 실패: {OfflineBadgeScenePath}");
        }

        var soundPacked = ResourceLoader.Load<PackedScene>(SoundPanelScenePath);
        if (soundPacked is not null)
        {
            _soundPanel = soundPacked.Instantiate<SoundPanel>();
            _soundPanel.SettingsPreviewed += OnSoundPanelPreviewed;
            _soundPanel.SettingsCommitted += OnSoundPanelCommitted;
            _controlLayer.AddChild(_soundPanel);
        }
        else
        {
            GD.PushWarning($"사운드 패널 장면 로드 실패: {SoundPanelScenePath}");
        }

        var mediumPacked = ResourceLoader.Load<PackedScene>(MediumOverlayScenePath);
        if (mediumPacked is not null)
        {
            _mediumOverlay = mediumPacked.Instantiate<MediumOverlay>();
            _mediumOverlay.AlertBubblePressed += OnMediumAlertBubblePressed;
            _mediumOverlay.ContextMenuRequested += ShowMiniTabContextMenu;
            _mediumOverlay.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_mediumOverlay);
        }
        else
        {
            GD.PushWarning($"중간 뷰 오버레이 장면 로드 실패: {MediumOverlayScenePath}");
        }

        var miniPacked = ResourceLoader.Load<PackedScene>(MiniTabPanelScenePath);
        if (miniPacked is not null)
        {
            _miniTabPanel = miniPacked.Instantiate<MiniTabPanel>();
            _controlLayer.AddChild(_miniTabPanel);
        }
        else
        {
            GD.PushWarning($"최소화 뷰 패널 장면 로드 실패: {MiniTabPanelScenePath}");
        }

        var shellPacked = ResourceLoader.Load<PackedScene>(ExpandedShellScenePath);
        if (shellPacked is not null)
        {
            _expandedShell = shellPacked.Instantiate<ExpandedShell>();
            _expandedShell.TabSelected += OnExpandedTabSelected;
            _expandedShell.StayPressed += OnCompactStayPressed;
            _expandedShell.ExteriorPressed += OnExpandedExteriorPressed;
            _expandedShell.CloseLeftPressed += SwitchToNormalBar;
            _expandedShell.CloseRightPressed += () => ApplyState(DockState.Collapsed);
            _expandedShell.ContextMenuRequested += ShowViewContextMenu;
            _expandedShell.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_expandedShell);
        }

        var journalPacked = ResourceLoader.Load<PackedScene>(JournalTabScenePath);
        if (journalPacked is not null)
        {
            _journalTab = journalPacked.Instantiate<JournalTab>();
            _journalTab.CutsceneRequested += OpenCutscene;
            _journalTab.ContextMenuRequested += ShowViewContextMenu;
            _journalTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_journalTab);
        }

        var crewPacked = ResourceLoader.Load<PackedScene>(CrewTabScenePath);
        if (crewPacked is not null)
        {
            _crewTab = crewPacked.Instantiate<CrewTab>();
            _crewTab.ContextMenuRequested += ShowViewContextMenu;
            _crewTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_crewTab);
        }

        var resPacked = ResourceLoader.Load<PackedScene>(ResourceTabScenePath);
        if (resPacked is not null)
        {
            _resourceTab = resPacked.Instantiate<ResourceTab>();
            _resourceTab.ContextMenuRequested += ShowViewContextMenu;
            _resourceTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_resourceTab);
        }

        var codexPacked = ResourceLoader.Load<PackedScene>(CodexTabScenePath);
        if (codexPacked is not null)
        {
            _codexTab = codexPacked.Instantiate<CodexTab>();
            _codexTab.ContextMenuRequested += ShowViewContextMenu;
            _codexTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_codexTab);
        }

        var interiorPacked = ResourceLoader.Load<PackedScene>(InteriorPanelScenePath);
        if (interiorPacked is not null)
        {
            _interiorPanel = interiorPacked.Instantiate<InteriorPanel>();
            _interiorPanel.ResetViewRequested += () => { _interior.ResetView(); QueueRedraw(); };
            _interiorPanel.ContextMenuRequested += ShowViewContextMenu;
            _interiorPanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_interiorPanel);
        }

        var tunerPacked = ResourceLoader.Load<PackedScene>(EmotionTunerCardScenePath);
        if (tunerPacked is not null)
        {
            _tunerCard = tunerPacked.Instantiate<EmotionTunerCard>();
            _tunerCard.TuneRequested += OnTunerTuneRequested;
            _tunerCard.ViewSceneRequested += OnTunerViewSceneRequested;
            _tunerCard.ContextMenuRequested += ShowViewContextMenu;
            _tunerCard.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_tunerCard);
        }

        var tooltipPacked = ResourceLoader.Load<PackedScene>(HoverTooltipScenePath);
        if (tooltipPacked is not null)
        {
            _tooltipPanel = tooltipPacked.Instantiate<HoverTooltipPanel>();
            _controlLayer.AddChild(_tooltipPanel);
        }

        // HudOverlays(배지·DEV)·DialogueBubblePanel·CutscenePanel·HoverTooltipPanel이 확장 탭보다 위에 표시되도록 Z-order 정렬
        if (_hudOverlays is not null) _controlLayer.MoveChild(_hudOverlays, _controlLayer.GetChildCount() - 1);
        if (_bubblePanel is not null) _controlLayer.MoveChild(_bubblePanel, _controlLayer.GetChildCount() - 1);
        if (_cutscenePanel is not null) _controlLayer.MoveChild(_cutscenePanel, _controlLayer.GetChildCount() - 1);
        if (_offlineBadge is not null) _controlLayer.MoveChild(_offlineBadge, _controlLayer.GetChildCount() - 1);
        if (_soundPanel is not null) _controlLayer.MoveChild(_soundPanel, _controlLayer.GetChildCount() - 1);
        if (_tooltipPanel is not null) _controlLayer.MoveChild(_tooltipPanel, _controlLayer.GetChildCount() - 1);

        // 전체 Control UI 장면에 Galmuri11 도트 한글 공용 테마 일괄 적용
        var uiTheme = ArtAssets.LoadUiTheme();
        foreach (Node child in _controlLayer.GetChildren())
        {
            if (child is Control ctrl)
                ctrl.Theme = uiTheme;
        }
    }

    private void OnExpandedTabSelected(int tabIndex)
    {
        AudioController.TryPlaySfx("ui_click");
        switch (tabIndex)
        {
            case 0: SwitchToInteriorView(); break;
            case 1: SwitchToJournalView(); break;
            case 2: SwitchToCrewView(); break;
            case 3: SwitchToResourceView(); break;
            case 4: SwitchToCodexView(); break;
        }
    }

    private void OnExpandedExteriorPressed()
    {
        _lastPanelView = _view;
        SwitchToExteriorView(expanded: true, hideHud: true);
    }

    private void OnCompactHandleLeft()
    {
        if (_cutscene.IsForcedActive) return;
        if (_state == DockState.Docked)
            SwitchToLastPanelView();
        else
            SwitchToNormalBar();
    }

    private void OnCompactHandleRight()
    {
        if (_cutscene.IsActive)
        {
            _cutscene.CloseWithoutComplete();
            _preCutsceneState = null;
        }
        ApplyState(DockState.Collapsed);
    }

    private void OnCompactStayPressed()
    {
        Sim.ToggleStay();
        QueueRedraw();
    }

    private void OnCompactExteriorPressed()
    {
        if (_cutscene.IsForcedActive) return;
        if (_view == ActiveView.ExteriorView)
            SwitchToNormalBar();
        else
            SwitchToExteriorView(expanded: true, hideHud: true);
    }

    private void OnDialogueBadgePressed()
    {
        if (!_cutscene.IsForcedActive)
            OpenStoryDialogue();
    }

    private void OnSceneBadgePressed()
    {
        if (!_cutscene.IsForcedActive && NextNotificationCutscene() is { } notif)
        {
            OpenCutscene(notif, isReplay: false);
            QueueRedraw();
        }
    }

    private void OnJournalBadgePressed()
    {
        if (!_cutscene.IsForcedActive)
        {
            _journalTab?.FocusUnread(Story);
            SwitchToJournalView();
            QueueRedraw();
        }
    }

    private void OnDialogueBubbleAdvance()
    {
        if (_cutscene.IsActive) return;
        if (_bubble.Advance(_session))
        {
            UpdateBadgeLayout();
            UpdateControlUiLayout(0f);
            QueueRedraw();
        }
    }

    private void OnCutsceneAdvance()
    {
        if (!_cutscene.IsActive) return;
        _cutscene.AdvanceOrComplete(out var completedCut, out bool wasReplay);
        CompleteOrRefreshCutscene(completedCut, dismissed: false, wasReplay);
    }

    private void OnCutsceneSkip()
    {
        if (!_cutscene.IsActive) return;
        _cutscene.Skip(out var completedCut, out bool wasReplay);
        CompleteOrRefreshCutscene(completedCut, dismissed: false, wasReplay);
    }

    private void OnCutsceneLater()
    {
        if (!_cutscene.IsActive) return;
        if (_cutscene.DismissLater())
            CompleteOrRefreshCutscene(null, dismissed: true, wasReplay: false);
    }

    private void CompleteOrRefreshCutscene(NarrativePresentation? completedCut, bool dismissed, bool wasReplay)
    {
        if (completedCut is not null)
        {
            if (!wasReplay)
            {
                _session.CompleteCutscene(completedCut.SourceId);
                _session.MarkJournalRead(completedCut.EntryId);
            }
            FinishCutsceneSession();
        }
        else if (dismissed)
        {
            FinishCutsceneSession();
        }
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void ToggleSoundPanel()
    {
        if (_soundPanel is null || _session is null || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium) return;
        if (_soundPanel.IsOpen)
            _soundPanel.Close();
        else
        {
            _soundPanel.Open(_session.AudioSettings);
            UpdateControlUiLayout(0f);
        }
    }

    private void OnSoundPanelPreviewed(AudioSettingsSnapshot settings) =>
        ApplyAudioSettingsFromUi(settings, commit: false);

    private void OnSoundPanelCommitted(AudioSettingsSnapshot settings) =>
        ApplyAudioSettingsFromUi(settings, commit: true);

    private void OnRuntimeOfflineSettled(OfflineSettlement settlement)
    {
        _runtimeOfflineSettleCount++;
        if (_devDiag)
        {
            GD.Print($"offline settled event: applied={settlement.AppliedSeconds:0}s fuel={settlement.FuelProduced:0.0} gears={settlement.GearsProduced:0.0}");
        }
        UpdateControlUiLayout();
    }

    private void OnOfflineBadgeClaimed()
    {
        if (_session is null) return;
        AudioController.TryPlaySfx("coin");
        double now = _clock.Elapsed.TotalSeconds;
        var claim = _session.ClaimOfflineRewards();
        double totalFuel = claim.FuelToTank + claim.FuelToSurplus;
        ShowStatusToast($"밤사이 정산 수령 완료 (+금화 {claim.CoinsClaimed:N0}G, +연료 {totalFuel:0.0}, +톱니 {claim.GearsClaimed:0.0})", now);
        SaveNow(DateTimeOffset.UtcNow, "offline_claim");
        UpdateControlUiLayout();
        QueueRedraw();
    }

    private void UpdateControlUiLayout(float dt = 0f)
    {
        if (_controlLayer is null || _session is null) return;

        double now = _clock.Elapsed.TotalSeconds;
        var winVec = new Vector2(_winSize.X, _winSize.Y);
        bool isCollapsedVisible = _state == DockState.Collapsed;
        bool isMediumVisible = !_cutscene.IsActive && _state == DockState.Medium;
        bool isStandardOrCutscene = _state is not (DockState.Collapsed or DockState.Medium);
        bool canShowStandardLayer = !_cutscene.IsActive && isStandardOrCutscene;
        _controlLayer.Visible = true;

        if (_miniTabPanel is not null)
        {
            _miniTabPanel.Visible = isCollapsedVisible;
            if (isCollapsedVisible)
            {
                bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
                int passiveCount = UnreadDialogueBadgeCount() + (hasOffline ? 1 : 0);
                _miniTabPanel.UpdateState(
                    winVec,
                    _scale,
                    Sim,
                    _buffs,
                    now,
                    _collapsedHovered,
                    Story.PendingStoryDialogueCount,
                    Story.PendingCutsceneCount,
                    passiveCount);
            }
        }

        if (_mediumOverlay is not null)
        {
            _mediumOverlay.Visible = isMediumVisible;
            if (isMediumVisible)
            {
                int pendingDialogue = Story.PendingStoryDialogueCount;
                int urgentCount = pendingDialogue
                    + Story.CountPendingCutscenes(CutsceneDisplayMode.Forced)
                    + PendingNotificationCutsceneCount();
                bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
                int passiveCount = UnreadDialogueBadgeCount() + (hasOffline ? 1 : 0);
                _mediumOverlay.UpdateState(
                    winVec,
                    _scale,
                    Sim,
                    _buffs,
                    now,
                    _exterior.TrainBounds,
                    pendingDialogue,
                    urgentCount,
                    passiveCount);
            }
        }

        // UI-03: 컴팩트 HUD (일반 뷰·컷신 중 표시, 최소화/중간/확장 5탭/순수 외부 뷰에서 숨김)
        bool showCompactHud = isStandardOrCutscene && _hudRect.Size.X > 1f;
        if (_compactHud is not null)
        {
            _compactHud.Visible = showCompactHud;
            if (showCompactHud)
            {
                var (stayLabel, staying) = GetStayButtonVisual(compact: true);
                _compactHud.UpdateState(
                    _hudRect,
                    _scale,
                    Sim,
                    _buffs,
                    _barDisplay,
                    _barPeak,
                    BarsPerGroup,
                    SegmentCount,
                    now,
                    FormatMotionShort(),
                    _state == DockState.Docked,
                    stayLabel,
                    staying,
                    _view == ActiveView.ExteriorView);
            }
        }

        // UI-08: 확장 5탭 공통 크롬 + UI-10~13 각 탭 Control 장면
        bool showExpandedShell = canShowStandardLayer && _state == DockState.Expanded && IsPanelExpandedView && _expandedRect.Size.X > 1f;
        if (_expandedShell is not null)
        {
            if (showExpandedShell)
            {
                bool compactTabs = _expandedRect.Size.X < Px(640);
                int unreadDialogue = UnreadDialogueBadgeCount();
                int unassignedCrew = 0;
                for (int i = 0; i < Sim.Crew.Count; i++)
                    if (!Sim.Crew[i].IsAssigned) unassignedCrew++;
                bool fuelStalled = Sim.MotionState == TrainMotionState.StalledOutOfFuel;
                int unreadCodex = _session.Codex.CountUnread(Story);

                string[] tabLabels =
                {
                    compactTabs ? "구역" : "구역 상세",
                    unreadDialogue > 0 ? $"일지 ({unreadDialogue})" : "일지",
                    compactTabs ? (unassignedCrew > 0 ? "승무원!" : "승무원") : (unassignedCrew > 0 ? $"승무원 (!{unassignedCrew})" : $"승무원 ({Sim.Crew.Count})"),
                    compactTabs ? "자원" : "자원 효율",
                    "도감",
                };
                bool[] tabDots = { IsTunerReady(), unreadDialogue > 0, unassignedCrew > 0, fuelStalled, unreadCodex > 0 };
                int activeTabIdx = _view switch
                {
                    ActiveView.InteriorView => 0,
                    ActiveView.JournalView => 1,
                    ActiveView.CrewView => 2,
                    ActiveView.ResourceView => 3,
                    ActiveView.CodexView => 4,
                    _ => 0,
                };
                string summary = $"{Sim.Coins:N0}G | 톱니 {Sim.Gears:0} | 연료 {Sim.TankRatio * 100:0}% | {FormatMotionShort()}";
                string? activeToast = (_statusToastText != null && now <= _statusToastUntil) ? _statusToastText : null;
                var (stayLbl, stayHi) = GetStayButtonVisual(compact: false);

                string? errText = _storyLoadError is not null
                    ? $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}"
                    : _saveReadOnlyReason is not null
                        ? $"⚠ {_saveReadOnlyReason}"
                        : _listenerError is not null
                            ? $"⚠ 키보드 감지 실패: {_listenerError}"
                            : null;
                Color errCol = _storyLoadError is not null
                    ? new Color(1f, 0.55f, 0.32f)
                    : _saveReadOnlyReason is not null ? UiStyle.AlertAmber : new Color(1f, 0.45f, 0.42f);

                _expandedShell.UpdateState(
                    _expandedRect, _scale, activeTabIdx, tabLabels, tabDots,
                    summary, activeToast, stayLbl, stayHi, _devStoryMode, errText, errCol);
            }
            else
            {
                _expandedShell.Visible = false;
            }
        }

        if (_journalTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.JournalView)
                _journalTab.UpdateState(_expandedContentRect, _session, _scale);
            else
                _journalTab.Visible = false;
        }
        if (_crewTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.CrewView)
                _crewTab.UpdateState(_expandedContentRect, _session, now, _scale);
            else
                _crewTab.Visible = false;
        }
        if (_resourceTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.ResourceView)
                _resourceTab.UpdateState(_expandedContentRect, _session, _buffs, _barDisplay, _barPeak, now, _scale);
            else
                _resourceTab.Visible = false;
        }
        if (_codexTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.CodexView)
                _codexTab.UpdateState(_expandedContentRect, _session, now, _scale);
            else
                _codexTab.Visible = false;
        }
        bool showInteriorUi = showExpandedShell && _view == ActiveView.InteriorView;
        if (showInteriorUi)
            _interior.UpdateViewportRect(_expandedContentRect, _scale);
        if (_interiorPanel is not null)
        {
            if (showInteriorUi)
                _interiorPanel.UpdateState(_expandedContentRect, _interior, Sim, _buffs, now, _scale);
            else
                _interiorPanel.Visible = false;
        }
        if (_tunerCard is not null)
        {
            if (showInteriorUi && IsTunerCardVisible)
                _tunerCard.UpdateState(_interior.ViewportRect, EmotionTunerPanel.Evaluate(Story, Sim), now, _scale);
            else
                _tunerCard.Visible = false;
        }

        // UI-07: 공통 호버 툴팁 Control
        if (_tooltipPanel is not null)
        {
            if (canShowStandardLayer && _tooltip.IsVisible)
                _tooltipPanel.UpdateState(_tooltip, winVec, _scale);
            else
                _tooltipPanel.Visible = false;
        }

        // UI-04: 알림 배지 3종 + 토스트/오류 배너 + 외부 뷰 [◀ 패널] + [DEV] 버튼
        if (_hudOverlays is not null)
        {
            _hudOverlays.Visible = isStandardOrCutscene;
            if (isStandardOrCutscene)
            {
                bool isPureExterior = !_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior;
                ComputeStatusBanner(now, out string? bannerText, out Color bannerColor, out Rect2 bannerRect);
                _hudOverlays.UpdateState(
                    winVec,
                    _scale,
                    now,
                    _dialogueBadgeRect,
                    Story.PendingStoryDialogueCount,
                    ShouldShowDialogueBadge,
                    isPureExterior ? new Rect2() : _sceneBadgeRect,
                    isPureExterior ? 0 : PendingNotificationCutsceneCount(),
                    isPureExterior ? new Rect2() : _journalBadgeRect,
                    isPureExterior ? 0 : UnreadDialogueBadgeCount(),
                    _exteriorReturnBtnRect,
                    _exteriorReturnAlpha,
                    !_cutscene.IsActive && _view == ActiveView.ExteriorView,
                    isPureExterior,
                    _devBtnRect,
                    _simSpeedScale,
                    _devStoryMode,
                    isPureExterior ? null : bannerText,
                    bannerColor,
                    bannerRect);
            }
        }

        // UI-05: 스토리 대화 말풍선 (Collapsed/Medium/컷신 활성 시 Visible=false 보장)
        if (_bubblePanel is not null)
        {
            if (canShowStandardLayer && _bubble.IsVisible)
            {
                bool isPureExterior = _view == ActiveView.ExteriorView && _hideHudInExterior;
                bool panelCoversCenter = !isPureExterior && _state == DockState.Expanded && IsPanelExpandedView;
                _bubblePanel.UpdateState(
                    _bubble,
                    winVec,
                    _exterior.TrainBounds,
                    isPureExterior ? new Rect2() : _hudRect,
                    panelCoversCenter,
                    _scale,
                    _expandedRect);
            }
            else
            {
                _bubblePanel.Visible = false;
            }
        }

        // UI-06: 컷신 오버레이 카드 + 2D 무대 클릭 차단기
        if (_cutscenePanel is not null)
        {
            if (_cutscene.IsActive && isStandardOrCutscene)
                _cutscenePanel.UpdateState(_cutscene, winVec, _scale);
            else
                _cutscenePanel.Visible = false;
        }

        if (!canShowStandardLayer)
        {
            _offlineBadge?.HideReport();
            _soundPanel?.CloseImmediate();
            return;
        }

        if (_offlineBadge is not null)
        {
            bool hasReportableOffline = _view != ActiveView.ExteriorView
                && Sim.HasPendingOfflineRewards
                && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;

            if (!hasReportableOffline)
            {
                _offlineBadge.HideReport();
            }
            else
            {
                _offlineBadge.ApplyScale(_scale);
                _offlineBadge.ShowReport(Sim.PendingOfflineSeconds, Sim.PendingOfflineFuel, Sim.PendingOfflineGears, Sim.PendingOfflineCoins);

                Vector2 size = _offlineBadge.GetCombinedMinimumSize();
                float x = MathF.Max(Px(8), _winSize.X - size.X - Px(10));
                float y = Px(10);
                // 말풍선이 우측에 떠 있을 때 오프라인 배지와 겹치지 않도록 말풍선 왼쪽으로 밀어 배치한다(교차 검토 3-5).
                if (_bubblePanel is { Visible: true })
                {
                    Rect2 bRect = _bubblePanel.BubbleRect;
                    var candidate = new Rect2(x, y, size.X, size.Y);
                    if (candidate.Intersects(bRect))
                    {
                        float shiftedX = bRect.Position.X - size.X - Px(8);
                        if (shiftedX >= Px(8))
                            x = shiftedX;
                    }
                }
                _offlineBadge.Position = new Vector2(x, y);
            }
        }

        if (_soundPanel is { IsOpen: true })
        {
            bool compact = _state == DockState.Docked;
            _soundPanel.UpdateSlideAndLayout(dt, winVec, _scale, compact);
        }
    }

    private void ComputeStatusBanner(double now, out string? text, out Color color, out Rect2 rect)
    {
        text = null;
        color = UiStyle.BrassBright;
        rect = new Rect2();

        bool hasActiveToast = _statusToastText != null && now <= _statusToastUntil;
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
        else if (_saveReadOnlyReason != null)
        {
            text = $"⚠ {_saveReadOnlyReason}";
            color = UiStyle.AlertAmber;
        }
        else if (_listenerError != null)
        {
            text = $"키보드 감지 실패: {_listenerError}";
            color = new Color(1f, 0.4f, 0.4f);
        }

        if (text is null) return;

        var font = ArtAssets.LoadUiFont();
        if (_hudRect.Size.X > 1f)
        {
            int fs = Fs(FontDp - 1);
            float maxBannerW = Mathf.Max(Px(120), _winSize.X - Px(40));
            float textW = Mathf.Min(maxBannerW - Px(16), font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X);
            float bannerH = Px(22);
            float bannerW = textW + Px(18);
            // 720p 등 HUD 위 여백이 배너보다 좁으면 HUD 윗줄을 덮지 않도록 HUD 오른쪽 상단으로 옮긴다(교차 검토 3-6).
            if (_hudRect.Position.Y >= bannerH + Px(6))
            {
                rect = new Rect2(_hudRect.Position.X, _hudRect.Position.Y - bannerH - Px(4), bannerW, bannerH);
            }
            else
            {
                float rightX = _hudRect.End.X + Px(8);
                float availW = Mathf.Max(Px(80), _winSize.X - rightX - Px(8));
                rect = new Rect2(rightX, Px(6), Mathf.Min(bannerW, availW), bannerH);
            }
        }
        else if (_expandedRect.Size.X > 1f)
        {
            if (!hasActiveToast || (_expandedShell?.HeaderToastDrawn ?? false))
            {
                text = null;
                return;
            }
            float bannerH = Px(22);
            float bannerW = Mathf.Min(_expandedRect.Size.X - Px(24), Px(460));
            rect = new Rect2(_expandedRect.Position.X + Px(12), _expandedContentRect.Position.Y + Px(2), bannerW, bannerH);
        }
        else
        {
            text = null;
        }
    }

    private void OnCabinQueueProcessed(ZoneType zone, bool succeeded)
    {
        double now = _clock.Elapsed.TotalSeconds;
        string zoneName = TrainSkin.Active[zone].Name;
        if (succeeded)
        {
            int cabins = Sim.ZoneOf(zone).Cabins;
            ShowStatusToast($"★ {zoneName} 예약 선실 증설 완료 (선실 {cabins}개)", now, 5.0);
        }
        else
        {
            ShowStatusToast($"⚠ {zoneName} 예약 선실 증설 보류(자원 부족 — 정차 중 취소 가능)", now, 5.0);
        }
    }

    public override void _ExitTree()
    {
        if (_session is not null)
        {
            _session.OfflineSettled -= OnRuntimeOfflineSettled;
            _session.Simulation.CabinQueueProcessed -= OnCabinQueueProcessed;
            _session.Story.StateMutated -= OnStoryStateMutated;
        }
        if (_offlineBadge is not null)
            _offlineBadge.ClaimRequested -= OnOfflineBadgeClaimed;
        if (_soundPanel is not null)
        {
            _soundPanel.SettingsPreviewed -= OnSoundPanelPreviewed;
            _soundPanel.SettingsCommitted -= OnSoundPanelCommitted;
        }
        if (_mediumOverlay is not null)
        {
            _mediumOverlay.AlertBubblePressed -= OnMediumAlertBubblePressed;
            _mediumOverlay.ContextMenuRequested -= ShowMiniTabContextMenu;
            _mediumOverlay.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_compactHud is not null)
        {
            _compactHud.HandleLeftPressed -= OnCompactHandleLeft;
            _compactHud.HandleRightPressed -= OnCompactHandleRight;
            _compactHud.StayPressed -= OnCompactStayPressed;
            _compactHud.ExteriorPressed -= OnCompactExteriorPressed;
            _compactHud.ContextMenuRequested -= ShowViewContextMenu;
            _compactHud.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_hudOverlays is not null)
        {
            _hudOverlays.DialogueBadgePressed -= OnDialogueBadgePressed;
            _hudOverlays.SceneBadgePressed -= OnSceneBadgePressed;
            _hudOverlays.JournalBadgePressed -= OnJournalBadgePressed;
            _hudOverlays.ExteriorReturnPressed -= SwitchToLastPanelView;
            _hudOverlays.DevButtonPressed -= ShowDevMenu;
            _hudOverlays.ContextMenuRequested -= ShowViewContextMenu;
            _hudOverlays.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_bubblePanel is not null)
        {
            _bubblePanel.AdvanceRequested -= OnDialogueBubbleAdvance;
            _bubblePanel.ContextMenuRequested -= ShowViewContextMenu;
            _bubblePanel.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_cutscenePanel is not null)
        {
            _cutscenePanel.AdvanceRequested -= OnCutsceneAdvance;
            _cutscenePanel.SkipRequested -= OnCutsceneSkip;
            _cutscenePanel.LaterRequested -= OnCutsceneLater;
        }
        if (_expandedShell is not null)
        {
            _expandedShell.TabSelected -= OnExpandedTabSelected;
            _expandedShell.StayPressed -= OnCompactStayPressed;
            _expandedShell.ExteriorPressed -= OnExpandedExteriorPressed;
            _expandedShell.CloseLeftPressed -= SwitchToNormalBar;
            _expandedShell.ContextMenuRequested -= ShowViewContextMenu;
            _expandedShell.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_journalTab is not null)
        {
            _journalTab.CutsceneRequested -= OpenCutscene;
            _journalTab.ContextMenuRequested -= ShowViewContextMenu;
            _journalTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_crewTab is not null)
        {
            _crewTab.ContextMenuRequested -= ShowViewContextMenu;
            _crewTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_resourceTab is not null)
        {
            _resourceTab.ContextMenuRequested -= ShowViewContextMenu;
            _resourceTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_codexTab is not null)
        {
            _codexTab.ContextMenuRequested -= ShowViewContextMenu;
            _codexTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_interiorPanel is not null)
        {
            _interiorPanel.ContextMenuRequested -= ShowViewContextMenu;
            _interiorPanel.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_tunerCard is not null)
        {
            _tunerCard.TuneRequested -= OnTunerTuneRequested;
            _tunerCard.ViewSceneRequested -= OnTunerViewSceneRequested;
        }
        _sessionEndSaveSignal.Dispose();
        ArtAssets.ClearCache();
    }
}
