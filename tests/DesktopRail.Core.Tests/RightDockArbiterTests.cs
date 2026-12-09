using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>우측 도킹 슬롯 상호 배타(COMPANION_V2_TECH 6.4절, #17).</summary>
public sealed class RightDockArbiterTests
{
    private static (string, bool)[] States(bool sound, bool todo, bool dialogue) =>
        new[] { ("sound", sound), ("todo", todo), ("dialogue", dialogue) };

    [Fact]
    public void NewlyOpenedPopup_ClosesPreviousOwner()
    {
        var arbiter = new RightDockArbiter();
        Assert.Empty(arbiter.Update(States(true, false, false)));
        Assert.Equal("sound", arbiter.Owner);

        var close = arbiter.Update(States(true, true, false));
        Assert.Equal(new[] { "sound" }, close);
        Assert.Equal("todo", arbiter.Owner);

        // 닫기 요청이 반영된 다음 프레임에는 더 닫을 것이 없다.
        Assert.Empty(arbiter.Update(States(false, true, false)));
        Assert.Equal("todo", arbiter.Owner);
    }

    [Fact]
    public void DialogueOpeningOverTodo_ClosesTodo()
    {
        var arbiter = new RightDockArbiter();
        arbiter.Update(States(false, true, false));
        var close = arbiter.Update(States(false, true, true));
        Assert.Equal(new[] { "todo" }, close);
        Assert.Equal("dialogue", arbiter.Owner);
    }

    [Fact]
    public void SimultaneousOpen_LaterEntryWins()
    {
        var arbiter = new RightDockArbiter();
        var close = arbiter.Update(States(true, false, true));
        Assert.Equal(new[] { "sound" }, close);
        Assert.Equal("dialogue", arbiter.Owner);
    }

    [Fact]
    public void OwnerClosed_ReleasesSlotWithoutClosingOthers()
    {
        var arbiter = new RightDockArbiter();
        arbiter.Update(States(false, true, false));
        Assert.Empty(arbiter.Update(States(false, false, false)));
        Assert.Null(arbiter.Owner);

        // 슬롯이 비면 다시 여는 쪽이 그대로 주인이 된다.
        Assert.Empty(arbiter.Update(States(true, false, false)));
        Assert.Equal("sound", arbiter.Owner);
    }

    [Fact]
    public void ExtensibleForFutureQuestPopup()
    {
        var arbiter = new RightDockArbiter();
        arbiter.Update(new[] { ("sound", false), ("todo", true), ("dialogue", false), ("quest", false) });
        var close = arbiter.Update(new[] { ("sound", false), ("todo", true), ("dialogue", false), ("quest", true) });
        Assert.Equal(new[] { "todo" }, close);
        Assert.Equal("quest", arbiter.Owner);
    }
}
