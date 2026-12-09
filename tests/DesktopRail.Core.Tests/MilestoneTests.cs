using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>승차권 스탬프 14종(COMPANION_V2_TECH 7.2절).</summary>
public class MilestoneTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);

    private static MilestoneCatalog LoadReal()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "milestones.json");
        Assert.True(File.Exists(path), $"milestones.json이 출력 경로에 없습니다: {path}");
        return MilestoneCatalog.LoadFromFile(path);
    }

    private static GameSession NewSession(MilestoneCatalog catalog)
    {
        var s = new GameSession(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);
        s.AttachMilestones(catalog, T0);
        return s;
    }

    [Trait("Category", "Data")]
    [Fact]
    public void MilestonesJson_Has14WithDesignedIdsGatesAndThresholds()
    {
        var catalog = LoadReal();
        var expected = new (string Id, string Gate, string Metric, long Threshold)[]
        {
            ("focus_1", "core", "focus_sessions", 1),
            ("focus_5", "core", "focus_sessions", 5),
            ("focus_15", "core", "focus_sessions", 15),
            ("focus_30", "core", "focus_sessions", 30),
            ("keys_10k", "core", "keystrokes", 10_000),
            ("keys_50k", "core", "keystrokes", 50_000),
            ("keys_150k", "core", "keystrokes", 150_000),
            ("todo_1", "core", "todos_completed", 1),
            ("todo_10", "core", "todos_completed", 10),
            ("weather_1", "weather", "weather_tunings", 1),
            ("quest_1", "quest", "quests_completed", 1),
            ("quest_5", "quest", "quests_completed", 5),
            ("postcards_4", "variant", "postcards_collected", 4),
            ("postcards_all", "variant", "postcards_collected", 9),
        };
        Assert.Equal(14, catalog.Entries.Count);
        foreach (var (id, gate, metric, threshold) in expected)
        {
            var m = catalog.FindById(id);
            Assert.NotNull(m);
            Assert.Equal(gate, m!.FeatureGate);
            Assert.Equal(metric, m.Metric);
            Assert.Equal(threshold, m.Threshold);
            Assert.False(string.IsNullOrWhiteSpace(m.Title));
            Assert.InRange(m.Episode.Count, 1, MilestoneCatalog.MaxEpisodeLines);
        }
        // 단위 ④ 풍경 변종 개방으로 core 9종 + weather_1 + quest_1·quest_5 + postcards_4·postcards_all = 14종 전체
        Assert.Equal(14, catalog.Entries.Count(m => MilestoneCatalog.IsGateOpen(m)));
    }

    [Fact]
    public void Validate_RejectsUnknownGateMetricAndDuplicates()
    {
        string Make(string body) => "{ \"schemaVersion\": 1, \"milestones\": [" + body + "] }";
        const string ok = """{ "id": "a", "featureGate": "core", "title": "t", "metric": "keystrokes", "threshold": 1, "episode": [ { "speaker": "girl", "text": "x" } ] }""";
        MilestoneCatalog.LoadFromJson(Make(ok));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(Make(ok + "," + ok)));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(Make(ok.Replace("\"core\"", "\"bogus\""))));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(Make(ok.Replace("\"keystrokes\"", "\"jumps\""))));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(Make(ok.Replace("\"threshold\": 1", "\"threshold\": 0"))));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(Make(ok.Replace("[ { \"speaker\": \"girl\", \"text\": \"x\" } ]", "[]"))));
    }

    private static string BeforeJoyJson(string gate, string beforeJoyLines) =>
        "{ \"schemaVersion\": 1, \"milestones\": [ { \"id\": \"a\", \"featureGate\": \"" + gate + "\", \"title\": \"t\", \"metric\": \"keystrokes\", \"threshold\": 1, " +
        "\"episode\": [ { \"speaker\": \"girl\", \"mood\": \"smile\", \"text\": \"after\" } ], \"episodeBeforeJoy\": [" + beforeJoyLines + "] } ] }";

    private static string BjLine(string speaker, string? mood, string text = "x") =>
        mood is null
            ? "{ \"speaker\": \"" + speaker + "\", \"text\": \"" + text + "\" }"
            : "{ \"speaker\": \"" + speaker + "\", \"mood\": \"" + mood + "\", \"text\": \"" + text + "\" }";

    private static string BjLines(params string[] lines) => string.Join(",", lines);

    [Fact]
    public void EpisodeBeforeJoy_IsShownOnlyBeforeJoyUnlock()
    {
        var catalog = MilestoneCatalog.LoadFromJson(BeforeJoyJson("core",
            BjLines(BjLine("girl", "neutral", "before1"), BjLine("scientist", "cynical", "before2"), BjLine("girl", "smile", "before3"))));
        var m = catalog.FindById("a")!;
        Assert.Equal(new[] { "before1", "before2", "before3" }, m.EpisodeFor(joyUnlocked: false).Select(l => l.Text));
        Assert.Equal(new[] { "after" }, m.EpisodeFor(joyUnlocked: true).Select(l => l.Text));

        // 해금 전 말투판이 없으면 해금 전에도 기본 에피소드
        const string plain = """{ "schemaVersion": 1, "milestones": [ { "id": "b", "featureGate": "core", "title": "t", "metric": "keystrokes", "threshold": 1, "episode": [ { "speaker": "girl", "text": "after" } ] } ] }""";
        var p = MilestoneCatalog.LoadFromJson(plain).FindById("b")!;
        Assert.Null(p.EpisodeBeforeJoy);
        Assert.Equal(new[] { "after" }, p.EpisodeFor(joyUnlocked: false).Select(l => l.Text));
    }

    [Fact]
    public void EpisodeBeforeJoy_ValidatesGateLineCountSpeakerAndMood()
    {
        string three = BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral"), BjLine("scientist", "warm"));
        MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", three));
        MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(Enumerable.Repeat(BjLine("girl", "smile"), 6).ToArray())));

        // core 게이트에만 허용
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("weather", three)));
        // 3~6줄(빈 목록 포함)
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", "")));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral")))));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(Enumerable.Repeat(BjLine("girl", "neutral"), 7).ToArray()))));
        // 화자는 girl·scientist만
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral"), BjLine("narrator", "neutral")))));
        // girl은 neutral·smile, scientist는 warm·cynical, mood 생략 불가
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral"), BjLine("girl", "warm")))));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral"), BjLine("scientist", "smile")))));
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral"), BjLine("girl", null)))));
        // 빈 본문
        Assert.Throws<InvalidDataException>(() => MilestoneCatalog.LoadFromJson(BeforeJoyJson("core", BjLines(BjLine("girl", "neutral"), BjLine("girl", "neutral"), BjLine("girl", "neutral", " ")))));
    }

    [Fact]
    public void RuntimeProgress_GrantsWithEventAndUnseenBadge()
    {
        var s = NewSession(LoadReal());
        var fired = new List<string>();
        s.MilestoneUnlocked += m => fired.Add(m.Id);

        s.RecordDailyKeystrokes(9_999, T0);
        Assert.Empty(fired);
        s.RecordDailyKeystrokes(1, T0);
        Assert.Equal(new[] { "keys_10k" }, fired);
        Assert.Equal("2026-12-09", s.CompanionSettings.UnlockedMilestones["keys_10k"][..10]);
        Assert.Equal(1, s.UnseenMilestoneCount);

        s.AddTodo("메일", T0);
        s.SetTodoCompleted(s.TodoItems[0].Id, true, T0);
        s.SetTodoCompleted(s.TodoItems[0].Id, false, T0);
        s.SetTodoCompleted(s.TodoItems[0].Id, true, T0);
        Assert.Equal(new[] { "keys_10k", "todo_1" }, fired); // 토글을 반복해도 한 번만

        s.MarkMilestonesSeen();
        Assert.Equal(0, s.UnseenMilestoneCount);
        Assert.Equal(2, s.CompanionSettings.UnlockedMilestones.Count);
    }

    [Fact]
    public void AllFeatureGates_AreOpenFourteenOfFourteen()
    {
        var catalog = LoadReal();
        Assert.Equal(14, catalog.Entries.Count);
        Assert.All(catalog.Entries, m => Assert.True(MilestoneCatalog.IsGateOpen(m), m.Id));
        Assert.Contains(MilestoneCatalog.GateVariant, MilestoneCatalog.OpenFeatureGates);
    }

    [Fact]
    public void PostcardStamps_GrantAtFourAndNineButNotBefore()
    {
        var s = NewSession(LoadReal());
        var all = PostcardCatalog.All;
        for (int i = 0; i < 3; i++) s.DiscoverPostcard(all[i].Id);
        Assert.DoesNotContain("postcards_4", s.CompanionSettings.UnlockedMilestones.Keys);

        s.DiscoverPostcard(all[3].Id);
        Assert.Contains("postcards_4", s.CompanionSettings.UnlockedMilestones.Keys);
        Assert.DoesNotContain("postcards_all", s.CompanionSettings.UnlockedMilestones.Keys);

        for (int i = 4; i < all.Length - 1; i++) s.DiscoverPostcard(all[i].Id);
        Assert.DoesNotContain("postcards_all", s.CompanionSettings.UnlockedMilestones.Keys); // 8장
        s.DiscoverPostcard(all[^1].Id);
        Assert.Contains("postcards_all", s.CompanionSettings.UnlockedMilestones.Keys);
        // weather_1은 조율 0회라 아직 받지 않는다(해금 판정은 WeatherTunerAndStallTests).
        Assert.DoesNotContain("weather_1", s.CompanionSettings.UnlockedMilestones.Keys);
    }

    [Fact]
    public void V2ToV3Migration_GrantsAlreadySatisfiedSilently()
    {
        string v2 = """
        {
          "schemaVersion": 2,
          "savedAtUtc": "2026-12-09T02:00:00+00:00",
          "companion": {
            "dailyStats": { "dateKey": "2026-12-09", "keystrokesToday": 12000, "focusSessionsCompleted": 5, "focusMinutesToday": 125 }
          }
        }
        """;
        var (s, _) = GameSession.LoadAndSettle(SnapshotJson.Deserialize(v2), Array.Empty<StoryChapterData>(), T0);
        var fired = new List<string>();
        s.MilestoneUnlocked += m => fired.Add(m.Id);
        s.AttachMilestones(LoadReal(), T0);

        Assert.Empty(fired); // 에피소드 알림 폭주 없음
        Assert.Equal(0, s.UnseenMilestoneCount);
        var got = s.CompanionSettings.UnlockedMilestones.Keys.OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "focus_1", "focus_5", "keys_10k" }, got);

        // 이후 실행 중 달성은 정상 알림
        s.RecordDailyKeystrokes(40_000, T0);
        Assert.Equal(new[] { "keys_50k" }, fired);
    }
}
