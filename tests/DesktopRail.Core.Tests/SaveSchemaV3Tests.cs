using System.Collections;
using System.Reflection;
using System.Text.Json;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Persistence;

namespace DesktopRail.Core.Tests;

/// <summary>세이브 스키마 v3(COMPANION_V2_TECH 1.4·8절) 왕복·이관·정규화·미래 버전 보호.</summary>
public class SaveSchemaV3Tests
{
    private const double Tol = 1e-9;

    // ── 리플렉션 전 속성 왕복(8.2절 2항, #7) ──

    private static CompanionStateSnapshot FullCompanion() => new()
    {
        // 기본값(game_cycle)과 달라야 리플렉션 왕복 검사가 의미가 있다(단위 ② 기본값 변경).
        SkyTimeMode = CompanionStateSnapshot.SkyModeFixedTwilight,
        AutonomousChatterEnabled = false,
        FocusWorkMinutes = 40,
        FocusBreakMinutes = 7,
        DailyStats = new DailyStatsSnapshot
        {
            DateKey = "2026-12-09", KeystrokesToday = 11, FocusSessionsCompleted = 2,
            FocusMinutesToday = 50, StopsToday = 3, DistanceUnitsToday = 2.5,
        },
        UnlockedTrackIds = new() { "musicbox_twilight_waltz" },
        SelectedTrackId = "musicbox_twilight_waltz",
        DiscoveredPostcardIds = new() { "postcard_a" },
        GameTimeHours = 7.25,
        TunedWeatherKind = "fireflies",
        TunedWeatherRemainingSec = 900.0,
        LifetimeStats = new LifetimeStatsSnapshot
        {
            TotalKeystrokes = 123_456, TotalFocusSessions = 4, TotalFocusMinutes = 100,
            TotalTodosCompleted = 3, TotalQuestsCompleted = 2, TotalWeatherTunings = 1,
        },
        TodoItems = new()
        {
            new TodoItemSnapshot("todo_a", "보고서 PPT", true, true, new DateTimeOffset(2026, 12, 9, 1, 2, 3, TimeSpan.Zero)),
        },
        OfferedQuests = new() { new QuestInstanceSnapshot("qi_1", "q_keys", "keystrokes", "offered", 0, 500, 0.0, 600.0) },
        ActiveQuests = new() { new QuestInstanceSnapshot("qi_2", "q_focus", "focusSession", "active", 1, 2, 1200.0, 0.0) },
        QuestSpawnCooldownSec = 321.0,
        UnlockedWeatherModules = new() { "lightRain" },
        UnlockedMilestones = new() { ["focus_1"] = "2026-12-08" },
        UnseenMilestoneIds = new() { "focus_1" },
        ObservedSightingScriptIds = new() { "sighting_a" },
    };

    private static TrainStateSnapshot FullTrain() => new()
    {
        Section = 1, MaxUnlockedSection = 1, CurrentStationIndex = 2, IsFirstStop = false,
        TotalStops = 9, SectionStops = 4, StallCount = 1,
        Coins = 12.5, Gears = 3.5, FuelTank = 10.0, SurplusFuel = 1.5, SurplusGears = 0.5, DistanceProgress = 0.25,
        MotionState = TrainMotionState.StalledOutOfFuel, DwellRemainingSeconds = 1.0, StayOnNextStation = true, ElapsedSeconds = 99.0,
        InnBuffWeightedSum = 2.0, InnBuffWeightedSeconds = 1.5,
        PendingOfflineFuel = 1.0, PendingOfflineGears = 2.0, PendingOfflineCoins = 3.0, PendingOfflineSeconds = 4.0,
        Zones = new() { new ZoneSnapshot(ZoneType.Inn, 2, 2) },
        QueuedCabinZones = new() { ZoneType.Fuel },
        Crew = new() { new CrewMemberSnapshot("crew_a", "브람", CrewKind.Story, true, ZoneType.Inn) },
        LastArrival = new StationArrivalSummary("역", 1.0, 2.0, 0.5, 1.1, 3.0),
        TotalDistanceUnits = 42.5,
        StallElapsedSeconds = 12.0,
        CurrentStallReason = StallReason.WeatherTuner,
        OverloadRemainingSeconds = 30.0,
        PendingTunedWeather = WeatherKind.MeteorShower,
    };

    private static AudioSettingsSnapshot FullAudio() => new(0.3f, true, 0.2f, true, 0.1f, true, true)
    {
        AsmrRailVolume = 0.4f,
        AsmrRainVolume = 0.5f,
        AsmrFireboxVolume = 0.6f,
        AsmrClocktowerVolume = 0.7f,
        AsmrNightWindVolume = 0.8f,
        AsmrRainWeatherLink = false,
    };

    /// <summary>
    /// 표본이 모든 공개 속성을 기본값과 다르게 채웠는지 확인한다. 새 필드를 추가하고 표본을 갱신하지 않으면 여기서 실패해
    /// 왕복 테스트가 새 필드를 덮지 못하는 일을 막는다.
    /// </summary>
    private static void AssertEveryPropertyDiffersFromDefault<T>(T sample, T defaults)
    {
        foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0 || prop.Name == "EqualityContract") continue;
            string a = JsonSerializer.Serialize(prop.GetValue(sample), SnapshotJson.Options);
            string b = JsonSerializer.Serialize(prop.GetValue(defaults), SnapshotJson.Options);
            Assert.True(a != b, $"{typeof(T).Name}.{prop.Name} 표본 값이 기본값과 같습니다. 새 필드면 표본을 갱신하세요.");
        }
    }

    private static void AssertEveryPropertyRoundTrips<T>(T before, T after)
    {
        foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0 || prop.Name == "EqualityContract") continue;
            string a = JsonSerializer.Serialize(prop.GetValue(before), SnapshotJson.Options);
            string b = JsonSerializer.Serialize(prop.GetValue(after), SnapshotJson.Options);
            Assert.True(a == b, $"{typeof(T).Name}.{prop.Name} 왕복 불일치: {a} → {b}");
        }
    }

    [Fact]
    public void ReflectionRoundTrip_PreservesEveryPublicPropertyOfV3Snapshots()
    {
        var companion = FullCompanion();
        var train = FullTrain();
        var audio = FullAudio();
        AssertEveryPropertyDiffersFromDefault(companion, new CompanionStateSnapshot());
        AssertEveryPropertyDiffersFromDefault(train, new TrainStateSnapshot());
        AssertEveryPropertyDiffersFromDefault(audio, new AudioSettingsSnapshot());
        AssertEveryPropertyDiffersFromDefault(FullCompanion().LifetimeStats, new LifetimeStatsSnapshot());

        var save = new SaveGameSnapshot { Train = train, Audio = audio, Companion = companion };
        var loaded = SnapshotJson.Deserialize(SnapshotJson.Serialize(save));

        Assert.Equal(3, loaded.SchemaVersion);
        AssertEveryPropertyRoundTrips(companion, loaded.Companion!);
        AssertEveryPropertyRoundTrips(train, loaded.Train);
        AssertEveryPropertyRoundTrips(audio, loaded.Audio);
    }

    [Fact]
    public void SanitizeCompanion_IsIdempotentAndKeepsFields()
    {
        var c = FullCompanion();
        var once = SnapshotJson.SanitizeCompanion(c);
        var twice = SnapshotJson.SanitizeCompanion(once);
        AssertEveryPropertyRoundTrips(c, once);
        AssertEveryPropertyRoundTrips(once, twice);
    }

    [Fact]
    public void GameSession_CaptureAndRestore_PreservesV3TrainAndCompanionFields()
    {
        var save = new SaveGameSnapshot
        {
            Train = FullTrain() with { MotionState = TrainMotionState.Running },
            Audio = FullAudio(),
            Companion = FullCompanion(),
        };
        var t0 = new DateTimeOffset(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);
        var session = GameSession.FromSnapshot(SnapshotJson.Deserialize(SnapshotJson.Serialize(save)), Array.Empty<DesktopRail.Core.Story.StoryChapterData>());
        var captured = SnapshotJson.Deserialize(SnapshotJson.Serialize(session.CaptureSnapshot(t0)));

        Assert.Equal(42.5, captured.Train.TotalDistanceUnits, Tol);
        Assert.Equal(12.0, captured.Train.StallElapsedSeconds, Tol);
        Assert.Equal(StallReason.WeatherTuner, captured.Train.CurrentStallReason);
        Assert.Equal(30.0, captured.Train.OverloadRemainingSeconds, Tol);
        Assert.Equal(WeatherKind.MeteorShower, captured.Train.PendingTunedWeather);
        Assert.Equal(0.8f, captured.Audio.AsmrNightWindVolume);
        Assert.False(captured.Audio.AsmrRainWeatherLink);

        var c = captured.Companion!;
        Assert.Equal(123_456, c.LifetimeStats.TotalKeystrokes);
        Assert.Equal(2, c.LifetimeStats.TotalQuestsCompleted);
        Assert.Equal(7.25, c.GameTimeHours, Tol);
        Assert.Equal("fireflies", c.TunedWeatherKind);
        Assert.Single(c.TodoItems);
        Assert.Single(c.OfferedQuests);
        Assert.Single(c.ActiveQuests);
        Assert.Equal("2026-12-08", c.UnlockedMilestones["focus_1"]);
        Assert.Equal(new[] { "focus_1" }, c.UnseenMilestoneIds);
        Assert.Equal(new[] { "sighting_a" }, c.ObservedSightingScriptIds);
        Assert.Equal(new[] { "lightRain" }, c.UnlockedWeatherModules);
    }

    // ── 이관(v1/v2 → v3) ──

    /// <summary>단위 1~5(2026-12-08) 빌드가 실제로 쓰던 v2 세이브 형태.</summary>
    private const string RealV2Json = """
    {
      "schemaVersion": 2,
      "savedAtUtc": "2026-12-08T14:00:00+00:00",
      "offlineSinceUtc": null,
      "train": {
        "section": 0, "maxUnlockedSection": 0, "currentStationIndex": 1, "isFirstStop": false,
        "totalStops": 31, "sectionStops": 31, "stallCount": 2,
        "coins": 1520.5, "gears": 33.2, "fuelTank": 280.0, "surplusFuel": 0, "surplusGears": 0,
        "distanceProgress": 0.4, "motionState": "running", "dwellRemainingSeconds": 0, "stayOnNextStation": false,
        "elapsedSeconds": 9000, "innBuffWeightedSum": 10, "innBuffWeightedSeconds": 8,
        "pendingOfflineFuel": 0, "pendingOfflineGears": 0, "pendingOfflineCoins": 0, "pendingOfflineSeconds": 0,
        "zones": [ { "zone": "fuel", "level": 2, "cabins": 1 }, { "zone": "engine", "level": 1, "cabins": 1 },
                   { "zone": "inn", "level": 3, "cabins": 2 }, { "zone": "workshop", "level": 1, "cabins": 1 } ],
        "queuedCabinZones": [ "workshop" ],
        "crew": [ { "id": "crew_ch0_first", "name": "브람", "kind": "story", "isPlacementSettled": true, "assignedZone": "inn" } ],
        "lastArrival": { "stationName": "구름 정거장", "fareEarned": 12.5, "fuelSoldCoins": 0, "occupancyRate": 0.6, "averageInnBuff": 1.1, "gearSoldCoins": 0 }
      },
      "story": { "girlMoodState": "observing", "unlockedEmotionIds": [ "joy" ], "journal": [], "chapterProgress": {} },
      "audio": { "asmrVolume": 0.6, "asmrMuted": false, "bgmVolume": 0.4, "bgmMuted": false, "sfxVolume": 0.7, "sfxMuted": false, "keyClickSfx": true },
      "ui": { "exteriorHeightPercent": 50, "alwaysOnTop": true },
      "companion": {
        "skyTimeMode": "real_time",
        "autonomousChatterEnabled": true,
        "focusWorkMinutes": 25,
        "focusBreakMinutes": 5,
        "dailyStats": { "dateKey": "2026-12-08", "keystrokesToday": 4321, "focusSessionsCompleted": 1, "focusMinutesToday": 25, "stopsToday": 6, "distanceUnitsToday": 6.0 },
        "unlockedTrackIds": [ "musicbox_twilight_waltz" ],
        "selectedTrackId": "musicbox_twilight_waltz",
        "discoveredPostcardIds": [ "postcard_airship_fleet" ]
      }
    }
    """;

    [Fact]
    public void RealV2Save_LoadsAsV3_MapsRealTimeAndSeedsLifetimeFromToday()
    {
        var loaded = SnapshotJson.Deserialize(RealV2Json);
        Assert.Equal(3, loaded.SchemaVersion);
        Assert.Equal(31, loaded.Train.TotalStops);
        Assert.Equal(0.0, loaded.Train.TotalDistanceUnits, Tol); // v2에는 누적 거리가 없었다
        Assert.Equal(StallReason.None, loaded.Train.CurrentStallReason);
        Assert.Null(loaded.Train.PendingTunedWeather);
        Assert.Equal(1.0f, loaded.Audio.AsmrRailVolume);
        Assert.True(loaded.Audio.AsmrRainWeatherLink);
        Assert.True(loaded.Audio.KeyClickSfx);

        var c = loaded.Companion!;
        Assert.Equal(CompanionStateSnapshot.SkyModeGameCycle, c.SkyTimeMode);
        Assert.Equal(CompanionStateSnapshot.DefaultGameTimeHours, c.GameTimeHours, Tol);
        Assert.Equal(4321, c.LifetimeStats.TotalKeystrokes);
        Assert.Equal(1, c.LifetimeStats.TotalFocusSessions);
        Assert.Equal(25, c.LifetimeStats.TotalFocusMinutes);
        Assert.Empty(c.TodoItems);
        Assert.Empty(c.UnlockedMilestones);
        Assert.Equal("musicbox_twilight_waltz", c.SelectedTrackId);

        // 복원 후 다시 저장해도 이관이 두 번 일어나지 않는다(v3 세이브는 오늘 통계를 다시 더하지 않음)
        var again = SnapshotJson.Deserialize(SnapshotJson.Serialize(loaded));
        Assert.Equal(4321, again.Companion!.LifetimeStats.TotalKeystrokes);
    }

    [Fact]
    public void V2SaveThroughRepository_IsNotQuarantined()
    {
        var store = new InMemoryStore();
        store.Files["save.json"] = RealV2Json;
        var repo = new SaveRepository(store);
        var result = repo.Load(DateTimeOffset.UtcNow);
        Assert.Equal(SaveLoadKind.Loaded, result.Kind);
        Assert.Equal(3, result.Snapshot!.SchemaVersion);
        Assert.DoesNotContain(store.Files.Keys, k => k.Contains("corrupt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void V1Save_LoadsAsV3WithDefaults()
    {
        var loaded = SnapshotJson.Deserialize("""{ "schemaVersion": 1, "savedAtUtc": "2026-11-20T00:00:00Z" }""");
        Assert.Equal(3, loaded.SchemaVersion);
        Assert.NotNull(loaded.Companion);
        Assert.Equal(CompanionStateSnapshot.SkyModeGameCycle, loaded.Companion!.SkyTimeMode);
        Assert.Equal(0, loaded.Companion.LifetimeStats.TotalKeystrokes);
    }

    // ── 미래 버전 보호(1.4절 2항) ──

    [Fact]
    public void V4Save_WithUnknownEnumsAndFields_IsFutureSchemaNotCorrupt()
    {
        string v4 = """
        {
          "schemaVersion": 4,
          "train": { "motionState": "teleporting", "zones": [ { "zone": "observatory", "level": 1, "cabins": 1 } ] },
          "story": { "journal": [ { "entryId": "x", "kind": "sightingScript", "lines": [] } ] },
          "brandNewRoot": { "a": 1 }
        }
        """;
        Assert.Throws<NotSupportedException>(() => SnapshotJson.Deserialize(v4));

        var store = new InMemoryStore();
        store.Files["save.json"] = v4;
        var result = new SaveRepository(store).Load(DateTimeOffset.UtcNow);
        Assert.Equal(SaveLoadKind.FutureSchema, result.Kind);
        Assert.Equal(v4, store.Files["save.json"]); // 원본 그대로
    }

    [Fact]
    public void V3Save_UnknownValuesInNewEnumFields_FallBackInsteadOfCorrupt()
    {
        string json = """
        {
          "schemaVersion": 3,
          "train": { "currentStallReason": "solarFlare", "pendingTunedWeather": "solarEclipse" },
          "companion": { "tunedWeatherKind": "solarEclipse", "tunedWeatherRemainingSec": 600 }
        }
        """;
        var loaded = SnapshotJson.Deserialize(json);
        Assert.Equal(StallReason.None, loaded.Train.CurrentStallReason);
        Assert.Null(loaded.Train.PendingTunedWeather);
        // 문자열로 둔 조율 기상은 하위 빌드가 모르는 이름이어도 버리지 않는다
        Assert.Equal("solarEclipse", loaded.Companion!.TunedWeatherKind);
        Assert.Equal(600.0, loaded.Companion.TunedWeatherRemainingSec, Tol);
    }

    [Fact]
    public void V3Save_Unit4WeatherNames_LoadAsKnownKinds()
    {
        // 단위 ④에서 서리눈·황금 증기·여우비가 생겼다. 예열 중 기상도 그대로 읽어야 한다.
        string json = """
        {
          "schemaVersion": 3,
          "train": { "pendingTunedWeather": "frostSnow", "overloadRemainingSeconds": 20 },
          "companion": { "tunedWeatherKind": "goldensteammist", "tunedWeatherRemainingSec": 600 }
        }
        """;
        var loaded = SnapshotJson.Deserialize(json);
        Assert.Equal(DesktopRail.Core.Companion.WeatherKind.FrostSnow, loaded.Train.PendingTunedWeather);
        Assert.True(DesktopRail.Core.Companion.WeatherTunerCatalog.TryParseKind(loaded.Companion!.TunedWeatherKind!, out var kind));
        Assert.Equal(DesktopRail.Core.Companion.WeatherKind.GoldenSteamMist, kind);
        Assert.True(DesktopRail.Core.Companion.WeatherTunerCatalog.TryParseKind("sunshowerSparkle", out var sun));
        Assert.Equal(DesktopRail.Core.Companion.WeatherKind.SunshowerSparkle, sun);
    }

    [Fact]
    public void BrokenJson_IsStillCorrupt()
    {
        Assert.Throws<InvalidDataException>(() => SnapshotJson.Deserialize("{ \"schemaVersion\": 3, "));
    }

    // ── 연료 이관(2.1·8.2절, 단위 ① 조건 2: 버전 조건 없이) ──

    [Fact]
    public void Restore_FuelAboveTankCapacity_MovesExcessToSurplus()
    {
        var probe = TrainSimulation.FromSnapshot(new TrainStateSnapshot());
        double cap = probe.TankCapacity;
        var sim = TrainSimulation.FromSnapshot(new TrainStateSnapshot { FuelTank = cap + 75.0, SurplusFuel = 5.0 });
        Assert.Equal(cap, sim.FuelTank, Tol);
        Assert.Equal(80.0, sim.SurplusFuel, Tol);

        var normal = TrainSimulation.FromSnapshot(new TrainStateSnapshot { FuelTank = cap * 0.5 });
        Assert.Equal(cap * 0.5, normal.FuelTank, Tol);
        Assert.Equal(0.0, normal.SurplusFuel, Tol);
    }

    [Fact]
    public void TotalDistanceUnits_AccumulatesWhileRunningAndAcrossStations()
    {
        var sim = new TrainSimulation();
        sim.SetFuelTank(sim.TankCapacity);
        var buffs = new[] { 1.0, 1.0, 1.0, 1.0 };
        sim.Tick(600.0, buffs); // 첫 역 도착(4분) + 정차 + 다음 구간 일부
        Assert.True(sim.TotalStops >= 1);
        Assert.True(sim.TotalDistanceUnits > EconomyRules.FirstStopDistance - 1e-6);
        double before = sim.TotalDistanceUnits;
        var restored = TrainSimulation.FromSnapshot(sim.CaptureSnapshot());
        Assert.Equal(before, restored.TotalDistanceUnits, Tol);
    }

    // ── 정규화 상한(8.2절 4항) ──

    [Fact]
    public void SanitizeCompanion_ClampsAndCleansV3Fields()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var dirty = new CompanionStateSnapshot
        {
            SkyTimeMode = "REAL_TIME",
            GameTimeHours = 25.5,
            TunedWeatherKind = "clear",
            TunedWeatherRemainingSec = 500,
            LifetimeStats = new LifetimeStatsSnapshot { TotalKeystrokes = -5, TotalTodosCompleted = -1 },
            TodoItems = new()
            {
                new TodoItemSnapshot("a", "  첫\n메모\u0007  ", false, false, now),
                new TodoItemSnapshot("a", "중복 아이디", false, false, now),
                new TodoItemSnapshot("b", new string('가', 40), true, false, now),
                new TodoItemSnapshot("c", "   ", false, false, now),
                null!,
                new TodoItemSnapshot("d", "넷", false, false, now),
                new TodoItemSnapshot("e", "다섯", false, false, now),
                new TodoItemSnapshot("f", "여섯", false, false, now),
                new TodoItemSnapshot("g", "일곱", false, false, now),
                new TodoItemSnapshot("h", "여덟", false, false, now),
                new TodoItemSnapshot("i", "아홉", false, false, now),
                new TodoItemSnapshot("j", "열", false, false, now),
                new TodoItemSnapshot("k", "열하나", false, false, now),
                new TodoItemSnapshot("l", "열둘", false, false, now),
            },
            OfferedQuests = Enumerable.Range(0, 5)
                .Select(i => new QuestInstanceSnapshot($"o{i}", "q", "keystrokes", "offered", 0, 10, 0, 9999)).ToList(),
            ActiveQuests = new()
            {
                new QuestInstanceSnapshot("x", "q", "keystrokes", "active", 50, 10, 99_999, 0),
                new QuestInstanceSnapshot("x", "q", "keystrokes", "active", 1, 10, 10, 0),
                new QuestInstanceSnapshot("y", "q", "keystrokes", "active", -3, 0, double.NaN, 0),
            },
            UnlockedMilestones = new() { ["focus_1"] = "2026-12-01", ["focus_5"] = "nope", [" "] = "2026-12-01" },
            UnseenMilestoneIds = new() { "focus_1", "focus_5", "focus_1" },
        };

        var c = SnapshotJson.SanitizeCompanion(dirty);
        Assert.Equal(CompanionStateSnapshot.SkyModeGameCycle, c.SkyTimeMode);
        Assert.Equal(1.5, c.GameTimeHours, Tol);
        Assert.Null(c.TunedWeatherKind); // Clear는 조율 기상이 아니다
        Assert.Equal(0.0, c.TunedWeatherRemainingSec, Tol);
        Assert.Equal(0, c.LifetimeStats.TotalKeystrokes);
        Assert.Equal(0, c.LifetimeStats.TotalTodosCompleted);

        Assert.Equal(TodoMemoStore.MaxItems, c.TodoItems.Count);
        Assert.Equal(new[] { "a", "b", "d", "e", "f", "g", "h", "i", "j", "k" }, c.TodoItems.Select(t => t.Id));
        Assert.Equal("첫 메모", c.TodoItems[0].Text);
        Assert.Equal(TodoMemoStore.MaxTextLength, c.TodoItems[1].Text.Length);
        Assert.True(c.TodoItems[1].WasEverCompleted); // 완료 상태면 WasEverCompleted도 참

        Assert.Equal(QuestInstanceSnapshot.MaxOffered, c.OfferedQuests.Count);
        Assert.All(c.OfferedQuests, q => Assert.Equal(QuestInstanceSnapshot.MaxOfferSeconds, q.OfferRemainingSeconds, Tol));
        Assert.Equal(2, c.ActiveQuests.Count);
        Assert.Equal(10, c.ActiveQuests[0].Current);
        Assert.Equal(QuestInstanceSnapshot.MaxDurationSeconds, c.ActiveQuests[0].RemainingSeconds, Tol);
        Assert.Equal(0, c.ActiveQuests[1].Current);
        Assert.Equal(1, c.ActiveQuests[1].Target);
        Assert.Equal(0.0, c.ActiveQuests[1].RemainingSeconds, Tol);

        Assert.Equal(new[] { "focus_1" }, c.UnlockedMilestones.Keys);
        Assert.Equal(new[] { "focus_1" }, c.UnseenMilestoneIds);
    }

    [Theory]
    [InlineData(-1.0, 23.0)]
    [InlineData(24.0, 0.0)]
    [InlineData(48.25, 0.25)]
    [InlineData(double.NaN, CompanionStateSnapshot.DefaultGameTimeHours)]
    public void WrapGameHours_WrapsIntoDay(double input, double expected) =>
        Assert.Equal(expected, SnapshotJson.WrapGameHours(input), Tol);

    [Fact]
    public void SanitizeAudio_ClampsAsmrLayerVolumes()
    {
        var save = new SaveGameSnapshot
        {
            Audio = new AudioSettingsSnapshot { AsmrRailVolume = 3f, AsmrRainVolume = -1f, AsmrFireboxVolume = float.NaN },
        };
        var a = SnapshotJson.Deserialize(SnapshotJson.Serialize(save)).Audio;
        Assert.Equal(1f, a.AsmrRailVolume);
        Assert.Equal(0f, a.AsmrRainVolume);
        Assert.Equal(0f, a.AsmrFireboxVolume);
    }

    private sealed class InMemoryStore : ISaveStore
    {
        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
        public bool Exists(string name) => Files.ContainsKey(name);
        public string? ReadText(string name) => Files.TryGetValue(name, out var t) ? t : null;
        public void WriteAtomic(string name, string text) => Files[name] = text;
        public void Quarantine(string name, string newName)
        {
            if (Files.Remove(name, out var t)) Files[newName] = t;
        }
    }
}
