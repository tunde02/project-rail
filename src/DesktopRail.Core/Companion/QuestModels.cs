using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

/// <summary>단편 승객 퀘스트 유형 5종(COMPANION_V2_TECH 6.3절). JSON에는 camelCase 문자열로 쓴다.</summary>
public enum QuestKind
{
    Keystrokes,
    FocusSession,
    DeliverResource,
    ListenStory,
    WitnessWeather,
}

/// <summary>납품 퀘스트가 받는 자원. 납품 유형이 아니면 None.</summary>
public enum DeliverResourceKind
{
    None,
    Gears,
    Fuel,
}

/// <summary>퀘스트 상태 머신(6.2절). Completed는 보상 지급 순간에만 쓰고 저장 목록에는 남기지 않는다.</summary>
public enum QuestState
{
    Offered,
    Active,
    ReadyToComplete,
    Completed,
}

/// <summary>
/// 완료 보상. CoinsMinutes는 현재 구간 기본 분당 수입 배수, FixedCoins는 고정 금화,
/// FuelRatio는 탱크 용량 비율(넘치는 양은 버림), Gears는 톱니 개수.
/// </summary>
public sealed record QuestRewardDef
{
    public double CoinsMinutes { get; init; }
    public double FixedCoins { get; init; }
    public double FuelRatio { get; init; }
    public double Gears { get; init; }
}

/// <summary>passenger_quests.json 항목 하나(대사는 Gemini 작성·Claude 교차 검토, 단위 ③에서는 [초안] 견본).</summary>
public sealed record PassengerQuestDef
{
    public string Id { get; init; } = "";
    public QuestKind Kind { get; init; }
    public string Title { get; init; } = "";
    public string PassengerName { get; init; } = "";
    public string? PortraitKey { get; init; }
    public string Description { get; init; } = "";
    /// <summary>목표치: 타자 수·집중 완료 횟수·감상 초. 납품·이야기 유형은 완료 시 이 값으로 채운다.</summary>
    public int Target { get; init; } = 1;
    /// <summary>수락 후 기한(분, 20~60). 모든 유형에 유한 기한을 강제한다(6.2절).</summary>
    public int MaxDurationMinutes { get; init; } = 30;
    /// <summary>이 구간 이상에서만 제안된다.</summary>
    public int MinSection { get; init; }
    /// <summary>WitnessWeather 유형이 기다리는 기상(그 밖의 유형은 null).</summary>
    public WeatherKind? WeatherKind { get; init; }
    public DeliverResourceKind DeliverResource { get; init; } = DeliverResourceKind.None;
    /// <summary>납품량: Gears면 톱니 개수, Fuel이면 현재 탱크 용량 비율.</summary>
    public double DeliverAmount { get; init; }
    public QuestRewardDef Reward { get; init; } = new();
    /// <summary>ListenStory 유형의 이야기 줄(3~5줄). 그 밖의 유형은 null.</summary>
    public List<DialogueLine>? StoryLines { get; init; }
    /// <summary>ListenStory 유형의 마지막 선택지(2~3개, suggestedAction은 null). 그 밖의 유형은 null.</summary>
    public List<GirlChatChoice>? StoryChoices { get; init; }
    /// <summary>완료 토스트에 붙는 한 줄.</summary>
    public string CompletionNote { get; init; } = "";
}

/// <summary>passenger_quests.json 루트.</summary>
public sealed record PassengerQuestData
{
    public int SchemaVersion { get; init; } = 1;
    public List<PassengerQuestDef> Quests { get; init; } = new();
}

/// <summary>UI가 그릴 퀘스트 한 건(엔진 내부 상태의 읽기 전용 사본).</summary>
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

/// <summary>완료 보상 지급 결과(토스트·테스트용).</summary>
public sealed record QuestCompletionRewardResult(
    string InstanceId,
    PassengerQuestDef Def,
    double Coins,
    double FuelAdded,
    double Gears);
