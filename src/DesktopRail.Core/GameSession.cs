using DesktopRail.Core.Codex;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core;

/// <summary>
/// Core 통합 세션 파사드(교차 검토 H-1, H2, M-2, M4, M-5, M-6 반영).
/// TrainSimulation + StoryEngine + OfflineSinceUtc + IsAway + IsDirty를 단일 경계로 묶어
/// Godot Main.cs·xUnit E2E·--dev-story가 이벤트 구독/재구독·저장 타이밍·오프라인 정산을 중복 구현하지 않게 한다.
/// </summary>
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

    /// <summary>
    /// 스냅샷에서 세션을 복원한다(M-2: OfflineSinceUtc가 null이었던 정상 주행 세이브는 IsInGarage=false로 복원).
    /// 앱 재실행 시 SavedAtUtc 기준 오프라인 정산까지 한 번에 수행하려면 LoadAndSettle을 사용한다.
    /// </summary>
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

    /// <summary>
    /// 앱 시작 표준 복원 경로(M-2): 스냅샷을 복원하고 OfflineSinceUtc ?? SavedAtUtc 기준으로 즉시 오프라인 정산한다.
    /// autoClaimIfBelowReportThreshold=true면 정산 시간이 OfflineReportMinSeconds(5분) 미만일 때 조용히 자동 수령한다(오너 결정 4).
    /// </summary>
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

    /// <summary>차고 진입·절전·종료 시 기록되는 단일 오프라인 기준 시각(정산 후 null, H2).</summary>
    public DateTimeOffset? OfflineSinceUtc { get; private set; }

    /// <summary>차고 정차(오프라인) 중 여부. true면 Advance()가 실시간 Tick을 건너뛴다.</summary>
    public bool IsInGarage => OfflineSinceUtc.HasValue;

    /// <summary>잠금 등 부재 모드 여부(Story.IsAway 위임, M4).</summary>
    public bool IsAway => Story.IsAway;

    /// <summary>
    /// 마지막 저장 이후 이벤트성 상태 변경 여부(Tick 뒤 프레임당 1회만 디스크 I/O 수행, M6).
    /// 연속 생산(금화·톱니·연료)만 흐른 구간은 dirty를 세우지 않으며 60초 주기 자동 저장이 담당한다.
    /// </summary>
    public bool IsDirty { get; private set; }

    public AudioSettingsSnapshot AudioSettings { get; set; }
    public UiSettingsSnapshot UiSettings { get; set; }
    public CompanionStateSnapshot CompanionSettings { get; private set; }
    public FocusTimer FocusTimer { get; }
    public DailyStatsTracker DailyStats { get; }
    public bool IsCompanionUnlocked => CompanionGate.IsUnlocked(Story);

    /// <summary>런타임 SettleOffline 직후 발행되는 이벤트(앱 시작 LoadAndSettle에서는 발행하지 않음, PHASE3D_TECH 4.5절).</summary>
    public event Action<OfflineSettlement>? OfflineSettled;

    /// <summary>정류장 도착 이벤트(StoryEngine.OnStationArrived 처리 뒤 발행, PHASE3D_TECH 6.1절).</summary>
    public event Action<StationArrivalEventArgs>? StationArrived;

    /// <summary>정상 출발 이벤트(DockedAtStation/StayingAtStation → Running, 연료 회복·개발 점프 제외).</summary>
    public event Action? TrainDeparted;

    /// <summary>연료 부족 정지 이벤트(StoryEngine.OnFuelStalled 처리 뒤 발행).</summary>
    public event Action<int>? FuelStalled;

    /// <summary>새 구간 개통 이벤트(StoryEngine.OnSectionAdvanced 처리 뒤 발행).</summary>
    public event Action<int>? SectionAdvanced;

    /// <summary>감정 조율 해금 성공 이벤트.</summary>
    public event Action<EmotionUnlockResult>? EmotionUnlocked;

    /// <summary>말풍선·컷신 대기열에 PlayAlertSound == true인 항목이 새로 들어갈 때 발행.</summary>
    public event Action<NarrativePresentation>? NarrativeAlert;

    /// <summary>UI 설정을 변경하고 자동 저장 dirty 플래그를 세운다(생성자 초기화와 구분, PHASE3D_TECH 4.1절).</summary>
    public void UpdateUiSettings(UiSettingsSnapshot settings)
    {
        UiSettings = settings ?? throw new ArgumentNullException(nameof(settings));
        MarkDirty();
    }

    /// <summary>오디오 설정을 변경하고 자동 저장 dirty 플래그를 세운다(PHASE3D_TECH 4.1절).</summary>
    public void UpdateAudioSettings(AudioSettingsSnapshot settings)
    {
        AudioSettings = settings ?? throw new ArgumentNullException(nameof(settings));
        MarkDirty();
    }

    /// <summary>
    /// 동반자 설정/진행을 변경하고 자동 저장 dirty 플래그를 세운다.
    /// 게임 시각·조율 기상 남은 시간(단위 ②)과 퀘스트 목록·스폰 쿨다운(단위 ③)은 실행 중 값이 기준이라,
    /// 넘어온 스냅샷이 오래된 값이어도 되돌리지 않는다.
    /// </summary>
    public void UpdateCompanionSettings(CompanionStateSnapshot settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        CompanionSettings = WithCompanionRuntimeState(SnapshotJson.SanitizeCompanion(settings));
        FocusTimer.ConfigurePresets(CompanionSettings.FocusWorkMinutes, CompanionSettings.FocusBreakMinutes);
        MarkDirty();
    }

    /// <summary>희귀 풍경 엽서를 수집 목록에 기록한다. 새로 수집되었으면 true를 반환한다.</summary>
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

    /// <summary>금화 전용으로 오르골 악보를 구매·해금한다(COMPANION_CONTENT_TECH.md 2.4절, 교차 검토 #3).</summary>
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

    /// <summary>재생할 오르골 악보를 선택한다. null이면 구간 기본 BGM으로 복귀한다.</summary>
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

    /// <summary>오늘·평생 물리 키 입력 카운트를 누적한다(문자 내용은 기록하지 않음, 평생 통계 단일 증가 지점 7.1절).</summary>
    public void RecordDailyKeystrokes(int count, DateTimeOffset utcNow)
    {
        if (count <= 0) return;
        DailyStats.RecordKeystrokes(count, utcNow);
        Lifetime.AddKeystrokes(count);
        RecordQuestKeystrokes(count);
        CheckMilestones(utcNow);
    }

    /// <summary>
    /// 포모도로 타이머를 벽시계(utcNow) 기준으로 갱신하고 완료 시 일일 통계·보상에 반영한다.
    /// activeWallDeltaSeconds는 배속 미적용 프레임 실경과(FrameStepOutcome.AppliedWallDeltaSeconds)로 95% 실경과 검증에 쓴다.
    /// 통계·보상은 시작할 때 고정한 세션 길이(SessionWorkMinutes)를 쓴다(도중 프리셋 변경 무시, 4절).
    /// </summary>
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

    /// <summary>세션 시작 시 오프닝 등 Startup 이벤트를 평가한다.</summary>
    public void Start() => Story.EvaluateStartup(Simulation);

    /// <summary>
    /// 부재 모드 전환(화면 잠금 시작/해제 등, M4). 열차는 잠금 중에도 정상 운행하고(PHASE3E_TECH 3.1절),
    /// 스토리 대화는 무음으로 대기열에 쌓였다가 복귀 뒤 확인받는다.
    /// </summary>
    public void SetAway(bool isAway) => Story.SetAway(isAway);

    /// <summary>정차·머무르기 중 즉시 출발한다.</summary>
    public void DepartNow() => Simulation.DepartNow();

    /// <summary>
    /// 말풍선을 끝까지 넘겨 스토리 대화를 확인한다. 사연 단계면 효과·완료가 이때 처리된다(PHASE3E_TECH 3.1a절).
    /// 게임은 확인 처리에 시뮬레이션이 필요하므로 StoryEngine 대신 이 메서드를 부른다.
    /// </summary>
    public bool AcknowledgeBubble(string entryId) => Story.AcknowledgeBubble(entryId, Simulation);

    /// <summary>일지에서 항목 하나를 읽는다. 대기 중인 스토리 대화면 확인 처리한다(3.1a절).</summary>
    public bool MarkJournalRead(string entryId) => Story.MarkJournalRead(entryId, Simulation);

    /// <summary>일지 '모두 읽음'. 대기 중인 스토리 대화를 모두 확인 처리한다(3.1a절).</summary>
    public void MarkAllJournalRead() => Story.MarkAllJournalRead(Simulation);

    /// <summary>컷신 시청/스킵 완료. 이벤트 확인 정차까지 기록한다(afterEventConfirmed).</summary>
    public bool CompleteCutscene(string eventId) => Story.CompleteCutscene(eventId, Simulation);

    /// <summary>
    /// 실시간 시뮬레이션 및 시간 기반 스토리 트리거를 진행한다. 차고 정차 중에는 건너뛴다.
    /// H-1: Simulation.StepElapsed가 1초 스텝마다 Story.EvaluateTick을 정차 판정 전에 호출하므로
    /// 큰 dt에서도 시간 이벤트와 정차 이벤트의 순서가 역전되지 않는다.
    /// </summary>
    public void Advance(double dtSeconds, double[] groupMultipliers)
    {
        if (IsInGarage) return;
        Simulation.Tick(dtSeconds, groupMultipliers);
        // 0초에 가까운 잔여/즉시 평가 보장
        Story.EvaluateTick(Simulation);
    }

    /// <summary>
    /// 차고 정차·절전·종료로 오프라인 상태에 진입한다(H2).
    /// 이미 OfflineSinceUtc가 설정되어 있으면 더 이른 최초 진입 시각을 보존한다.
    /// </summary>
    public void EnterOffline(DateTimeOffset utcNow)
    {
        // 예열 중 차고·절전·종료·앱 재시작 정산에 들어가면 비용을 낸 조율 기상을 즉시 발동 완료로 확정한다(2.3절 5항, #13).
        Simulation.FinalizePendingWeatherTunerForOffline();
        if (!OfflineSinceUtc.HasValue || utcNow < OfflineSinceUtc.Value)
        {
            OfflineSinceUtc = utcNow;
            MarkDirty();
        }
    }

    /// <summary>
    /// OfflineSinceUtc부터 utcNow까지의 경과 시간을 정산하고 OfflineSinceUtc를 null로 초기화한다(H2).
    /// M-5: 이전 오프라인 수령함이 아직 미수령 상태이면 새 양수 경과 정산 직전에 자동 수령해
    /// 누적 12시간 상한으로 새 정산이 0으로 잠기는 문제를 방지한다.
    /// </summary>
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

    /// <summary>수령함의 밤사이 정산 보상을 수령한다.</summary>
    public OfflineClaimResult ClaimOfflineRewards() => Simulation.ClaimOfflineRewards();

    /// <summary>
    /// 현재 구간의 감정을 조율·해금한다.
    /// 차고 정차(절전·종료 대기) 중에는 Advance처럼 진행을 멈추므로 조율도 막는다(교차 검토 M5).
    /// </summary>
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

    /// <summary>통합 세이브 스냅샷을 생성한다(차고 중이면 기존 OfflineSinceUtc 보존, H2).</summary>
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

    // PHASE3E_TECH 3.1절: 스토리 대화가 생겨도 정차를 늘리지 않는다. 열차는 늘 기본 정차 뒤 출발한다.
    // PHASE3D_TECH 6.1절: 바깥용 오디오/도메인 이벤트는 StoryEngine 처리 뒤에 발행한다(H-1 계약).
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
