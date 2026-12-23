using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

public sealed partial class GameSession
{
     public LifetimeStatsTracker Lifetime { get; }

     public MilestoneCatalog Milestones { get; private set; } = MilestoneCatalog.Empty;

     public event Action<MilestoneDef>? MilestoneUnlocked;

     public event Action? TodosChanged;

    public IReadOnlyList<TodoItemSnapshot> TodoItems => CompanionSettings.TodoItems;

    public int UnseenMilestoneCount => CompanionSettings.UnseenMilestoneIds.Count;

     public LifetimeStatsSnapshot LifetimeSnapshot => Lifetime.ToSnapshot(CompanionSettings.LifetimeStats);

     public MilestoneProgress MilestoneProgress => new(LifetimeSnapshot, CompanionSettings.DiscoveredPostcardIds.Count);

        public void AttachMilestones(MilestoneCatalog catalog, DateTimeOffset utcNow)
    {
        Milestones = catalog ?? MilestoneCatalog.Empty;
        GrantMilestones(utcNow, silent: true);
    }

     public SightingScriptCatalog SightingScripts { get; private set; } = SightingScriptCatalog.Empty;

    public void AttachSightingScripts(SightingScriptCatalog catalog) =>
        SightingScripts = catalog ?? SightingScriptCatalog.Empty;

    public bool HasObservedSightingScript(string scriptId) =>
        CompanionSettings.ObservedSightingScriptIds.Contains(scriptId);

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
