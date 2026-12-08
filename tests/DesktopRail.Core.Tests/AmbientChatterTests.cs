using DesktopRail.Core;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public class AmbientChatterTests
{
    private static GirlChatCatalog LoadRealAmbientCatalog()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "ambient_chatter.json");
        Assert.True(File.Exists(path), $"ambient_chatter.json이 출력 경로에 없습니다: {path}");
        return GirlChatCatalog.LoadAmbientFromFile(path);
    }

    private static GirlChatContext MakeContext(
        string girlState = "joy_unlocked",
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
    public void AmbientChatterJson_ValidatesSchemaCrewIdsAndTriggers()
    {
        var catalog = LoadRealAmbientCatalog();
        Assert.True(catalog.Entries.Count >= 20, "자율 미니 잡담 풀이 너무 적습니다.");

        // story_ch0.json의 실제 승무원 ID 집합과 교차 검증
        string storyPath = Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");
        var chapter = StoryScriptLoader.LoadFromJson(File.ReadAllText(storyPath));
        var validCrewIds = chapter.CrewDefs.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var entry in catalog.Entries)
        {
            Assert.InRange(entry.Lines.Count, 1, 2);
            foreach (string crewId in entry.RequiredCrewIds)
                Assert.Contains(crewId, validCrewIds);
        }

        var fullCrewCtx = MakeContext(crewIds: validCrewIds);
        foreach (string trig in new[] { "interval", "keystrokes_1000", "focus_completed", "weather_start" })
        {
            var singleLineMatches = catalog.GetMatchingEntries(fullCrewCtx, triggerFilter: trig, maxAllowedLines: 1);
            Assert.NotEmpty(singleLineMatches);
        }

        // 확대 뷰 전용 2줄 대사도 존재해야 함
        var allInterval = catalog.GetMatchingEntries(fullCrewCtx, triggerFilter: "interval", maxAllowedLines: 2);
        Assert.Contains(allInterval, e => e.Lines.Count == 2);
    }

    [Fact]
    public void LoadAmbientFromJson_RejectsCrewLineWithoutRequiredCrewIds()
    {
        string badJson = """
        {
          "schemaVersion": 1,
          "entries": [
            {
              "id": "bad_crew",
              "trigger": "interval",
              "maxLines": 1,
              "lines": [
                { "speaker": "crew", "speakerName": "브람", "text": "승무원 조건 누락!" }
              ]
            }
          ]
        }
        """;

        Assert.Throws<InvalidDataException>(() => GirlChatCatalog.LoadAmbientFromJson(badJson));
    }

    [Fact]
    public void Scheduler_RespectsGateToggleAndAmbientBudget()
    {
        var catalog = LoadRealAmbientCatalog();
        var scheduler = new AmbientChatterScheduler(catalog, new Random(42));
        var ctx = MakeContext(crewIds: new[] { "crew_ch0_first", "crew_ch0_mid", "crew_ch0_joy" });
        double lastAmbient = 0.0;

        // 1) CompanionGate 미해금이면 절대 발동하지 않음
        scheduler.RequestTrigger("weather_start");
        bool firedLocked = scheduler.Update(
            deltaSeconds: 1.0, nowSeconds: 200.0, ref lastAmbient,
            isCompanionUnlocked: false, autonomousEnabled: true,
            isAway: false, isInGarage: false, isCompactOrMinimized: false,
            isCutsceneActive: false, isAnyBubbleOpen: false,
            allowTwoLines: false, keystrokesToday: 0, ctx: ctx, rng: new Random(1));
        Assert.False(firedLocked);
        Assert.False(scheduler.IsActive);

        // 2) 비활성 토글이면 발동하지 않음
        bool firedDisabled = scheduler.Update(
            deltaSeconds: 1.0, nowSeconds: 200.0, ref lastAmbient,
            isCompanionUnlocked: true, autonomousEnabled: false,
            isAway: false, isInGarage: false, isCompactOrMinimized: false,
            isCutsceneActive: false, isAnyBubbleOpen: false,
            allowTwoLines: false, keystrokesToday: 0, ctx: ctx, rng: new Random(1));
        Assert.False(firedDisabled);

        // 3) 90초 예산 미충족(now - lastAmbient < 90)이면 차단
        lastAmbient = 150.0;
        bool firedBudget = scheduler.Update(
            deltaSeconds: 1.0, nowSeconds: 200.0, ref lastAmbient,
            isCompanionUnlocked: true, autonomousEnabled: true,
            isAway: false, isInGarage: false, isCompactOrMinimized: false,
            isCutsceneActive: false, isAnyBubbleOpen: false,
            allowTwoLines: false, keystrokesToday: 0, ctx: ctx, rng: new Random(1));
        Assert.False(firedBudget);

        // 4) 예산 충족 시 예약 트리거 발동 및 lastAmbient 갱신
        bool firedOk = scheduler.Update(
            deltaSeconds: 1.0, nowSeconds: 250.0, ref lastAmbient,
            isCompanionUnlocked: true, autonomousEnabled: true,
            isAway: false, isInGarage: false, isCompactOrMinimized: false,
            isCutsceneActive: false, isAnyBubbleOpen: false,
            allowTwoLines: false, keystrokesToday: 0, ctx: ctx, rng: new Random(1));
        Assert.True(firedOk);
        Assert.True(scheduler.IsActive);
        Assert.Equal(250.0, lastAmbient);
        Assert.Single(scheduler.ActiveEntry!.Lines); // 일반 뷰는 1줄만

        // 5) 7초 경과 후 자동 페이드아웃 종료
        scheduler.Update(3.5, 253.5, ref lastAmbient, true, true, false, false, false, false, false, false, 0, ctx);
        Assert.True(scheduler.IsActive);
        Assert.Equal(1f, scheduler.FadeAlpha);
        scheduler.Update(3.6, 257.1, ref lastAmbient, true, true, false, false, false, false, false, false, 0, ctx);
        Assert.False(scheduler.IsActive);
    }

    [Fact]
    public void Scheduler_NormalViewRestrictsToSingleLine_ExpandedAllowsTwoLines()
    {
        string json = """
        {
          "schemaVersion": 1,
          "entries": [
            {
              "id": "two_line_only",
              "trigger": "weather_start",
              "maxLines": 2,
              "lines": [
                { "speaker": "girl", "mood": "smile", "text": "첫째 줄" },
                { "speaker": "scientist", "mood": "warm", "text": "둘째 줄" }
              ]
            }
          ]
        }
        """;
        var catalog = GirlChatCatalog.LoadAmbientFromJson(json);
        var scheduler = new AmbientChatterScheduler(catalog, new Random(7));
        var ctx = MakeContext();
        double lastAmbient = 0.0;

        // 일반 뷰(allowTwoLines=false)에서는 2줄 대사가 선택되지 않음
        scheduler.RequestTrigger("weather_start");
        bool normalFired = scheduler.Update(1.0, 200.0, ref lastAmbient, true, true, false, false, false, false, false, allowTwoLines: false, 0, ctx, new Random(1));
        Assert.False(normalFired);

        // 확대 뷰(allowTwoLines=true)에서는 2줄 대사가 선택되고 3.5초 뒤 2번째 줄로 전환
        scheduler.RequestTrigger("weather_start");
        bool expandedFired = scheduler.Update(1.0, 201.0, ref lastAmbient, true, true, false, false, false, false, false, allowTwoLines: true, 0, ctx, new Random(1));
        Assert.True(expandedFired);
        Assert.Equal(0, scheduler.ActiveLineIndex);

        scheduler.Update(3.6, 204.6, ref lastAmbient, true, true, false, false, false, false, false, allowTwoLines: true, 0, ctx, new Random(1));
        Assert.Equal(1, scheduler.ActiveLineIndex);
    }

    [Fact]
    public void Scheduler_Keystrokes1000Milestone_TriggersChatterAndDismissesWhenBlocked()
    {
        var catalog = LoadRealAmbientCatalog();
        var scheduler = new AmbientChatterScheduler(catalog, new Random(11));
        var ctx = MakeContext();
        double lastAmbient = 0.0;

        // 최초 기준선(500타) 동기화
        scheduler.Update(0.5, 10.0, ref lastAmbient, true, true, false, false, false, false, false, false, keystrokesToday: 500, ctx: ctx);
        Assert.False(scheduler.IsActive);

        // 1,000타 돌파 시 keystrokes_1000 트리거 발동
        bool fired = scheduler.Update(0.5, 120.0, ref lastAmbient, true, true, false, false, false, false, false, false, keystrokesToday: 1005, ctx: ctx, rng: new Random(3));
        Assert.True(fired);
        Assert.Equal("keystrokes_1000", scheduler.ActiveEntry!.Trigger);

        // 큰 말풍선이 열리면 즉시 닫힘
        scheduler.Update(0.5, 120.5, ref lastAmbient, true, true, false, false, false, false, isAnyBubbleOpen: true, false, keystrokesToday: 1005, ctx: ctx);
        Assert.False(scheduler.IsActive);
    }
}
