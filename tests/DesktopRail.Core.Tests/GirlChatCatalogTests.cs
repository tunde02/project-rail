using DesktopRail.Core;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public class GirlChatCatalogTests
{
    private static GirlChatCatalog LoadRealCatalog()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "girl_chat.json");
        Assert.True(File.Exists(path), $"girl_chat.json이 출력 경로에 없습니다: {path}");
        return GirlChatCatalog.LoadFromFile(path);
    }

    private static GirlChatContext MakeContext(
        string girlState = "emotionless",
        TrainMotionState motion = TrainMotionState.Running,
        int section = 0,
        IEnumerable<string>? flags = null,
        IEnumerable<string>? crewIds = null,
        int hour = 14) =>
        new(
            GirlMoodState: girlState,
            MotionState: motion,
            Section: section,
            Flags: new HashSet<string>(flags ?? Array.Empty<string>(), StringComparer.Ordinal),
            CrewIds: new HashSet<string>(crewIds ?? Array.Empty<string>(), StringComparer.Ordinal),
            LocalHour: hour);

    [Trait("Category", "Data")]
    [Fact]
    public void GirlChatJson_LoadsAndMatchesAllCoreStates()
    {
        var catalog = LoadRealCatalog();
        Assert.True(catalog.Entries.Count >= 20, "일상 대화 풀이 너무 적습니다.");

        string[] girlStates = { "emotionless", "observing", "stirring", "joy_unlocked" };
        TrainMotionState[] motions =
        {
            TrainMotionState.Running,
            TrainMotionState.DockedAtStation,
            TrainMotionState.StayingAtStation,
            TrainMotionState.StalledOutOfFuel,
        };
        int[] hours = { 8, 14, 19, 23 };

        foreach (string gs in girlStates)
        {
            foreach (var m in motions)
            {
                foreach (int h in hours)
                {
                    var matches = catalog.GetMatchingEntries(MakeContext(girlState: gs, motion: m, hour: h));
                    Assert.NotEmpty(matches);
                }
            }
        }

        // 「기쁨」 해금 상태(joy_unlocked)에서는 이전 무표정(neutral) 대사가 섞이지 않고 모두 웃는(smile) 톤으로 매칭되어야 한다
        var joyMatches = catalog.GetMatchingEntries(MakeContext(
            girlState: "joy_unlocked",
            motion: TrainMotionState.Running,
            crewIds: new[] { "crew_ch0_first", "crew_ch0_mid", "crew_ch0_joy" },
            hour: 19));
        Assert.True(joyMatches.Count >= 10, $"joy_unlocked 매칭 대사가 너무 적습니다: {joyMatches.Count}");
        foreach (var entry in joyMatches)
        {
            foreach (var line in entry.Lines.Where(l => string.Equals(l.Speaker, "girl", StringComparison.OrdinalIgnoreCase)))
                Assert.Equal("smile", line.Mood);
        }
    }

    [Fact]
    public void PickNext_RespectsStateMotionCrewAndTimeFilters()
    {
        var catalog = new GirlChatCatalog(new[]
        {
            new GirlChatEntry
            {
                Id = "joy_only",
                GirlStates = new() { "joy_unlocked" },
                Lines = new() { new DialogueLine { Speaker = "girl", Mood = "smile", Text = "반가워요." } },
            },
            new GirlChatEntry
            {
                Id = "stalled_only",
                MotionStates = new() { "stalled" },
                Lines = new() { new DialogueLine { Speaker = "girl", Text = "잠시 멈췄어요." } },
            },
            new GirlChatEntry
            {
                Id = "bram_only",
                RequiredCrewIds = new() { "crew_ch0_first" },
                Lines = new() { new DialogueLine { Speaker = "girl", Text = "브람 아저씨." } },
            },
            new GirlChatEntry
            {
                Id = "night_only",
                TimeBands = new() { "late_night" },
                Lines = new() { new DialogueLine { Speaker = "girl", Text = "밤이 깊었어요." } },
            },
        });

        Assert.Single(catalog.GetMatchingEntries(MakeContext(girlState: "joy_unlocked", hour: 10)));
        Assert.Equal("joy_only", catalog.GetMatchingEntries(MakeContext(girlState: "joy_unlocked", hour: 10))[0].Id);

        Assert.Single(catalog.GetMatchingEntries(MakeContext(motion: TrainMotionState.StalledOutOfFuel, hour: 10)));
        Assert.Equal("stalled_only", catalog.GetMatchingEntries(MakeContext(motion: TrainMotionState.StalledOutOfFuel, hour: 10))[0].Id);

        Assert.Single(catalog.GetMatchingEntries(MakeContext(crewIds: new[] { "crew_ch0_first" }, hour: 10)));
        Assert.Equal("bram_only", catalog.GetMatchingEntries(MakeContext(crewIds: new[] { "crew_ch0_first" }, hour: 10))[0].Id);

        Assert.Single(catalog.GetMatchingEntries(MakeContext(hour: 23)));
        Assert.Equal("night_only", catalog.GetMatchingEntries(MakeContext(hour: 23))[0].Id);
    }

    [Fact]
    public void PickNext_AvoidsImmediateRepeats()
    {
        var entries = Enumerable.Range(1, 5).Select(i => new GirlChatEntry
        {
            Id = $"chat_{i}",
            Lines = new() { new DialogueLine { Speaker = "girl", Text = $"대사 {i}" } },
        }).ToList();

        var catalog = new GirlChatCatalog(entries);
        var rng = new Random(42);
        var ctx = MakeContext();

        var firstFive = new HashSet<string>(StringComparer.Ordinal);
        string? prev = null;
        for (int i = 0; i < 5; i++)
        {
            var picked = catalog.PickNext(ctx, rng);
            Assert.NotNull(picked);
            Assert.NotEqual(prev, picked!.Id);
            firstFive.Add(picked.Id);
            prev = picked.Id;
        }
        Assert.Equal(5, firstFive.Count);
    }

    [Fact]
    public void ToPresentation_MarksAsAmbientBubbleWithoutAlertSound()
    {
        var catalog = LoadRealCatalog();
        var entry = catalog.PickNext(MakeContext(), new Random(1));
        Assert.NotNull(entry);

        var pres = catalog.ToPresentation(entry!, elapsedSeconds: 123.4);
        Assert.Equal(NarrativeKind.Bubble, pres.Kind);
        Assert.Equal(DialoguePresentation.Ambient, pres.Presentation);
        Assert.False(pres.PlayAlertSound);
        Assert.StartsWith("casual:", pres.EntryId, StringComparison.Ordinal);
        Assert.NotEmpty(pres.Lines);
    }

    [Fact]
    public void LoadFromJson_RejectsInvalidTokensAndDuplicates()
    {
        string dupJson = """
        {
          "schemaVersion": 1,
          "entries": [
            { "id": "a", "lines": [{ "speaker": "girl", "text": "1" }] },
            { "id": "a", "lines": [{ "speaker": "girl", "text": "2" }] }
          ]
        }
        """;
        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadFromJson(dupJson));

        string badMotionJson = """
        {
          "schemaVersion": 1,
          "entries": [
            { "id": "a", "motionStates": ["flying"], "lines": [{ "speaker": "girl", "text": "1" }] }
          ]
        }
        """;
        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadFromJson(badMotionJson));
    }
}
