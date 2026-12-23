using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

public enum QuestKind
{
    Keystrokes,
    FocusSession,
    DeliverResource,
    ListenStory,
    WitnessWeather,
}

public enum DeliverResourceKind
{
    None,
    Gears,
    Fuel,
}

public enum QuestState
{
    Offered,
    Active,
    ReadyToComplete,
    Completed,
}

public sealed record QuestRewardDef
{
    public double CoinsMinutes { get; init; }
    public double FixedCoins { get; init; }
    public double FuelRatio { get; init; }
    public double Gears { get; init; }
}

public sealed record PassengerQuestDef
{
    public string Id { get; init; } = "";
    public QuestKind Kind { get; init; }
    public string Title { get; init; } = "";
    public string PassengerName { get; init; } = "";
    public string? PortraitKey { get; init; }
    public string Description { get; init; } = "";
     public int Target { get; init; } = 1;
     public int MaxDurationMinutes { get; init; } = 30;
     public int MinSection { get; init; }
     public WeatherKind? WeatherKind { get; init; }
    public DeliverResourceKind DeliverResource { get; init; } = DeliverResourceKind.None;
     public double DeliverAmount { get; init; }
    public QuestRewardDef Reward { get; init; } = new();
     public List<DialogueLine>? StoryLines { get; init; }
     public List<GirlChatChoice>? StoryChoices { get; init; }
     public string CompletionNote { get; init; } = "";
}

public sealed record PassengerQuestData
{
    public int SchemaVersion { get; init; } = 1;
    public List<PassengerQuestDef> Quests { get; init; } = new();
}

public sealed record QuestViewItem(
    string InstanceId,
    PassengerQuestDef Def,
    QuestState State,
    int Current,
    int Target,
    double RemainingSec,
    double OfferRemainingSec,
    int Order,
    bool IsQueuedBehindSameKind)
{
    public QuestKind Kind => Def.Kind;
    public double Progress => Target <= 0 ? 0.0 : Math.Clamp((double)Current / Target, 0.0, 1.0);
}

public sealed record QuestCompletionRewardResult(
    string InstanceId,
    PassengerQuestDef Def,
    double Coins,
    double FuelAdded,
    double Gears);
