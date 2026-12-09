using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

/// <summary>동반자 v2 단위 ①: 간이 메모 · 평생 통계 · 승차권 스탬프(COMPANION_V2_TECH 5.1·7.1·7.2절), 단위 ④: 첫 목격 관찰 기록(3.4절).</summary>
public sealed partial class GameSession
{
    /// <summary>평생 누적 통계(증가는 이 클래스의 진입점에서만).</summary>
    public LifetimeStatsTracker Lifetime { get; }

    /// <summary>승차권 스탬프 카탈로그(AttachMilestones 전에는 비어 있음).</summary>
    public MilestoneCatalog Milestones { get; private set; } = MilestoneCatalog.Empty;

    /// <summary>실행 중에 새로 받은 스탬프(복원 시 조용히 일괄 부여한 것은 발행하지 않음).</summary>
    public event Action<MilestoneDef>? MilestoneUnlocked;

    /// <summary>메모 목록이 바뀌었을 때(추가·완료·삭제·비우기).</summary>
    public event Action? TodosChanged;

    public IReadOnlyList<TodoItemSnapshot> TodoItems => CompanionSettings.TodoItems;

    public int UnseenMilestoneCount => CompanionSettings.UnseenMilestoneIds.Count;

    /// <summary>현재 평생 통계 스냅샷(정차·거리는 Simulation.TotalStops·TotalDistanceUnits에서 파생).</summary>
    public LifetimeStatsSnapshot LifetimeSnapshot => Lifetime.ToSnapshot(CompanionSettings.LifetimeStats);

    /// <summary>스탬프 조건 판정에 쓰는 현재 진행도(평생 누적 + 수집한 엽서 수).</summary>
    public MilestoneProgress MilestoneProgress => new(LifetimeSnapshot, CompanionSettings.DiscoveredPostcardIds.Count);

    /// <summary>
    /// 스탬프 카탈로그를 붙이고, 이미 조건을 채웠지만 아직 받지 않은 스탬프를 알림 없이 일괄 부여한다
    /// (v2→v3 첫 전환 또는 새 단위 개방 직후, 7.2절 "에피소드 알림 폭주 없이").
    /// </summary>
    public void AttachMilestones(MilestoneCatalog catalog, DateTimeOffset utcNow)
    {
        Milestones = catalog ?? MilestoneCatalog.Empty;
        GrantMilestones(utcNow, silent: true);
    }

    /// <summary>희귀 풍경 첫 목격 관찰 대화(AttachSightingScripts 전에는 비어 있음).</summary>
    public SightingScriptCatalog SightingScripts { get; private set; } = SightingScriptCatalog.Empty;

    public void AttachSightingScripts(SightingScriptCatalog catalog) =>
        SightingScripts = catalog ?? SightingScriptCatalog.Empty;

    public bool HasObservedSightingScript(string scriptId) =>
        CompanionSettings.ObservedSightingScriptIds.Contains(scriptId);

    /// <summary>관찰 대화를 본 것으로 기록한다. 처음 기록했으면 true.</summary>
    public bool MarkSightingScriptObserved(string scriptId)
    {
        if (string.IsNullOrWhiteSpace(scriptId) || HasObservedSightingScript(scriptId)) return false;
        CompanionSettings = CompanionSettings with
        {
            ObservedSightingScriptIds = new List<string>(CompanionSettings.ObservedSightingScriptIds) { scriptId },
        };
        MarkDirty();
        return true;
    }

    public TodoAddResult AddTodo(string? text, DateTimeOffset utcNow)
    {
        var result = TodoMemoStore.TryAdd(CompanionSettings.TodoItems, text, utcNow, out var next, out _);
        if (result == TodoAddResult.Added)
            ApplyTodos(next);
        return result;
    }

    /// <summary>메모 완료 상태를 바꾼다. 처음 완료일 때만 평생 통계와 스탬프를 올린다(WasEverCompleted, #18).</summary>
    public bool SetTodoCompleted(string id, bool completed, DateTimeOffset utcNow)
    {
        if (!TodoMemoStore.TrySetCompleted(CompanionSettings.TodoItems, id, completed, out var next, out bool first))
            return false;
        ApplyTodos(next);
        if (first)
        {
            Lifetime.AddTodoCompleted();
            CheckMilestones(utcNow);
        }
        return true;
    }

    public bool RemoveTodo(string id)
    {
        if (!TodoMemoStore.TryRemove(CompanionSettings.TodoItems, id, out var next)) return false;
        ApplyTodos(next);
        return true;
    }

    public bool ClearCompletedTodos()
    {
        if (!TodoMemoStore.TryClearCompleted(CompanionSettings.TodoItems, out var next)) return false;
        ApplyTodos(next);
        return true;
    }

    /// <summary>일지 스탬프 뷰를 열었을 때 미확인 표시를 지운다.</summary>
    public void MarkMilestonesSeen()
    {
        if (CompanionSettings.UnseenMilestoneIds.Count == 0) return;
        CompanionSettings = CompanionSettings with { UnseenMilestoneIds = new() };
        MarkDirty();
    }

    private void ApplyTodos(List<TodoItemSnapshot> next)
    {
        CompanionSettings = CompanionSettings with { TodoItems = next };
        MarkDirty();
        TodosChanged?.Invoke();
    }

    private void CheckMilestones(DateTimeOffset utcNow) => GrantMilestones(utcNow, silent: false);

    private void GrantMilestones(DateTimeOffset utcNow, bool silent)
    {
        if (Milestones.Entries.Count == 0) return;
        var progress = MilestoneProgress;
        var newly = Milestones.FindNewlySatisfied(progress, CompanionSettings.UnlockedMilestones);
        if (newly.Count == 0) return;

        string date = DailyStatsTracker.FormatDateKey(utcNow);
        var unlocked = new Dictionary<string, string>(CompanionSettings.UnlockedMilestones, StringComparer.Ordinal);
        var unseen = new List<string>(CompanionSettings.UnseenMilestoneIds);
        foreach (var m in newly)
        {
            unlocked[m.Id] = date;
            if (!silent && !unseen.Contains(m.Id)) unseen.Add(m.Id);
        }
        CompanionSettings = CompanionSettings with { UnlockedMilestones = unlocked, UnseenMilestoneIds = unseen };
        MarkDirty();

        if (!silent)
        {
            foreach (var m in newly)
                MilestoneUnlocked?.Invoke(m);
        }
    }
}
