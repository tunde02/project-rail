namespace DesktopRail.Core.Story;

public enum NarrativeKind
{
    Cutscene,
    Bubble,
    Foreshadow,
    Tutorial,
    PassengerStory,
    Ambient,
}

public enum CutsceneDisplayMode
{
     Forced,
     Notification,
}

public enum DialoguePresentation
{
    Story,
    Ambient,
}

public static class DialoguePresentationRules
{
     public static DialoguePresentation DefaultFor(NarrativeKind kind) =>
        kind == NarrativeKind.Ambient ? DialoguePresentation.Ambient : DialoguePresentation.Story;

    public static DialoguePresentation Resolve(NarrativeKind kind, DialoguePresentation? explicitValue) =>
        explicitValue ?? DefaultFor(kind);
}

public enum StoryTriggerType
{
    OnGameStart,
    OnElapsedSeconds,
    OnStationArrival,
    OnFuelStall,
    ManualOnly,
}

public enum StoryEffectType
{
    SetFlag,
    AddCrew,
    GrantMemoryFragments,
    GrantMaterial,
}

public sealed record DialogueLine
{
    public string Speaker { get; init; } = "narrator";
    public string? SpeakerName { get; init; }
    public string? Mood { get; init; }
    public string? PortraitKey { get; init; }
    public string Text { get; init; } = "";
    public double? DurationSec { get; init; }
}

public sealed record CrewDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Role { get; init; } = "";
    public ZoneType PreferredZone { get; init; } = ZoneType.Engine;
    public string? PortraitKey { get; init; }
    public string Summary { get; init; } = "";
}

public sealed record EmotionDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double? TunerGearCost { get; init; }
    public List<string> RequiredStoryIds { get; init; } = new();
    public List<string> RequiredMaterials { get; init; } = new();
    public int? MinSectionStops { get; init; }
    public string ClimaxEventId { get; init; } = "";
    public string? RewardCrewId { get; init; }
    public string GirlStateAfter { get; init; } = "";
}

public sealed record StoryTriggerDef
{
    public StoryTriggerType Type { get; init; } = StoryTriggerType.ManualOnly;
    public int? Section { get; init; }
    public int? MinSectionStops { get; init; }
    public int? MaxSectionStops { get; init; }
    public double? MinElapsedSeconds { get; init; }
    public int? MinStallCount { get; init; }
    public List<string> RequiredFlags { get; init; } = new();
    public List<string> RequiredCompletedStories { get; init; } = new();
    public bool SkipRetroactiveOnRestore { get; init; }
    public string? AfterStoryConfirmed { get; init; }
    public string? AfterEventConfirmed { get; init; }
    public int StopsAfterConfirm { get; init; } = 1;
}

public sealed record StoryEffectDef
{
    public StoryEffectType Type { get; init; }
    public string? TargetId { get; init; }
    public int Amount { get; init; }
}

public sealed record StoryEventDef
{
    public string Id { get; init; } = "";
    public NarrativeKind Kind { get; init; } = NarrativeKind.Bubble;
    public CutsceneDisplayMode DisplayMode { get; init; } = CutsceneDisplayMode.Notification;
    public string Title { get; init; } = "";
    public int Priority { get; init; } = 50;
    public bool Once { get; init; } = true;
    public bool BypassAlertCooldown { get; init; }
     public DialoguePresentation? Presentation { get; init; }
    public StoryTriggerDef Trigger { get; init; } = new();
    public string? GirlStateAfter { get; init; }
    public List<DialogueLine> Lines { get; init; } = new();
    public List<StoryEffectDef> Effects { get; init; } = new();
}

public sealed record PassengerStoryStepDef
{
    public int StepIndex { get; init; }
    public bool IsFarewell { get; init; }
    public bool BypassAlertCooldown { get; init; }
    public List<DialogueLine> Lines { get; init; } = new();
    public List<StoryEffectDef> Effects { get; init; } = new();
}

public sealed record PassengerStoryDef
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string PassengerName { get; init; } = "";
    public string PassengerRole { get; init; } = "";
    public int StartAtSectionStop { get; init; }
    public int Priority { get; init; } = 50;
     public DialoguePresentation? Presentation { get; init; }
    public List<PassengerStoryStepDef> Steps { get; init; } = new();
}

public sealed record AmbientLineDef
{
    public int? StationIndex { get; init; }
    public List<string> GirlStates { get; init; } = new();
    public DialogueLine Line { get; init; } = new();
}

public sealed record AmbientPoolDef
{
    public string Id { get; init; } = "";
     public DialoguePresentation? Presentation { get; init; }
    public List<AmbientLineDef> Entries { get; init; } = new();
}

public sealed record StoryChapterData
{
    public int SchemaVersion { get; init; } = 1;
    public string ChapterId { get; init; } = "";
    public int Section { get; init; }
    public string Title { get; init; } = "";
    public bool IsDraft { get; init; }
    public string InitialGirlState { get; init; } = "emotionless";
    public string? BiomeId { get; init; }
    public string? StartStationName { get; init; }
    public List<string>? StationNames { get; init; }
    public List<CrewDef> CrewDefs { get; init; } = new();
    public EmotionDef? Emotion { get; init; }
    public List<StoryEventDef> Events { get; init; } = new();
    public List<PassengerStoryDef> PassengerStories { get; init; } = new();
    public List<AmbientPoolDef> AmbientPools { get; init; } = new();
}

public sealed record NarrativePresentation(
    string EntryId,
    string SourceId,
    NarrativeKind Kind,
    CutsceneDisplayMode DisplayMode,
    string Title,
    IReadOnlyList<DialogueLine> Lines,
    bool PlayAlertSound,
    double OccurredAtElapsedSeconds,
    int Priority,
    DialoguePresentation Presentation = DialoguePresentation.Story,
    IReadOnlyList<GirlChatChoice>? Choices = null);

public sealed record EmotionTunerStatus(
    string EmotionId,
    string EmotionName,
    int CompletedStories,
    int RequiredStories,
    int CollectedMaterials,
    int RequiredMaterials,
    int CurrentSectionStops,
    int RequiredSectionStops,
    double RequiredGears,
    double CurrentGears,
    bool IsUnlocked,
    bool CanUnlock,
    string? BlockReason);

public enum EmotionUnlockFailure
{
    None,
    UnknownEmotion,
    WrongSection,
    AlreadyUnlocked,
    StoriesIncomplete,
    MaterialsMissing,
    InsufficientSectionStops,
    InsufficientGears,
     InGarage,
}

public readonly record struct EmotionUnlockResult(
    bool Succeeded,
    EmotionUnlockFailure Failure,
    NarrativePresentation? ClimaxCutscene,
    bool SectionAdvanced);

public sealed record StationArrivalNarrativeResult(string? CoreEntryId)
{
    public static readonly StationArrivalNarrativeResult Empty = new((string?)null);

    public bool HasCoreDialogue => CoreEntryId is not null;
}
