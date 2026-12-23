using DesktopRail.Core;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// Core 정리(C4 SectionDefinition 단일 표 + C6 IStoryHost 경량 주입) 검증 테스트.
/// </summary>
public class CoreCleanupTests
{
    [Fact]
    public void SectionDefinitions_MatchGddTableAndInvariants()
    {
        var expected = new SectionDefinition[]
        {
            new(0, 1.00, 3,  3, 3, "joy",            3_500.0),
            new(1, 2.40, 4,  7, 5, "curiosity",    177_200.0),
            new(2, 3.00, 4,  9, 5, "delight",      478_000.0),
            new(3, 3.60, 5,  9, 6, "sadness",      702_780.0),
            new(4, 4.20, 5, 12, 6, "anger",      1_444_700.0),
            new(5, 4.80, 6, 11, 7, "fear",       2_833_380.0),
            new(6, 5.40, 6, 11, 8, "love",       3_667_760.0),
        };

        Assert.Equal(expected.Length, EconomyRules.Sections.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(i, EconomyRules.Sections[i].Index);
            Assert.Equal(expected[i], EconomyRules.Sections[i]);
        }

        Assert.Equal(62, EconomyRules.Sections.Sum(s => s.CoreStoryCount));
        Assert.Equal(33, EconomyRules.Sections.Sum(s => s.StationCount));

        Assert.Equal(EconomyRules.Sections.Select(s => s.Distance), EconomyRules.SectionDistances);
        Assert.Equal(EconomyRules.Sections.Select(s => s.StationCount), EconomyRules.SectionStationCounts);
        Assert.Equal(EconomyRules.Sections.Select(s => s.CoreStoryCount), EconomyRules.SectionCoreStoryCounts);
        Assert.Equal(EconomyRules.Sections.Select(s => s.StoryLength), EconomyRules.SectionStoryLengths);
        Assert.Equal(EconomyRules.Sections.Select(s => s.EmotionId), EconomyRules.EmotionIds);
        Assert.Equal(EconomyRules.Sections.Select(s => s.TunerGears), EconomyRules.EmotionTunerGears);
    }

    [Fact]
    public void Section_ClampsOutOfRangeIndices()
    {
        Assert.Equal(0, EconomyRules.Section(-1).Index);
        Assert.Equal(0, EconomyRules.Section(0).Index);
        Assert.Equal(6, EconomyRules.Section(6).Index);
        Assert.Equal(6, EconomyRules.Section(99).Index);
    }

    private sealed class FakeStoryHost : IStoryHost
    {
        public int Section { get; set; }
        public int MaxUnlockedSection { get; set; }
        public int SectionStops { get; set; }
        public int TotalStops { get; set; }
        public int StallCount { get; set; }
        public double ElapsedSeconds { get; set; }
        public double Gears { get; set; }
        public bool CanAdvanceSection { get; set; } = true;
        public List<string> Calls { get; } = new();

        public bool CanSpendGears(double amount) => amount > 0.0 && Gears + 1e-9 >= amount;

        public SpendResult SpendGears(double amount)
        {
            Calls.Add($"SpendGears({amount:0})");
            if (!CanSpendGears(amount))
                return new SpendResult(false, SpendFailureReason.InsufficientGears, 0.0, Gears);
            Gears -= amount;
            return new SpendResult(true, SpendFailureReason.None, amount, Gears);
        }

        public bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true, ZoneType? preferredZone = null)
        {
            Calls.Add($"AddCrew({id},{preferredZone})");
            return true;
        }

        public bool AdvanceSection()
        {
            Calls.Add("AdvanceSection");
            if (!CanAdvanceSection) return false;
            MaxUnlockedSection++;
            Section = MaxUnlockedSection;
            return true;
        }
    }

    private static StoryChapterData CreateMinimalChapter() => new()
    {
        ChapterId = "ch0",
        Section = 0,
        Title = "테스트 장",
        InitialGirlState = "emotionless",
        CrewDefs = new()
        {
            new CrewDef { Id = "crew_reward", Name = "보상 승무원", PreferredZone = ZoneType.Workshop },
        },
        Emotion = new EmotionDef
        {
            Id = "joy",
            Name = "기쁨",
            RequiredStoryIds = new(),
            RequiredMaterials = new(),
            MinSectionStops = 0,
            TunerGearCost = 140.0,
            RewardCrewId = "crew_reward",
            ClimaxEventId = "ev_climax",
            GirlStateAfter = "joy",
        },
        Events = new()
        {
            new StoryEventDef
            {
                Id = "ev_climax",
                Kind = NarrativeKind.Cutscene,
                DisplayMode = CutsceneDisplayMode.Notification,
                Title = "해금",
                Once = true,
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.ManualOnly },
                Lines = new() { new DialogueLine { Speaker = "narrator", Text = "해금 장면" } },
            },
            new StoryEventDef
            {
                Id = "ev_stall",
                Kind = NarrativeKind.Tutorial,
                DisplayMode = CutsceneDisplayMode.Forced,
                Title = "연료 정지",
                Once = true,
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnFuelStall, MinStallCount = 1 },
                Lines = new() { new DialogueLine { Speaker = "girl", Text = "연료가 떨어졌어요." } },
            },
        },
        PassengerStories = new(),
        AmbientPools = new(),
    };

    [Fact]
    public void StoryEngine_TryUnlockEmotion_WithFakeHost_CallsHostInOrder()
    {
        var engine = new StoryEngine(CreateMinimalChapter());
        var host = new FakeStoryHost { Section = 0, Gears = 200.0, ElapsedSeconds = 120.0 };

        var panelBefore = EmotionTunerPanel.Evaluate(engine, host);
        Assert.Equal(EmotionTunerPhase.Ready, panelBefore.Phase);

        var result = engine.TryUnlockEmotion("joy", host);
        Assert.True(result.Succeeded);
        Assert.True(result.SectionAdvanced);
        Assert.Equal(60.0, host.Gears, 1e-6);
        Assert.Equal(new[] { "SpendGears(140)", "AddCrew(crew_reward,Workshop)", "AdvanceSection" }, host.Calls);

        var panelAfter = EmotionTunerPanel.Evaluate(engine, host);
        Assert.Equal(EmotionTunerPhase.AwaitingScene, panelAfter.Phase);
        Assert.True(panelAfter.OpenedNextSection);
    }

    [Fact]
    public void StoryEngine_TryUnlockEmotion_InsufficientGears_DoesNotAddCrewOrAdvance()
    {
        var engine = new StoryEngine(CreateMinimalChapter());
        var host = new FakeStoryHost { Section = 0, Gears = 100.0 };

        var result = engine.TryUnlockEmotion("joy", host);
        Assert.False(result.Succeeded);
        Assert.Equal(EmotionUnlockFailure.InsufficientGears, result.Failure);
        Assert.Equal(new[] { "SpendGears(140)" }, host.Calls);
        Assert.Equal(0, host.Section);
    }

    [Fact]
    public void StoryEngine_OnFuelStalled_WithFakeHost_FiresByStallCount()
    {
        var engine = new StoryEngine(CreateMinimalChapter());
        var host = new FakeStoryHost { Section = 0, StallCount = 1, ElapsedSeconds = 30.0 };

        engine.OnFuelStalled(host, stallCount: 1);

        Assert.Contains("ev_stall", engine.FiredEventIds);
        Assert.Contains("ev_stall", engine.PendingCutsceneIds);
    }
}
