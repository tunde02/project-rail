using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>선택지 대화·일반 풀 분리·알림 배지 재바인딩(COMPANION_V2_TECH 5.4절, #16).</summary>
public class GirlChatChoiceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);

    private static GirlChatContext Ctx(string girl = "emotionless", int hour = 14) => new(
        girl, TrainMotionState.Running, 0,
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal), hour);

    private static GirlChatCatalog LoadReal() =>
        GirlChatCatalog.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "data", "girl_chat.json"));

    private static GirlChatCatalog LoadRealAmbient() =>
        GirlChatCatalog.LoadAmbientFromFile(Path.Combine(AppContext.BaseDirectory, "data", "ambient_chatter.json"));

    private static DialogueLine L(string text) => new() { Speaker = "girl", Mood = "neutral", Text = text };

    private static GirlChatChoice C(string id, string? action = null, string reply = "응") =>
        new() { Id = id, Label = id, ReplyLines = new() { L(reply) }, SuggestedAction = action };

    private static GirlChatEntry Plain(string id) => new() { Id = id, Lines = new() { L("평범한 대화") } };

    private static GirlChatEntry TodoPrompt(string id) => new()
    {
        Id = id,
        RequiresTodoTask = true,
        AllowAsPrompt = true,
        Lines = new() { L("{task|은/는} 잘 되어 가요?") },
        Choices = new() { C("done", "complete_task", "{task|을/를} 지울게요."), C("later") },
    };

    private static GirlChatEntry ChoicePrompt(string id) => new()
    {
        Id = id,
        AllowAsPrompt = true,
        Lines = new() { L("쉬었다 갈까요?") },
        Choices = new() { C("rest"), C("focus", "start_focus") },
    };

    private static string Json(params string[] entries) =>
        "{ \"schemaVersion\": 1, \"entries\": [" + string.Join(",", entries) + "] }";

    // ── 데이터 검증 ──

    [Trait("Category", "Data")]
    [Fact]
    public void RealGirlChat_InteractiveEntriesAreValidAndNeverInDefaultPool()
    {
        var catalog = LoadReal();
        var interactive = catalog.Entries.Where(e => e.IsInteractive).ToList();
        Assert.Contains(interactive, e => e.RequiresTodoTask);
        Assert.Contains(interactive, e => !e.RequiresTodoTask && e.Choices.Count > 0);

        string[] states = { "emotionless", "observing", "stirring", "joy_unlocked" };
        foreach (string st in states)
        {
            foreach (int h in new[] { 8, 14, 19, 23 })
            {
                foreach (var m in Enum.GetValues<TrainMotionState>())
                {
                    var ctx = new GirlChatContext(st, m, 0, new HashSet<string>(), new HashSet<string>(), h);
                    var pool = catalog.GetMatchingEntries(ctx);
                    Assert.DoesNotContain(pool, e => e.IsInteractive);
                    Assert.DoesNotContain(pool, e => e.Lines.Any(l => l.Text.Contains("{task", StringComparison.Ordinal)));
                }
            }
        }
    }

    [Trait("Category", "Data")]
    [Fact]
    public void RealAmbientChatter_HasNoInteractiveEntries()
    {
        var ambient = LoadRealAmbient();
        Assert.DoesNotContain(ambient.Entries, e => e.IsInteractive || e.AllowAsPrompt);
    }

    // ── 검증 규칙 ──

    [Fact]
    public void Validate_ChoicesMustBeTwoToThree()
    {
        const string one = """{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "응", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""";
        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadFromJson(Json(one)));
        const string four = """{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "1", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c2", "label": "2", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c3", "label": "3", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c4", "label": "4", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""";
        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadFromJson(Json(four)));
    }

    [Theory]
    // {task} 토큰을 쓰면서 requiresTodoTask가 없음
    [InlineData("""{ "id": "a", "lines": [ { "speaker": "girl", "text": "{task} 해요" } ] }""")]
    // 허용 외 조사 토큰
    [InlineData("""{ "id": "a", "requiresTodoTask": true, "lines": [ { "speaker": "girl", "text": "{task|의} 차례" } ] }""")]
    // 선택지 답에만 토큰
    [InlineData("""{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "1", "replyLines": [ { "speaker": "girl", "text": "{task}" } ] }, { "id": "c2", "label": "2", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""")]
    // 모르는 suggestedAction
    [InlineData("""{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "1", "suggestedAction": "launch_rocket", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c2", "label": "2", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""")]
    // 허용 토큰은 null·start_focus·complete_task뿐(open_todo는 쓰지 않는다)
    [InlineData("""{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "1", "suggestedAction": "open_todo", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c2", "label": "2", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""")]
    // complete_task인데 메모 대화가 아님
    [InlineData("""{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "1", "suggestedAction": "complete_task", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c2", "label": "2", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""")]
    // 선택지 글자 수 초과
    [InlineData("""{ "id": "a", "lines": [ { "speaker": "girl", "text": "x" } ], "choices": [ { "id": "c1", "label": "아주아주아주아주아주긴선택지", "replyLines": [ { "speaker": "girl", "text": "y" } ] }, { "id": "c2", "label": "2", "replyLines": [ { "speaker": "girl", "text": "y" } ] } ] }""")]
    public void Validate_RejectsBadInteractiveEntries(string entry) =>
        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadFromJson(Json(entry)));

    [Fact]
    public void AmbientCatalog_RejectsChoicesAndPrompts()
    {
        const string bad = """{ "id": "a", "trigger": "interval", "allowAsPrompt": true, "lines": [ { "speaker": "girl", "text": "x" } ] }""";
        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadAmbientFromJson(Json(bad)));
    }

    // ── 일반 풀 분리 ──

    [Fact]
    public void DefaultPoolAndAmbientScheduler_NeverPickInteractiveEntries()
    {
        var catalog = new GirlChatCatalog(new[] { Plain("plain"), TodoPrompt("todo"), ChoicePrompt("choice") });
        var rng = new Random(3);
        for (int i = 0; i < 200; i++)
            Assert.Equal("plain", catalog.PickNext(Ctx(), rng)!.Id);

        // 자율 미니 잡담 스케줄러는 trigger 필터를 쓰므로 선택지·메모 대화가 섞여 있어도 고르지 않는다
        var ambient = new GirlChatCatalog(new[]
        {
            new GirlChatEntry { Id = "amb", Trigger = "interval", Lines = new() { L("잡담") } },
            TodoPrompt("todo") with { Trigger = "interval" },
            ChoicePrompt("choice") with { Trigger = "interval" },
        });
        var scheduler = new AmbientChatterScheduler(ambient, new Random(5));
        double lastAmbient = -1e9;
        double now = 0;
        int fired = 0;
        for (int i = 0; i < 400; i++)
        {
            now += 30.0;
            if (scheduler.Update(30.0, now, ref lastAmbient, true, true, false, false, false, false, false, allowTwoLines: true, 0, Ctx(), new Random(i)))
            {
                fired++;
                Assert.Equal("amb", scheduler.ActiveEntry!.Id);
                scheduler.Dismiss();
            }
        }
        Assert.True(fired > 0);
    }

    [Fact]
    public void RenderWithTask_FillsLinesAndReplies()
    {
        var e = GirlChatCatalog.RenderWithTask(TodoPrompt("t"), "PPT");
        Assert.Equal("PPT는 잘 되어 가요?", e.Lines[0].Text);
        Assert.Equal("PPT를 지울게요.", e.Choices[0].ReplyLines[0].Text);
    }

    // ── 알림 배지 재바인딩 ──

    [Fact]
    public void PromptScheduler_BindsFirstIncompleteAndRebindsWhenTaskGone()
    {
        var catalog = new GirlChatCatalog(new[] { TodoPrompt("todo") });
        var sched = new ChatPromptScheduler(new Random(1));
        var todos = new List<TodoItemSnapshot>
        {
            new("a", "보고서", true, true, T0),
            new("b", "메일", false, false, T0),
            new("c", "장보기", false, false, T0),
        };
        Assert.True(sched.Arm(catalog, Ctx(), todos));
        Assert.Equal("b", sched.BoundTaskId);

        // 묶인 메모가 완료되면 지금 미완료 목록에서 다시 묶는다
        todos[1] = todos[1] with { IsCompleted = true, WasEverCompleted = true };
        var res = sched.Consume(catalog, Ctx(), todos);
        Assert.NotNull(res);
        Assert.Equal("c", res!.Task!.Id);
        Assert.False(sched.HasPending);
    }

    [Fact]
    public void PromptScheduler_FallsBackToNonMemoPromptWhenNoTodosLeft()
    {
        var catalog = new GirlChatCatalog(new[] { TodoPrompt("todo"), ChoicePrompt("choice") });
        var sched = new ChatPromptScheduler(new Random(1));
        var todos = new List<TodoItemSnapshot> { new("a", "보고서", false, false, T0) };
        Assert.True(sched.Arm(catalog, Ctx(), todos, preferEntryId: "todo"));

        var res = sched.Consume(catalog, Ctx(), new List<TodoItemSnapshot>());
        Assert.NotNull(res);
        Assert.Equal("choice", res!.Entry.Id);
        Assert.Null(res.Task);

        // 비메모 대화도 없으면 null(일반 대화로)
        var onlyTodo = new GirlChatCatalog(new[] { TodoPrompt("todo") });
        Assert.True(sched.Arm(onlyTodo, Ctx(), todos));
        Assert.Null(sched.Consume(onlyTodo, Ctx(), new List<TodoItemSnapshot>()));
    }

    [Fact]
    public void PromptScheduler_DoesNotArmMemoPromptWithoutTodosAndPausesWhileAway()
    {
        var catalog = new GirlChatCatalog(new[] { TodoPrompt("todo") });
        var sched = new ChatPromptScheduler(new Random(1));
        Assert.False(sched.Arm(catalog, Ctx(), new List<TodoItemSnapshot>()));

        var todos = new List<TodoItemSnapshot> { new("a", "보고서", false, false, T0) };
        Assert.False(sched.Update(ChatPromptScheduler.MaxIntervalSeconds + 1, paused: true, catalog, Ctx(), todos));
        Assert.False(sched.HasPending);
        Assert.True(sched.Update(ChatPromptScheduler.MaxIntervalSeconds + 1, paused: false, catalog, Ctx(), todos));
        Assert.True(sched.HasPending);
    }
}
