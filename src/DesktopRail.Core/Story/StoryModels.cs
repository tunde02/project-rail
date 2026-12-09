namespace DesktopRail.Core.Story;

/// <summary>서사 출력 및 일지 카테고리.</summary>
public enum NarrativeKind
{
    Cutscene,
    Bubble,
    Foreshadow,
    Tutorial,
    PassengerStory,
    Ambient,
}

/// <summary>컷신/튜토리얼 화면 표시 규칙(오너 결정 4, 교차 검토 H3·M7).</summary>
public enum CutsceneDisplayMode
{
    /// <summary>오프닝·튜토리얼 전용: 기본 바(18%)에서 비포커스 자동 확장으로 강제 표시.</summary>
    Forced,
    /// <summary>클라이맥스 등 일반 컷신: 알림 배지만 표시하고 게임 흐름을 방해하지 않음.</summary>
    Notification,
}

/// <summary>
/// 대화 등급(PHASE3B2_TECH 15.1절, 오너 실기 피드백 2차).
/// Story: 스토리 진행용 대화. 알림을 띄우고 사용자가 직접 확인할 때까지 기다린다. 열차는 기다리지 않고, 사연 단계는 확인해야 다음으로 넘어간다(PHASE3E_TECH 3.1절).
/// Ambient: 스토리에 영향이 없는 일상 대화. 스토리 엔진에서는 알림·말풍선 없이 일지(대화 로그)에만 읽음 상태로 기록하며,
/// 사용자가 직접 거는 일상 대화 카탈로그(<see cref="GirlChatCatalog"/>)는 일지 기록 없이 말풍선으로만 표시한다.
/// JSON에서 생략하면 종류(kind)로 기본값을 정한다(<see cref="DialoguePresentationRules"/>).
/// </summary>
public enum DialoguePresentation
{
    Story,
    Ambient,
}

/// <summary>대화 등급 기본값 규칙: 데이터에 presentation이 있으면 그 값을, 없으면 종류로 정한다.</summary>
public static class DialoguePresentationRules
{
    /// <summary>종류별 기본 등급. 앰비언트만 일상 대화이고 나머지(사연·전조·대화·컷신·튜토리얼)는 스토리 대화다.</summary>
    public static DialoguePresentation DefaultFor(NarrativeKind kind) =>
        kind == NarrativeKind.Ambient ? DialoguePresentation.Ambient : DialoguePresentation.Story;

    public static DialoguePresentation Resolve(NarrativeKind kind, DialoguePresentation? explicitValue) =>
        explicitValue ?? DefaultFor(kind);
}

/// <summary>JSON 이벤트 트리거 종류.</summary>
public enum StoryTriggerType
{
    OnGameStart,
    OnElapsedSeconds,
    OnStationArrival,
    OnFuelStall,
    ManualOnly,
}

/// <summary>JSON 이벤트/사연 효과 종류.</summary>
public enum StoryEffectType
{
    SetFlag,
    AddCrew,
    GrantMemoryFragments,
    GrantMaterial,
}

/// <summary>대사 한 줄 정의(L7 스키마 정규화).</summary>
public sealed record DialogueLine
{
    public string Speaker { get; init; } = "narrator";
    public string? SpeakerName { get; init; }
    public string? Mood { get; init; }
    public string? PortraitKey { get; init; }
    public string Text { get; init; } = "";
    public double? DurationSec { get; init; }
}

/// <summary>승무원 정의(JSON).</summary>
public sealed record CrewDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Role { get; init; } = "";
    public ZoneType PreferredZone { get; init; } = ZoneType.Engine;
    public string? PortraitKey { get; init; }
    public string Summary { get; init; } = "";
}

/// <summary>구간 감정 조율 정의(JSON). 경제 수치(TunerGearCost)는 생략 시 EconomyRules 단일 권위값 사용(M1).</summary>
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

/// <summary>
/// 이벤트 트리거 조건(JSON). MaxSectionStops·SkipRetroactiveOnRestore로 복원 소급 발동 방지(M3).
/// AfterStoryConfirmed·StopsAfterConfirm: 그 사연의 마지막 단계를 확인한 정차 번호 + StopsAfterConfirm 이후 첫 도착에서 발동한다
/// (PHASE3E_TECH 3.3절, 1 = 바로 다음 정류장). 사연에 묶인 이벤트는 정차 상한·소급 방지를 쓰지 않는다.
/// AfterEventConfirmed: 같은 규칙을 이벤트에 쓴다. 그 이벤트의 스토리 대화를 확인한 정차 + StopsAfterConfirm 이후 첫 도착
/// (예: 브람를 만난 대화를 읽은 다음 정류장에서 합류). AfterStoryConfirmed와 함께 쓰지 않는다.
/// </summary>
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

/// <summary>이벤트/사연 단계 효과(JSON).</summary>
public sealed record StoryEffectDef
{
    public StoryEffectType Type { get; init; }
    public string? TargetId { get; init; }
    public int Amount { get; init; }
}

/// <summary>단발·컷신·전조·튜토리얼 이벤트 정의(JSON).</summary>
public sealed record StoryEventDef
{
    public string Id { get; init; } = "";
    public NarrativeKind Kind { get; init; } = NarrativeKind.Bubble;
    public CutsceneDisplayMode DisplayMode { get; init; } = CutsceneDisplayMode.Notification;
    public string Title { get; init; } = "";
    public int Priority { get; init; } = 50;
    public bool Once { get; init; } = true;
    public bool BypassAlertCooldown { get; init; }
    /// <summary>대화 등급(생략 시 kind 기본값). 컷신·튜토리얼은 항상 Story만 허용한다.</summary>
    public DialoguePresentation? Presentation { get; init; }
    public StoryTriggerDef Trigger { get; init; } = new();
    public string? GirlStateAfter { get; init; }
    public List<DialogueLine> Lines { get; init; } = new();
    public List<StoryEffectDef> Effects { get; init; } = new();
}

/// <summary>핵심 승객 사연의 한 정차 단계(JSON).</summary>
public sealed record PassengerStoryStepDef
{
    public int StepIndex { get; init; }
    public bool IsFarewell { get; init; }
    public bool BypassAlertCooldown { get; init; }
    public List<DialogueLine> Lines { get; init; } = new();
    public List<StoryEffectDef> Effects { get; init; } = new();
}

/// <summary>핵심 승객 사연 정의(JSON).</summary>
public sealed record PassengerStoryDef
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string PassengerName { get; init; } = "";
    public string PassengerRole { get; init; } = "";
    public int StartAtSectionStop { get; init; }
    public int Priority { get; init; } = 50;
    /// <summary>대화 등급(생략 시 Story).</summary>
    public DialoguePresentation? Presentation { get; init; }
    public List<PassengerStoryStepDef> Steps { get; init; } = new();
}

/// <summary>일반 정차 앰비언트 대사 항목(역/소녀 상태 태그 지원).</summary>
public sealed record AmbientLineDef
{
    public int? StationIndex { get; init; }
    public List<string> GirlStates { get; init; } = new();
    public DialogueLine Line { get; init; } = new();
}

/// <summary>일반 정차 앰비언트 풀 정의(JSON).</summary>
public sealed record AmbientPoolDef
{
    public string Id { get; init; } = "";
    /// <summary>대화 등급(생략 시 Ambient). Story로 지정하면 정류장 스토리 대화처럼 알림·확인 대기를 건다.</summary>
    public DialoguePresentation? Presentation { get; init; }
    public List<AmbientLineDef> Entries { get; init; } = new();
}

/// <summary>한 구간(챕터)의 전체 대본 루트(JSON).</summary>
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

/// <summary>UI에 전달되는 출력 항목(컷신 큐 또는 말풍선 큐).</summary>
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

/// <summary>공방 감정 조율 장치 UI 조회 DTO.</summary>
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

/// <summary>감정 조율 실패 사유.</summary>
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
    /// <summary>차고 정차(절전·종료 대기) 중이라 조율하지 않는다(GameSession 전용).</summary>
    InGarage,
}

/// <summary>감정 조율 실행 결과(ClimaxCutscene은 정보용이며 재생은 컷신 큐 단일 경로, M7).</summary>
public readonly record struct EmotionUnlockResult(
    bool Succeeded,
    EmotionUnlockFailure Failure,
    NarrativePresentation? ClimaxCutscene,
    bool SectionAdvanced);

/// <summary>
/// 정류장 도착 서사 평가 결과(PHASE3E_TECH 3.4절). CoreEntryId는 이번 도착에 띄운 핵심 대화(승무원 합류·전조·컷신·
/// 그 밖의 정류장 이벤트·사연 단계 중 하나)의 항목 ID다. 한 도착에 핵심 대화는 하나뿐이다.
/// </summary>
public sealed record StationArrivalNarrativeResult(string? CoreEntryId)
{
    public static readonly StationArrivalNarrativeResult Empty = new((string?)null);

    public bool HasCoreDialogue => CoreEntryId is not null;
}
