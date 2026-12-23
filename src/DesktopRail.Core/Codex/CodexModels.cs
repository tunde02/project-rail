namespace DesktopRail.Core.Codex;

public enum CodexCategory
{
    Material,
    Artifact,
}

public enum CodexUnlockConditionType
{
    HasMaterial,
    CompletedStory,
    StoryStepReached,
    FiredEvent,
    HasFlag,
    UnlockedEmotion,
}

public sealed record CodexUnlockCondition
{
    public CodexUnlockConditionType Type { get; init; }
    public string TargetId { get; init; } = "";
    public int? StepIndex { get; init; }
}

public sealed record CodexEntryDef
{
    public string Id { get; init; } = "";
    public CodexCategory Category { get; init; } = CodexCategory.Artifact;
    public string Name { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string IconKey { get; init; } = "";
    public int Order { get; init; }
    public CodexUnlockCondition UnlockCondition { get; init; } = new();
    public string UnlockHint { get; init; } = "";
    public string? RelatedStoryId { get; init; }
    public string? RelatedPassenger { get; init; }
    public string Summary { get; init; } = "";
    public string GirlNote { get; init; } = "";
}

public sealed record CodexChapterData
{
    public int SchemaVersion { get; init; } = 1;
    public string ChapterId { get; init; } = "";
    public int Section { get; init; }
    public List<CodexEntryDef> Entries { get; init; } = new();
}
