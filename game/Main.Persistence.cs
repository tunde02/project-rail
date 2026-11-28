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

        bool isCollapsedVisible = _state == DockState.Collapsed;
        bool isMediumVisible = !_cutscene.IsActive && _state == DockState.Medium;
        bool canShowStandardLayer = !_cutscene.IsActive && _state is not (DockState.Collapsed or DockState.Medium);
        _controlLayer.Visible = isCollapsedVisible || isMediumVisible || canShowStandardLayer;

        if (_miniTabPanel is not null)
        {
            _miniTabPanel.Visible = isCollapsedVisible;
            if (isCollapsedVisible)
            {
                bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
                int passiveCount = UnreadDialogueBadgeCount() + (hasOffline ? 1 : 0);
                _miniTabPanel.UpdateState(
                    new Vector2(_winSize.X, _winSize.Y),
                    _scale,
                    Sim,
                    _buffs,
                    _clock.Elapsed.TotalSeconds,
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
                    new Vector2(_winSize.X, _winSize.Y),
                    _scale,
                    Sim,
                    _buffs,
                    _clock.Elapsed.TotalSeconds,
                    _exterior.TrainBounds,
                    pendingDialogue,
                    urgentCount,
                    passiveCount);
            }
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
                _offlineBadge.Position = new Vector2(x, y);
            }
        }

        if (_soundPanel is { IsOpen: true })
        {
            bool compact = _state == DockState.Docked;
            _soundPanel.UpdateSlideAndLayout(dt, new Vector2(_winSize.X, _winSize.Y), _scale, compact);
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
        _sessionEndSaveSignal.Dispose();
        ArtAssets.ClearCache();
    }
}
