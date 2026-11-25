namespace DesktopRail.Core.Codex;

/// <summary>도감 항목 분류.</summary>
public enum CodexCategory
{
    Material,
    Artifact,
}

/// <summary>도감 항목의 파생 해금 조건 타입.</summary>
public enum CodexUnlockConditionType
{
    HasMaterial,
    CompletedStory,
    StoryStepReached,
    FiredEvent,
    HasFlag,
    UnlockedEmotion,
}

/// <summary>도감 항목 해금 조건 정의(JSON).</summary>
public sealed record CodexUnlockCondition
{
    public CodexUnlockConditionType Type { get; init; }
    public string TargetId { get; init; } = "";
    public int? StepIndex { get; init; }
}

/// <summary>도감 단일 항목 정의(JSON).</summary>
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

/// <summary>한 구간(챕터)의 도감 데이터 루트(JSON).</summary>
public sealed record CodexChapterData
{
    public int SchemaVersion { get; init; } = 1;
    public string ChapterId { get; init; } = "";
    public int Section { get; init; }
    public List<CodexEntryDef> Entries { get; init; } = new();
}
