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

    // ── 선택지 대화(COMPANION_V2_TECH 5.4절) ──
    /// <summary>마지막 줄 뒤에 보일 선택지(있으면 2~3개).</summary>
    public List<GirlChatChoice> Choices { get; init; } = new();
    /// <summary>대사에 {task} 토큰이 있어 미완료 메모가 하나 이상 있어야 쓸 수 있는지.</summary>
    public bool RequiresTodoTask { get; init; }
    /// <summary>[대화] 버튼 알림 점(조용한 배지)으로 먼저 말을 거는 대화로 쓸 수 있는지.</summary>
    public bool AllowAsPrompt { get; init; }

    /// <summary>선택지나 메모가 걸린 대화. 기본 [대화] 무작위 풀과 자율 미니 잡담에서는 빠진다(#16).</summary>
    public bool IsInteractive => (Choices?.Count ?? 0) > 0 || RequiresTodoTask;
}

/// <summary>선택지 하나. SuggestedAction은 고른 뒤 게임이 해 줄 일(start_focus · open_todo · complete_task).</summary>
public sealed record GirlChatChoice
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public List<DialogueLine> ReplyLines { get; init; } = new();
    public string? SuggestedAction { get; init; }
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
