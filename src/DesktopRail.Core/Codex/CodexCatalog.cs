using DesktopRail.Core.Story;

namespace DesktopRail.Core.Codex;

/// <summary>
/// 도감 항목 카탈로그 및 StoryEngine 기반 파생 해금·미확인 판정 엔진.
/// 해금 상태는 별도 영속화하지 않고 StoryEngine 상태에서 매번 결정론적으로 계산한다(6.4절).
/// </summary>
public sealed class CodexCatalog
{
    public static readonly CodexCatalog Empty = new(Array.Empty<CodexChapterData>());

    private readonly List<CodexEntryDef> _entries = new();
    private readonly IReadOnlyList<CodexEntryDef> _readonlyEntries;
    private readonly Dictionary<string, CodexEntryDef> _entriesById = new(StringComparer.Ordinal);

    public CodexCatalog(CodexChapterData chapter)
        : this(new[] { chapter ?? throw new ArgumentNullException(nameof(chapter)) })
    {
    }

    public CodexCatalog(IReadOnlyList<CodexChapterData>? chapters = null)
    {
        _readonlyEntries = _entries.AsReadOnly();
        if (chapters is null) return;

        var ordered = new List<(int Section, CodexEntryDef Entry)>();
        foreach (var ch in chapters)
        {
            if (ch is null) continue;
            foreach (var entry in ch.Entries ?? new())
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.Id)) continue;
                if (!_entriesById.TryAdd(entry.Id, entry))
                    throw new ArgumentException($"Duplicate codex entry id '{entry.Id}'.", nameof(chapters));
                ordered.Add((ch.Section, entry));
            }
        }

        ordered.Sort((a, b) =>
        {
            int secCmp = a.Section.CompareTo(b.Section);
            if (secCmp != 0) return secCmp;
            int orderCmp = a.Entry.Order.CompareTo(b.Entry.Order);
            if (orderCmp != 0) return orderCmp;
            return StringComparer.Ordinal.Compare(a.Entry.Id, b.Entry.Id);
        });

        foreach (var (_, entry) in ordered)
            _entries.Add(entry);
    }

    public IReadOnlyList<CodexEntryDef> Entries => _readonlyEntries;

    public CodexEntryDef? GetEntry(string id) =>
        !string.IsNullOrWhiteSpace(id) && _entriesById.TryGetValue(id, out var entry) ? entry : null;

    public bool IsUnlocked(string id, StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(story);
        if (string.IsNullOrWhiteSpace(id) || !_entriesById.TryGetValue(id, out var entry))
            return false;
        return IsUnlocked(entry, story);
    }

    public bool IsUnlocked(CodexEntryDef entry, StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(story);

        var cond = entry.UnlockCondition;
        if (cond is null || string.IsNullOrWhiteSpace(cond.TargetId)) return false;

        return cond.Type switch
        {
            CodexUnlockConditionType.HasMaterial => story.CollectedMaterials.Contains(cond.TargetId),
            CodexUnlockConditionType.CompletedStory => story.CompletedStoryIds.Contains(cond.TargetId),
            CodexUnlockConditionType.StoryStepReached => cond.StepIndex is { } step && story.HasReachedStoryStep(cond.TargetId, step),
            CodexUnlockConditionType.FiredEvent => story.FiredEventIds.Contains(cond.TargetId),
            CodexUnlockConditionType.HasFlag => story.Flags.Contains(cond.TargetId),
            CodexUnlockConditionType.UnlockedEmotion => story.UnlockedEmotionIds.Contains(cond.TargetId),
            _ => false,
        };
    }

    public bool IsUnread(string id, StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(story);
        return IsUnlocked(id, story) && !story.ViewedCodexIds.Contains(id);
    }

    public int CountUnlocked(StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(story);
        int count = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (IsUnlocked(_entries[i], story))
                count++;
        }
        return count;
    }

    public int CountUnread(StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(story);
        int count = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (IsUnlocked(entry, story) && !story.ViewedCodexIds.Contains(entry.Id))
                count++;
        }
        return count;
    }

    public IReadOnlyList<CodexEntryDef> GetFiltered(CodexCategory? category)
    {
        if (category is null) return _readonlyEntries;
        return _entries.Where(e => e.Category == category.Value).ToList();
    }
}
