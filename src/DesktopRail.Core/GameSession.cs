using DesktopRail.Core.Codex;
using DesktopRail.Core.Story;

namespace DesktopRail.Core;

/// <summary>
/// Core 통합 세션 파사드(교차 검토 H-1, H2, M-2, M4, M-5, M-6 반영).
/// TrainSimulation + StoryEngine + OfflineSinceUtc + IsAway + IsDirty를 단일 경계로 묶어
/// Godot Main.cs·xUnit E2E·--dev-story가 이벤트 구독/재구독·저장 타이밍·오프라인 정산을 중복 구현하지 않게 한다.
/// </summary>
public sealed class GameSession
{
    private bool _autoHoldOnEventStation;
    private IReadOnlyList<string>? _deferredRestoreHoldIds;

    public GameSession(
        TrainSimulation simulation,
        StoryEngine story,
        DateTimeOffset? offlineSinceUtc = null,
        AudioSettingsSnapshot? audioSettings = null,
        UiSettingsSnapshot? uiSettings = null,
        CodexCatalog? codex = null,
        bool autoHoldOnEventStation = false)
    {
        Simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
        Story = story ?? throw new ArgumentNullException(nameof(story));
        Codex = codex ?? CodexCatalog.Empty;
        OfflineSinceUtc = offlineSinceUtc;
        AudioSettings = audioSettings ?? new AudioSettingsSnapshot();
        UiSettings = uiSettings ?? new UiSettingsSnapshot();
        _autoHoldOnEventStation = autoHoldOnEventStation;

        Simulation.StepElapsed += OnStepElapsed;
        Simulation.StationArrived += OnStationArrived;
        Simulation.FuelStalled += OnFuelStalled;
        Simulation.SectionAdvanced += OnSectionAdvanced;
        Simulation.StateMutated += MarkDirty;
        Story.StateMutated += MarkDirty;
        Story.StationHoldEntriesCleared += OnStationHoldEntriesCleared;
    }

    public static GameSession CreateNew(
        IReadOnlyList<StoryChapterData> chapters,
        CodexCatalog? codex = null,
        bool autoHoldOnEventStation = false)
    {
        var sim = new TrainSimulation();
        var story = new StoryEngine(chapters);
        return new GameSession(sim, story, codex: codex, autoHoldOnEventStation: autoHoldOnEventStation);
    }

    public static GameSession CreateNew(
        StoryChapterData chapter,
        CodexCatalog? codex = null,
        bool autoHoldOnEventStation = false) =>
        CreateNew(new[] { chapter }, codex, autoHoldOnEventStation);

    /// <summary>
    /// 스냅샷에서 세션을 복원한다(M-2: OfflineSinceUtc가 null이었던 정상 주행 세이브는 IsInGarage=false로 복원).
    /// H2·H3: DockedAtStation && AutoHoldOnEventStation && 미확인 일지 존재 시에만 이벤트 정차 연장을 재수화한다.
    /// 앱 재실행 시 SavedAtUtc 기준 오프라인 정산까지 한 번에 수행하려면 LoadAndSettle을 사용한다.
    /// </summary>
    public static GameSession FromSnapshot(
        SaveGameSnapshot snapshot,
        IReadOnlyList<StoryChapterData> chapters,
        CodexCatalog? codex = null,
        bool autoHoldOnEventStation = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sim = TrainSimulation.FromSnapshot(snapshot.Train ?? new TrainStateSnapshot());
        var story = new StoryEngine(chapters);
        var storySnap = snapshot.Story ?? new StoryStateSnapshot();
        story.RestoreSnapshot(storySnap, sim);

        var session = new GameSession(
            sim,
            story,
            snapshot.OfflineSinceUtc,
            snapshot.Audio,
            snapshot.Ui,
            codex,
            autoHoldOnEventStation: false);

        if (storySnap.PendingStationHoldEntryIds is { Count: > 0 } pendingIds)
            session._deferredRestoreHoldIds = pendingIds.ToList();

        if (autoHoldOnEventStation)
            session.AutoHoldOnEventStation = true;

        return session;
    }

    /// <summary>
    /// 앱 시작 표준 복원 경로(M-2): 스냅샷을 복원하고 OfflineSinceUtc ?? SavedAtUtc 기준으로 즉시 오프라인 정산한다.
    /// autoClaimIfBelowReportThreshold=true면 정산 시간이 OfflineReportMinSeconds(5분) 미만일 때 조용히 자동 수령한다(오너 결정 4).
    /// L-5 → 15.3절(오너 지적으로 수정): 실행 중 EnterOffline()도 홀드를 풀지 않으며, 앱 종료 후 복원도
    /// 오프라인 정산이 DockedAtStation 위치를 이동시키지 않으므로 H2/H3 조건부 재수화로 같은 역 대기를 이어 간다.
    /// 반환 정산에는 대기 역 이름·대화 ID(StoryHoldStationName/StoryHoldEntryIds)가 실린다.
    /// </summary>
    public static (GameSession Session, OfflineSettlement Settlement) LoadAndSettle(
        SaveGameSnapshot snapshot,
        IReadOnlyList<StoryChapterData> chapters,
        DateTimeOffset utcNow,
        bool autoClaimIfBelowReportThreshold = true,
        CodexCatalog? codex = null,
        bool autoHoldOnEventStation = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var session = FromSnapshot(snapshot, chapters, codex, autoHoldOnEventStation: false);
        session.EnterOffline(snapshot.OfflineSinceUtc ?? snapshot.SavedAtUtc);
        var settlement = session.SettleOffline(utcNow, autoClaim: false);

        if (autoClaimIfBelowReportThreshold
            && session.Simulation.HasPendingOfflineRewards
            && settlement.AppliedSeconds < EconomyRules.OfflineReportMinSeconds)
        {
            session.ClaimOfflineRewards();
        }

        if (autoHoldOnEventStation)
            session.AutoHoldOnEventStation = true;

        // 15.3절: 재수화가 실제로 일어나지 않았으면(이미 읽음·주행 중 등) 대기 정보를 지운다
        if (settlement.IsHeldForStoryDialogue && !session.Simulation.IsEventHoldActive)
            settlement = settlement with { StoryHoldStationName = null, StoryHoldEntryIds = null };

        return (session, settlement);
    }

    public TrainSimulation Simulation { get; }
    public StoryEngine Story { get; }
    public CodexCatalog Codex { get; }

    /// <summary>
    /// 이벤트 역 도착 시 대화 소비 완료까지 정차를 자동 연장할지 여부(기본 false: 헤드리스/배치 테스트 호환, UI에서 true 설정).
    /// 스냅샷 복원 직후 true로 전환하면 DockedAtStation + 미확인 일지 조건을 충족할 때 1회 재수화를 수행한다(H2·H3).
    /// </summary>
    public bool AutoHoldOnEventStation
    {
        get => _autoHoldOnEventStation;
        set
        {
            _autoHoldOnEventStation = value;
            if (value && _deferredRestoreHoldIds is not null)
                TryRehydratePendingStationHold();
        }
    }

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

    /// <summary>세션 시작 시 오프닝 등 Startup 이벤트를 평가한다.</summary>
    public void Start() => Story.EvaluateStartup(Simulation);

    /// <summary>
    /// 부재 모드 전환(화면 잠금 시작/해제 등, M4).
    /// 15.3절(오너 지적으로 수정): 부재 진입은 이벤트 정차 연장을 풀지 않는다. 스토리 대화는 사용자가 직접 확인할 때까지 그 역에서 기다린다.
    /// </summary>
    public void SetAway(bool isAway) => Story.SetAway(isAway);

    /// <summary>정차·머무르기·이벤트 홀드 중 스토리 추적과 시뮬레이션 정차를 원자적으로 정리하고 즉시 출발한다(M4).</summary>
    public void DepartNow()
    {
        _deferredRestoreHoldIds = null;
        Story.ClearStationHoldEntries();
        Simulation.DepartNow();
    }

    /// <summary>
    /// 실시간 시뮬레이션 및 시간 기반 스토리 트리거를 진행한다. 차고 정차 중에는 건너뛴다.
    /// H-1: Simulation.StepElapsed가 1초 스텝마다 Story.EvaluateTick을 정차 판정 전에 호출하므로
    /// 큰 dt에서도 시간 이벤트와 정차 이벤트의 순서가 역전되지 않는다.
    /// </summary>
    public void Advance(double dtSeconds, double[] groupMultipliers)
    {
        if (IsInGarage) return;
        _deferredRestoreHoldIds = null;
        Simulation.Tick(dtSeconds, groupMultipliers);
        // 0초에 가까운 잔여/즉시 평가 보장
        Story.EvaluateTick(Simulation);
    }

    /// <summary>
    /// 차고 정차·절전·종료로 오프라인 상태에 진입한다(H2).
    /// 이미 OfflineSinceUtc가 설정되어 있으면 더 이른 최초 진입 시각을 보존한다.
    /// 15.3절(오너 지적으로 수정): 활성 이벤트 정차 연장은 풀지 않는다. 차고 정차는 열차를 움직이지 않으므로 복귀 뒤에도 같은 역에서 대화 확인을 기다린다.
    /// </summary>
    public void EnterOffline(DateTimeOffset utcNow)
    {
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
    public OfflineSettlement SettleOffline(DateTimeOffset utcNow, bool autoClaim = false)
    {
        if (OfflineSinceUtc is not { } since)
            return new OfflineSettlement(0.0, 0.0, 0.0, 0.0, false);

        double elapsed = (utcNow - since).TotalSeconds;
        OfflineSinceUtc = null;

        if (elapsed > 0.0 && Simulation.HasPendingOfflineRewards)
            Simulation.ClaimOfflineRewards();

        var result = WithStoryHoldInfo(Simulation.ApplyOffline(elapsed, autoClaim));
        MarkDirty();
        return result;
    }

    /// <summary>
    /// 15.3절: 오프라인 정산 보고에 "스토리 대화 때문에 OO역에서 대기 중"을 남긴다(UI 표시는 Phase 3D).
    /// 차고 정차 동안 열차는 원래 움직이지 않으므로 주행 거리는 늘지 않고, 연료·톱니 생산은 기존 오프라인 규칙을 따른다.
    /// </summary>
    private OfflineSettlement WithStoryHoldInfo(OfflineSettlement settlement)
    {
        IReadOnlyList<string>? ids = Simulation.IsEventHoldActive && Story.HasActiveStationHoldEntries
            ? Story.PendingStationHoldEntryIds.OrderBy(x => x, StringComparer.Ordinal).ToList()
            : _deferredRestoreHoldIds;
        bool docked = Simulation.MotionState == TrainMotionState.DockedAtStation;
        if (ids is not { Count: > 0 } || !docked)
            return settlement;
        return settlement with
        {
            StoryHoldStationName = Simulation.CurrentStationName,
            StoryHoldEntryIds = ids,
        };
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
        return Story.TryUnlockEmotion(emo.Id, Simulation);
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
    };

    public void ClearDirty() => IsDirty = false;

    private void TryRehydratePendingStationHold()
    {
        var pending = _deferredRestoreHoldIds;
        _deferredRestoreHoldIds = null;
        if (pending is null || pending.Count == 0) return;

        // H2·H3: DockedAtStation && AutoHoldOnEventStation && 미확인 일지 1건 이상일 때만 재수화(부재 여부와 무관, 15.3절)
        if (!_autoHoldOnEventStation || Simulation.MotionState != TrainMotionState.DockedAtStation)
            return;

        int rehydrated = Story.RehydrateStationHoldFromJournal(pending);
        if (rehydrated > 0)
            Simulation.EnterEventHold();
    }

    private void OnStepElapsed(double _) =>
        Story.EvaluateTick(Simulation);

    private void OnStationArrived(StationArrivalEventArgs arrival)
    {
        var result = Story.OnStationArrived(Simulation, arrival);
        // 15.3절(오너 지적으로 수정): 잠금(부재) 중 도착이나 큰 dt 한 번에도 스토리 대화 역에서 멈춘다.
        // 남은 시간은 DockedAtStation으로 흘러 주행 거리는 늘지 않고, 정차 중 생산은 기존 규칙대로 계속된다.
        if (_autoHoldOnEventStation && result.HasBlockingDialogue)
        {
            Simulation.EnterEventHold();
            Story.TrackStationHoldEntries(result.BlockingEntryIds);
        }
    }

    private void OnStationHoldEntriesCleared() =>
        Simulation.ReleaseEventHold();

    private void OnFuelStalled(int stallCount) =>
        Story.OnFuelStalled(Simulation, stallCount);

    private void OnSectionAdvanced(int newSection)
    {
        _deferredRestoreHoldIds = null;
        Story.ClearStationHoldEntries();
        Story.OnSectionAdvanced(Simulation, newSection);
    }

    private void MarkDirty() => IsDirty = true;
}
