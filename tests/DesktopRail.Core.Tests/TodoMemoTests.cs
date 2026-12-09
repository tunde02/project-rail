using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>간이 메모(COMPANION_V2_TECH 5.1절)와 평생 통계 단일 증가 지점(7.1절).</summary>
public class TodoMemoTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);

    private static GameSession NewSession() =>
        new(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);

    [Fact]
    public void AddTodo_RespectsFiveItemCapAndRejectsEmpty()
    {
        var s = NewSession();
        Assert.Equal(TodoAddResult.EmptyText, s.AddTodo("   \n\t ", T0));
        for (int i = 0; i < TodoMemoStore.MaxItems; i++)
            Assert.Equal(TodoAddResult.Added, s.AddTodo($"할 일 {i}", T0));
        Assert.Equal(TodoAddResult.Full, s.AddTodo("여섯째", T0));
        Assert.Equal(TodoMemoStore.MaxItems, s.TodoItems.Count);
        Assert.Equal(TodoMemoStore.MaxItems, s.TodoItems.Select(t => t.Id).Distinct().Count());
        Assert.True(s.IsDirty);
    }

    [Fact]
    public void SanitizeText_TruncatesTo28AndStripsControlChars()
    {
        Assert.Equal(28, TodoMemoStore.SanitizeText(new string('a', 50)).Length);
        Assert.Equal("줄 바꿈 섞인 메모", TodoMemoStore.SanitizeText("  줄\r\n바꿈\u0000 섞인 메모\u001b "));
        // 문자 요소 기준으로 잘라 이모지 서로게이트 쌍을 반으로 쪼개지 않는다
        string emoji = string.Concat(Enumerable.Repeat("\U0001F600", 30));
        string cut = TodoMemoStore.SanitizeText(emoji);
        Assert.Equal(56, cut.Length);
        Assert.False(char.IsHighSurrogate(cut[^1]));
    }

    [Fact]
    public void CompletionToggle_CountsLifetimeOnlyOnFirstCompletion()
    {
        var s = NewSession();
        s.AddTodo("보고서", T0);
        string id = s.TodoItems[0].Id;

        Assert.True(s.SetTodoCompleted(id, true, T0));
        Assert.False(s.SetTodoCompleted(id, true, T0)); // 같은 상태는 변화 없음
        Assert.True(s.SetTodoCompleted(id, false, T0));
        Assert.True(s.SetTodoCompleted(id, true, T0));
        Assert.True(s.SetTodoCompleted(id, false, T0));
        Assert.True(s.SetTodoCompleted(id, true, T0));

        Assert.Equal(1, s.Lifetime.TotalTodosCompleted);
        Assert.True(s.TodoItems[0].WasEverCompleted);
    }

    [Fact]
    public void RemoveAndClearCompleted()
    {
        var s = NewSession();
        s.AddTodo("하나", T0);
        s.AddTodo("둘", T0);
        s.AddTodo("셋", T0);
        s.SetTodoCompleted(s.TodoItems[0].Id, true, T0);
        s.SetTodoCompleted(s.TodoItems[2].Id, true, T0);

        Assert.True(s.ClearCompletedTodos());
        Assert.Equal(new[] { "둘" }, s.TodoItems.Select(t => t.Text));
        Assert.False(s.ClearCompletedTodos());
        Assert.True(s.RemoveTodo(s.TodoItems[0].Id));
        Assert.Empty(s.TodoItems);
        Assert.False(s.RemoveTodo("없는 아이디"));
        Assert.Equal(2, s.Lifetime.TotalTodosCompleted); // 지워도 완료 통계는 남는다
    }

    [Fact]
    public void TodosAndLifetime_SurviveSaveRoundTrip()
    {
        var s = NewSession();
        s.AddTodo("PPT 마무리", T0);
        s.SetTodoCompleted(s.TodoItems[0].Id, true, T0);
        s.RecordDailyKeystrokes(1234, T0);

        var loaded = SnapshotJson.Deserialize(SnapshotJson.Serialize(s.CaptureSnapshot(T0)));
        var r = GameSession.FromSnapshot(loaded, Array.Empty<StoryChapterData>());
        Assert.Single(r.TodoItems);
        Assert.True(r.TodoItems[0].IsCompleted);
        Assert.Equal(1234, r.Lifetime.TotalKeystrokes);
        Assert.Equal(1, r.Lifetime.TotalTodosCompleted);

        // 복원 뒤 같은 항목을 껐다 켜도 다시 세지 않는다
        r.SetTodoCompleted(r.TodoItems[0].Id, false, T0);
        r.SetTodoCompleted(r.TodoItems[0].Id, true, T0);
        Assert.Equal(1, r.Lifetime.TotalTodosCompleted);
    }

    [Fact]
    public void LifetimeStats_IncreaseOnlyThroughSessionEntryPoints()
    {
        var s = NewSession();
        s.RecordDailyKeystrokes(0, T0);
        s.RecordDailyKeystrokes(-5, T0);
        s.RecordDailyKeystrokes(100, T0);
        Assert.Equal(100, s.Lifetime.TotalKeystrokes);
        Assert.Equal(100, s.DailyStats.KeystrokesToday);

        // 집중 1회 완료: 오늘·평생 모두 1회씩
        s.FocusTimer.ConfigurePresets(1, 1);
        s.FocusTimer.StartFocus(T0);
        var ev = s.UpdateFocusTimer(T0.AddMinutes(1).AddSeconds(1));
        Assert.Equal(FocusTimerEvent.FocusCompleted, ev);
        Assert.Equal(1, s.Lifetime.TotalFocusSessions);
        Assert.Equal(1, s.Lifetime.TotalFocusMinutes);
        Assert.Equal(1, s.DailyStats.FocusSessionsCompleted);

        // 날짜가 바뀌어 오늘 통계가 0이 되어도 평생 통계는 유지
        s.RecordDailyKeystrokes(1, T0.AddDays(1));
        Assert.Equal(1, s.DailyStats.KeystrokesToday);
        Assert.Equal(101, s.Lifetime.TotalKeystrokes);
    }
}
