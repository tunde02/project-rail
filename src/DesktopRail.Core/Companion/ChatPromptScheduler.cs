using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

/// <summary>알림 점으로 대기 중인 대화를 열 때 쓸 대화와 묶인 메모.</summary>
public sealed record ChatPromptResolution(GirlChatEntry Entry, TodoItemSnapshot? Task);

/// <summary>
/// 선택지 대화의 조용한 알림 배지(COMPANION_V2_TECH 5.4절). 일정 간격으로 말 걸 대화 하나를 골라 대기시키고,
/// 사용자가 [대화] 버튼을 누를 때 묶어 둔 메모(boundTaskId)를 다시 확인한다(삭제·완료됐으면 다시 묶거나 비메모 대화로 폴백, #16).
/// 대기 상태는 저장하지 않는다(재실행하면 다시 간격을 센다).
/// </summary>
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

    /// <summary>실시간 델타만큼 간격을 줄이고, 다 되면 후보 중 하나를 대기시킨다. 부재·차고 중에는 멈춘다.</summary>
    public bool Update(double dtSeconds, bool paused, GirlChatCatalog catalog, GirlChatContext ctx, IReadOnlyList<TodoItemSnapshot> todos) =>
        Update(dtSeconds, paused, catalog, () => ctx, todos);

    /// <summary>문맥은 간격이 다 됐을 때만 만든다(매 프레임 승무원 목록 집합을 만들지 않기 위해서).</summary>
    public bool Update(double dtSeconds, bool paused, GirlChatCatalog catalog, Func<GirlChatContext> ctxFactory, IReadOnlyList<TodoItemSnapshot> todos)
    {
        if (HasPending || paused || dtSeconds <= 0.0) return false;
        _cooldownSec -= dtSeconds;
        if (_cooldownSec > 0.0) return false;
        _cooldownSec = RollInterval();
        return Arm(catalog, ctxFactory(), todos);
    }

    /// <summary>지금 바로 후보 하나를 대기시킨다(개발 캡처·시험용). 후보가 없으면 false.</summary>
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

    /// <summary>
    /// 대기 중인 대화를 연다. 묶인 메모가 아직 미완료로 남아 있는지 다시 확인하고, 아니면 지금 미완료 목록에서 다시 묶는다.
    /// 메모가 하나도 없으면 비메모 선택지 대화로 폴백하고, 그것도 없으면 null(일반 대화로).
    /// 대기 상태는 이 호출로 비운다.
    /// </summary>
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
