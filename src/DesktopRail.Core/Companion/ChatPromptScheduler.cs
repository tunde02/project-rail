using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

public sealed record ChatPromptResolution(GirlChatEntry Entry, TodoItemSnapshot? Task);

public sealed class ChatPromptScheduler
{
    public const double MinIntervalSeconds = 15 * 60.0;
    public const double MaxIntervalSeconds = 30 * 60.0;

    private readonly Random _rng;
    private double _cooldownSec;

    public ChatPromptScheduler(Random? rng = null)
    {
        _rng = rng ?? new Random();
        _cooldownSec = RollInterval();
    }

    public string? PendingEntryId { get; private set; }
    public string? BoundTaskId { get; private set; }
    public bool HasPending => PendingEntryId is not null;
    public double CooldownSeconds => _cooldownSec;

     public bool Update(double dtSeconds, bool paused, GirlChatCatalog catalog, GirlChatContext ctx, IReadOnlyList<TodoItemSnapshot> todos) =>
        Update(dtSeconds, paused, catalog, () => ctx, todos);

     public bool Update(double dtSeconds, bool paused, GirlChatCatalog catalog, Func<GirlChatContext> ctxFactory, IReadOnlyList<TodoItemSnapshot> todos)
    {
        if (HasPending || paused || dtSeconds <= 0.0) return false;
        _cooldownSec -= dtSeconds;
        if (_cooldownSec > 0.0) return false;
        _cooldownSec = RollInterval();
        return Arm(catalog, ctxFactory(), todos);
    }

     public bool Arm(GirlChatCatalog catalog, GirlChatContext ctx, IReadOnlyList<TodoItemSnapshot> todos, string? preferEntryId = null)
    {
        var firstTodo = TodoMemoStore.FirstIncomplete(todos);
        var candidates = catalog.GetPromptCandidates(ctx, firstTodo is not null);
        if (candidates.Count == 0) return false;

        GirlChatEntry chosen = candidates.FirstOrDefault(e => e.Id == preferEntryId)
            ?? PickWeighted(candidates);
        PendingEntryId = chosen.Id;
        BoundTaskId = chosen.RequiresTodoTask ? firstTodo?.Id : null;
        return true;
    }

         public ChatPromptResolution? Consume(GirlChatCatalog catalog, GirlChatContext ctx, IReadOnlyList<TodoItemSnapshot> todos)
    {
        if (!HasPending) return null;
        string entryId = PendingEntryId!;
        string? boundId = BoundTaskId;
        PendingEntryId = null;
        BoundTaskId = null;
        _cooldownSec = RollInterval();

        var entry = catalog.FindById(entryId);
        if (entry is null) return null;
        if (!entry.RequiresTodoTask) return new ChatPromptResolution(entry, null);

        var task = TodoMemoStore.FindIncomplete(todos, boundId) ?? TodoMemoStore.FirstIncomplete(todos);
        if (task is not null) return new ChatPromptResolution(entry, task);

        var fallback = catalog.GetPromptCandidates(ctx, hasIncompleteTodo: false);
        return fallback.Count == 0 ? null : new ChatPromptResolution(PickWeighted(fallback), null);
    }

    public void Clear()
    {
        PendingEntryId = null;
        BoundTaskId = null;
    }

    private GirlChatEntry PickWeighted(List<GirlChatEntry> pool)
    {
        int total = pool.Sum(GirlChatCatalog.EffectiveWeight);
        int roll = _rng.Next(Math.Max(1, total));
        int acc = 0;
        foreach (var e in pool)
        {
            acc += GirlChatCatalog.EffectiveWeight(e);
            if (roll < acc) return e;
        }
        return pool[^1];
    }

    private double RollInterval() =>
        MinIntervalSeconds + _rng.NextDouble() * (MaxIntervalSeconds - MinIntervalSeconds);
}
