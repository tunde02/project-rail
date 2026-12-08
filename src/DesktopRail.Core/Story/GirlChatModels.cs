namespace DesktopRail.Core.Story;

/// <summary>일상 대화 한 토막 정의(JSON).</summary>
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
}

/// <summary>태엽 소녀 일상 대화 JSON 루트.</summary>
public sealed record GirlChatData
{
    public int SchemaVersion { get; init; } = 1;
    public List<GirlChatEntry> Entries { get; init; } = new();
}

/// <summary>일상 대화 선택 시 참조하는 현재 게임·현실 컨텍스트.</summary>
public sealed record GirlChatContext(
    string GirlMoodState,
    TrainMotionState MotionState,
    int Section,
    IReadOnlySet<string> Flags,
    IReadOnlySet<string> CrewIds,
    int LocalHour);
