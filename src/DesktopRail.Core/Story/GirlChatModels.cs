namespace DesktopRail.Core.Story;

public sealed record GirlChatEntry
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "태엽 소녀와의 대화";
    public List<string> GirlStates { get; init; } = new();
    public List<string> MotionStates { get; init; } = new();
    public List<string> TimeBands { get; init; } = new();
    public int? MinSection { get; init; }
    public int? MaxSection { get; init; }
    public List<string> RequiredFlags { get; init; } = new();
    public List<string> RequiredCrewIds { get; init; } = new();
    public string? Trigger { get; init; }
    public int? MaxLines { get; init; }
    public int Weight { get; init; } = 1;
    public List<DialogueLine> Lines { get; init; } = new();

      public List<GirlChatChoice> Choices { get; init; } = new();
     public bool RequiresTodoTask { get; init; }
     public bool AllowAsPrompt { get; init; }

     public bool IsInteractive => (Choices?.Count ?? 0) > 0 || RequiresTodoTask;
}

public sealed record GirlChatChoice
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public List<DialogueLine> ReplyLines { get; init; } = new();
    public string? SuggestedAction { get; init; }
}

public sealed record GirlChatData
{
    public int SchemaVersion { get; init; } = 1;
    public List<GirlChatEntry> Entries { get; init; } = new();
}

public sealed record GirlChatContext(
    string GirlMoodState,
    TrainMotionState MotionState,
    int Section,
    IReadOnlySet<string> Flags,
    IReadOnlySet<string> CrewIds,
    int LocalHour);
