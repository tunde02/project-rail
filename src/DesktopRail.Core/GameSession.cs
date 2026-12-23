using DesktopRail.Core.Codex;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core;

public sealed partial class GameSession
{
    public GameSession(
        TrainSimulation simulation,
        StoryEngine story,
        DateTimeOffset? offlineSinceUtc = null,
        AudioSettingsSnapshot? audioSettings = null,
        UiSettingsSnapshot? uiSettings = null,
        CodexCatalog? codex = null,
        CompanionStateSnapshot? companion = null,
        DateTimeOffset? initialUtcNow = null)
    {
        Simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
        Story = story ?? throw new ArgumentNullException(nameof(story));
        Codex = codex ?? CodexCatalog.Empty;
        OfflineSinceUtc = offlineSinceUtc;
        AudioSettings = audioSettings ?? new AudioSettingsSnapshot();
        UiSettings = uiSettings ?? new UiSettingsSnapshot();
        CompanionSettings = SnapshotJson.SanitizeCompanion(companion);

        var nowUtc = initialUtcNow ?? DateTimeOffset.UtcNow;
        FocusTimer = new FocusTimer();
        FocusTimer.ConfigurePresets(CompanionSettings.FocusWorkMinutes, CompanionSettings.FocusBreakMinutes);
        DailyStats = new DailyStatsTracker(nowUtc);
        DailyStats.Restore(CompanionSettings.DailyStats, nowUtc);
        Lifetime = new LifetimeStatsTracker();
        Lifetime.Restore(CompanionSettings.LifetimeStats);
        InitCompanionRuntimeState();

        Simulation.StationNameResolver = Story.ResolveChapterStationName;
        Simulation.StartStationNameResolver = Story.ResolveChapterStartStationName;

        Simulation.StepElapsed += OnStepElapsed;
        Simulation.StationArrived += OnStationArrived;
        Simulation.TrainDeparted += OnTrainDeparted;
        Simulation.FuelStalled += OnFuelStalled;
        Simulation.SectionAdvanced += OnSectionAdvanced;
        Simulation.StateMutated += MarkDirty;
        Story.StateMutated += MarkDirty;
        Story.NarrativeAlertRaised += OnNarrativeAlertRaised;
    }

    public static GameSession CreateNew(
        IReadOnlyList<StoryChapterData> chapters,
        CodexCatalog? codex = null)
    {
        var sim = new TrainSimulation();
        var story = new StoryEngine(chapters);
        return new GameSession(sim, story, codex: codex);
    }

    public static GameSession CreateNew(
        StoryChapterData chapter,
        CodexCatalog? codex = null) =>
        CreateNew(new[] { chapter }, codex);

        public static GameSession FromSnapshot(
        SaveGameSnapshot snapshot,
        IReadOnlyList<StoryChapterData> chapters,
        CodexCatalog? codex = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sim = TrainSimulation.FromSnapshot(snapshot.Train ?? new TrainStateSnapshot());
        var story = new StoryEngine(chapters);
        story.RestoreSnapshot(snapshot.Story ?? new StoryStateSnapshot(), sim);

        return new GameSession(
            sim,
            story,
            snapshot.OfflineSinceUtc,
            snapshot.Audio,
            snapshot.Ui,
            codex,
            snapshot.Companion);
    }

        public static (GameSession Session, OfflineSettlement Settlement) LoadAndSettle(
        SaveGameSnapshot snapshot,
        IReadOnlyList<StoryChapterData> chapters,
        DateTimeOffset utcNow,
        bool autoClaimIfBelowReportThreshold = true,
        CodexCatalog? codex = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var session = FromSnapshot(snapshot, chapters, codex);
        session.DailyStats.Restore(snapshot.Companion?.DailyStats, utcNow);
        session.EnterOffline(snapshot.OfflineSinceUtc ?? snapshot.SavedAtUtc);
        var settlement = session.SettleOfflineInternal(utcNow, autoClaim: false, raiseEvent: false);

        if (autoClaimIfBelowReportThreshold
            && session.Simulation.HasPendingOfflineRewards
            && settlement.AppliedSeconds < EconomyRules.OfflineReportMinSeconds)
        {
            session.ClaimOfflineRewards();
        }

        if (settlement.AppliedSeconds <= 0.0)
            session.ClearDirty();

        return (session, settlement);
    }

    public TrainSimulation Simulation { get; }
    public StoryEngine Story { get; }
    public CodexCatalog Codex { get; }

     public DateTimeOffset? OfflineSinceUtc { get; private set; }

     public bool IsInGarage => OfflineSinceUtc.HasValue;

     public bool IsAway => Story.IsAway;

        public bool IsDirty { get; private set; }

    public AudioSettingsSnapshot AudioSettings { get; set; }
    public UiSettingsSnapshot UiSettings { get; set; }
    public CompanionStateSnapshot CompanionSettings { get; private set; }
    public FocusTimer FocusTimer { get; }
    public DailyStatsTracker DailyStats { get; }
    public bool IsCompanionUnlocked => CompanionGate.IsUnlocked(Story);

     public event Action<OfflineSettlement>? OfflineSettled;

     public event Action<StationArrivalEventArgs>? StationArrived;

     public event Action? TrainDeparted;

     public event Action<int>? FuelStalled;

     public event Action<int>? SectionAdvanced;

     public event Action<EmotionUnlockResult>? EmotionUnlocked;

     public event Action<NarrativePresentation>? NarrativeAlert;

     public void UpdateUiSettings(UiSettingsSnapshot settings)
    {
        UiSettings = settings ?? throw new ArgumentNullException(nameof(settings));
        MarkDirty();
    }

     public void UpdateAudioSettings(AudioSettingsSnapshot settings)
    {
        AudioSettings = settings ?? throw new ArgumentNullException(nameof(settings));
        MarkDirty();
    }

         public void UpdateCompanionSettings(CompanionStateSnapshot settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        CompanionSettings = WithCompanionRuntimeState(SnapshotJson.SanitizeCompanion(settings));
        FocusTimer.ConfigurePresets(CompanionSettings.FocusWorkMinutes, CompanionSettings.FocusBreakMinutes);
        MarkDirty();
    }

     public bool DiscoverPostcard(string postcardId)
    {
        if (PostcardCatalog.FindById(postcardId) is null)
            return false;
        if (CompanionSettings.DiscoveredPostcardIds.Contains(postcardId))
            return false;

        var next = new List<string>(CompanionSettings.DiscoveredPostcardIds) { postcardId };
        CompanionSettings = CompanionSettings with { DiscoveredPostcardIds = next };
        CheckMilestones(DateTimeOffset.UtcNow);
        MarkDirty();
        return true;
    }

     public bool TryPurchaseMusicTrack(string trackId, out string? failReason)
    {
        failReason = null;
        if (!IsCompanionUnlocked)
        {
            failReason = "첫 감정 「기쁨」 해금 후에 오르골 악보를 구매할 수 있습니다.";
            return false;
        }
        var track = MusicBoxCatalog.FindById(trackId);
        if (track is null)
        {
            failReason = "알 수 없는 악보입니다.";
            return false;
        }
        if (CompanionSettings.UnlockedTrackIds.Contains(track.Id))
        {
            failReason = "이미 보유한 악보입니다.";
            return false;
        }
        if (!Simulation.TrySpendCoins(track.CoinCost))
        {
            failReason = $"금화가 부족합니다 (필요 {track.CoinCost:N0} 금화).";
            return false;
        }

        var nextUnlocked = new List<string>(CompanionSettings.UnlockedTrackIds) { track.Id };
        CompanionSettings = CompanionSettings with
        {
            UnlockedTrackIds = nextUnlocked,
            SelectedTrackId = track.Id,
        };
        MarkDirty();
        return true;
    }

     public bool SelectMusicTrack(string? trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId))
        {
            if (CompanionSettings.SelectedTrackId is null) return true;
            CompanionSettings = CompanionSettings with { SelectedTrackId = null };
            MarkDirty();
            return true;
        }

        if (!IsCompanionUnlocked) return false;
        if (!CompanionSettings.UnlockedTrackIds.Contains(trackId)) return false;
        if (string.Equals(CompanionSettings.SelectedTrackId, trackId, StringComparison.Ordinal)) return true;

        CompanionSettings = CompanionSettings with { SelectedTrackId = trackId };
        MarkDirty();
        return true;
    }

     public void RecordDailyKeystrokes(int count, DateTimeOffset utcNow)
    {
        if (count <= 0) return;
        DailyStats.RecordKeystrokes(count, utcNow);
        Lifetime.AddKeystrokes(count);
        RecordQuestKeystrokes(count);
        CheckMilestones(utcNow);
    }

         public FocusTimerEvent UpdateFocusTimer(DateTimeOffset utcNow, double activeWallDeltaSeconds = 0.0)
    {
        DailyStats.EnsureCurrentDate(utcNow);
        var ev = FocusTimer.Update(utcNow, IsAway || IsInGarage, activeWallDeltaSeconds);
        if (ev == FocusTimerEvent.FocusCompleted)
        {
            int minutes = FocusTimer.SessionWorkMinutes;
            DailyStats.RecordFocusCompleted(minutes, utcNow);
            Lifetime.AddFocusSession(minutes);
            LastFocusReward = GrantFocusReward();
            RecordQuestFocusCompleted(LastFocusReward);
            CheckMilestones(utcNow);
            MarkDirty();
        }
        return ev;
    }

     public void Start() => Story.EvaluateStartup(Simulation);

        public void SetAway(bool isAway) => Story.SetAway(isAway);

     public void DepartNow() => Simulation.DepartNow();

        public bool AcknowledgeBubble(string entryId) => Story.AcknowledgeBubble(entryId, Simulation);

     public bool MarkJournalRead(string entryId) => Story.MarkJournalRead(entryId, Simulation);

     public void MarkAllJournalRead() => Story.MarkAllJournalRead(Simulation);

     public bool CompleteCutscene(string eventId) => Story.CompleteCutscene(eventId, Simulation);

         public void Advance(double dtSeconds, double[] groupMultipliers)
    {
        if (IsInGarage) return;
        Simulation.Tick(dtSeconds, groupMultipliers);
             Story.EvaluateTick(Simulation);
    }

        public void EnterOffline(DateTimeOffset utcNow)
    {
             Simulation.FinalizePendingWeatherTunerForOffline();
        if (!OfflineSinceUtc.HasValue || utcNow < OfflineSinceUtc.Value)
        {
            OfflineSinceUtc = utcNow;
            MarkDirty();
        }
    }

         public OfflineSettlement SettleOffline(DateTimeOffset utcNow, bool autoClaim = false) =>
        SettleOfflineInternal(utcNow, autoClaim, raiseEvent: true);

    private OfflineSettlement SettleOfflineInternal(DateTimeOffset utcNow, bool autoClaim, bool raiseEvent)
    {
        if (OfflineSinceUtc is not { } since)
            return new OfflineSettlement(0.0, 0.0, 0.0, 0.0, false);

        double elapsed = (utcNow - since).TotalSeconds;
        OfflineSinceUtc = null;

        if (elapsed > 0.0 && Simulation.HasPendingOfflineRewards)
            Simulation.ClaimOfflineRewards();

        var result = Simulation.ApplyOffline(elapsed, autoClaim);
        MarkDirty();
        if (raiseEvent)
            OfflineSettled?.Invoke(result);
        return result;
    }

     public OfflineClaimResult ClaimOfflineRewards() => Simulation.ClaimOfflineRewards();

        public EmotionUnlockResult TryUnlockCurrentEmotion()
    {
        if (IsInGarage)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.InGarage, null, false);
        var ch = Story.GetChapterForSection(Simulation.Section);
        if (ch?.Emotion is not { } emo)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.UnknownEmotion, null, false);
        var result = Story.TryUnlockEmotion(emo.Id, Simulation);
        if (result.Succeeded)
            EmotionUnlocked?.Invoke(result);
        return result;
    }

     public SaveGameSnapshot CaptureSnapshot(DateTimeOffset utcNow) => new()
    {
        SchemaVersion = SaveGameSnapshot.CurrentSchemaVersion,
        SavedAtUtc = utcNow,
        OfflineSinceUtc = OfflineSinceUtc,
        Train = Simulation.CaptureSnapshot(),
        Story = Story.CaptureSnapshot(),
        Audio = AudioSettings,
        Ui = UiSettings,
        Companion = WithCompanionRuntimeState(CompanionSettings) with
        {
            FocusWorkMinutes = FocusTimer.WorkMinutes,
            FocusBreakMinutes = FocusTimer.BreakMinutes,
            DailyStats = DailyStats.ToSnapshot(utcNow),
            LifetimeStats = Lifetime.ToSnapshot(CompanionSettings.LifetimeStats),
        },
    };

    public void ClearDirty() => IsDirty = false;

    private void OnStepElapsed(double _) =>
        Story.EvaluateTick(Simulation);

      private void OnStationArrived(StationArrivalEventArgs arrival)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        DailyStats.RecordStationStop(nowUtc);
        DailyStats.RecordDistance(Simulation.CurrentLegDistance, nowUtc);
        Story.OnStationArrived(Simulation, arrival);
        TrySpawnQuestOnStation();
        StationArrived?.Invoke(arrival);
    }

    private void OnTrainDeparted() =>
        TrainDeparted?.Invoke();

    private void OnFuelStalled(int stallCount)
    {
        Story.OnFuelStalled(Simulation, stallCount);
        FuelStalled?.Invoke(stallCount);
    }

    private void OnSectionAdvanced(int newSection)
    {
        Story.OnSectionAdvanced(Simulation, newSection);
        SectionAdvanced?.Invoke(newSection);
    }

    private void OnNarrativeAlertRaised(NarrativePresentation presentation) =>
        NarrativeAlert?.Invoke(presentation);

    private void MarkDirty() => IsDirty = true;
}
