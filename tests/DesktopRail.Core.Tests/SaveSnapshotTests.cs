using DesktopRail.Core;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

public class SaveSnapshotTests
{
    private const double Tol = 1e-6;
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static StoryChapterData LoadChapter0()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");
        return StoryScriptLoader.LoadFromJson(File.ReadAllText(path));
    }

    [Fact]
    public void SaveGameSnapshot_JsonRoundTripPreservesStateAndUsesStringEnums()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        session.Start();

        session.Simulation.GrantResources(50_000_000, 500_000);
        for (int i = 0; i < 9; i++) Assert.True(session.Simulation.TryUpgrade(ZoneType.Inn));
        session.Advance(241.0, new[] { 1.2, 1.1, 1.3, 1.0 }); // 첫 역 도착(정차 중)
        Assert.True(session.Simulation.TryAddCabin(ZoneType.Inn)); // 정차 중 선실 증설
        session.Advance(96.0, new[] { 1.2, 1.1, 1.3, 1.0 }); // 출발 + 부분 주행 + 여관 버프 누적
        Assert.True(session.Simulation.AddCrew("crew_ch0_first", "브람"));
        session.Simulation.ApplyOffline(1800.0); // 미수령 오프라인 보상 보존

        var savedAt = new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
        var snap = session.CaptureSnapshot(savedAt);
        string json = SnapshotJson.Serialize(snap);

        // M5: camelCase 및 문자열 열거형 직렬화 확인
        Assert.Contains("\"schemaVersion\": 3", json);
        Assert.Contains("\"motionState\": \"running\"", json);
        Assert.Contains("\"zone\": \"inn\"", json);
        Assert.Contains("\"kind\": \"story\"", json);

        var loadedSnap = SnapshotJson.Deserialize(json);
        var restored = GameSession.FromSnapshot(loadedSnap, new[] { ch0 });

        // M-2: 정상 주행 세이브(OfflineSinceUtc == null)는 FromSnapshot 직후 IsInGarage == false
        Assert.False(restored.IsInGarage);

        // 테스트 공백 #3: Train + Story 핵심 필드 전체 왕복 검증
        Assert.Equal(session.Simulation.Coins, restored.Simulation.Coins, Tol);
        Assert.Equal(session.Simulation.Gears, restored.Simulation.Gears, Tol);
        Assert.Equal(session.Simulation.FuelTank, restored.Simulation.FuelTank, Tol);
        Assert.Equal(session.Simulation.DistanceProgress, restored.Simulation.DistanceProgress, Tol);
        Assert.Equal(session.Simulation.SectionStops, restored.Simulation.SectionStops);
        Assert.Equal(session.Simulation.MotionState, restored.Simulation.MotionState);
        Assert.Equal(session.Simulation.TotalVisualCarCount, restored.Simulation.TotalVisualCarCount);
        Assert.Equal(session.Simulation.TotalCabinCount, restored.Simulation.TotalCabinCount);
        Assert.Equal(session.Simulation.ZoneOf(ZoneType.Inn).Level, restored.Simulation.ZoneOf(ZoneType.Inn).Level);
        Assert.Equal(session.Simulation.ZoneOf(ZoneType.Inn).Cabins, restored.Simulation.ZoneOf(ZoneType.Inn).Cabins);
        Assert.Equal(session.Simulation.Crew.Count, restored.Simulation.Crew.Count);
        Assert.Equal(session.Simulation.Crew[0].AssignedZone, restored.Simulation.Crew[0].AssignedZone);
        Assert.Equal(session.Simulation.PendingOfflineFuel, restored.Simulation.PendingOfflineFuel, Tol);

        Assert.Equal(session.Story.Journal.Count, restored.Story.Journal.Count);
        Assert.Equal(session.Story.Flags.OrderBy(x => x), restored.Story.Flags.OrderBy(x => x));
        Assert.Equal(session.Story.FiredEventIds.OrderBy(x => x), restored.Story.FiredEventIds.OrderBy(x => x));
        Assert.Equal(session.Story.PendingCutsceneIds, restored.Story.PendingCutsceneIds);
        Assert.Equal(session.Story.GetActiveStory(0), restored.Story.GetActiveStory(0));
        Assert.Equal(
            session.Story.CaptureSnapshot().LastAlertElapsedSeconds,
            restored.Story.CaptureSnapshot().LastAlertElapsedSeconds,
            Tol);

        // 복원 후 30분 추가 Tick 결과가 원본과 완전히 동일함 확인
        session.Advance(1800.0, NoBuff);
        restored.Advance(1800.0, NoBuff);
        Assert.Equal(session.Simulation.Coins, restored.Simulation.Coins, 1e-4);
        Assert.Equal(session.Simulation.Gears, restored.Simulation.Gears, 1e-4);
        Assert.Equal(session.Simulation.TotalStops, restored.Simulation.TotalStops);
    }

    [Fact]
    public void SnapshotJson_SanitizesNonFiniteValuesJournalAndUiHeight()
    {
        var dirty = new SaveGameSnapshot
        {
            SchemaVersion = 1,
            Train = new TrainStateSnapshot
            {
                Coins = double.NaN,
                Gears = double.PositiveInfinity,
                FuelTank = -50.0,
            },
            Story = new StoryStateSnapshot
            {
                LastAlertElapsedSeconds = double.NegativeInfinity,
                Journal = new()
                {
                    new JournalEntry("j1", "s1", NarrativeKind.Bubble, "t", new(), double.NaN, false),
                },
            },
            Audio = new AudioSettingsSnapshot(AsmrVolume: float.NaN, BgmVolume: 2.5f),
            Ui = new UiSettingsSnapshot(ExteriorHeightPercent: 47),
        };

        string json = SnapshotJson.Serialize(dirty);
        var parsed = SnapshotJson.Deserialize(json);
        Assert.Equal(0.0, parsed.Train.Coins, Tol);
        Assert.Equal(0.0, parsed.Train.Gears, Tol);
        Assert.Equal(StoryStateSnapshot.DefaultLastAlertElapsedSeconds, parsed.Story.LastAlertElapsedSeconds, Tol);
        Assert.Equal(0.0, parsed.Story.Journal[0].OccurredAtElapsedSeconds, Tol);
        Assert.InRange(parsed.Audio.AsmrVolume, 0f, 1f);
        Assert.Equal(1f, parsed.Audio.BgmVolume);
        Assert.Equal(45, parsed.Ui.ExteriorHeightPercent); // L-5: 5% 간격 스냅
    }

    [Fact]
    public void CorruptSaveWithNullSubObjectsAndNullListItems_DeserializesAndRestoresSafely()
    {
        var ch0 = LoadChapter0();

        // M-1: train/story null 및 리스트 null 항목이 크래시 없이 안전 복원되어야 한다
        string nullSubObjects = """{ "schemaVersion": 1, "train": null, "story": null, "audio": null, "ui": null }""";
        var s1 = SnapshotJson.Deserialize(nullSubObjects);
        var g1 = GameSession.FromSnapshot(s1, new[] { ch0 });
        Assert.Equal(4, g1.Simulation.TotalVisualCarCount);
        Assert.False(g1.IsInGarage);

        string nullItems = """
        {
          "schemaVersion": 1,
          "train": { "zones": [null], "crew": [null] },
          "story": {
            "firedEventIds": [null, ""],
            "journal": [null],
            "chapterProgress": { "ch0": null }
          },
          "audio": { "asmrVolume": 9.0, "bgmVolume": -2.0 },
          "ui": { "exteriorHeightPercent": 53 }
        }
        """;
        var s2 = SnapshotJson.Deserialize(nullItems);
        var g2 = GameSession.FromSnapshot(s2, new[] { ch0 });
        Assert.Equal(4, g2.Simulation.TotalVisualCarCount);
        Assert.Empty(g2.Simulation.Crew);
        Assert.Empty(g2.Story.Journal);
        Assert.Equal(1f, s2.Audio.AsmrVolume);
        Assert.Equal(0f, s2.Audio.BgmVolume);
    }

    [Fact]
    public void SettleOffline_AutoClaimsPriorUnclaimedRewardsAndHandlesNegativeElapsedAndLoadAndSettle()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        var t0 = new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

        // M-5: 첫 12시간 오프라인 정산 후 미수령 상태로 방치
        session.EnterOffline(t0);
        var first = session.SettleOffline(t0.AddHours(12));
        Assert.Equal(12 * 3600.0, first.AppliedSeconds, Tol);
        Assert.True(session.Simulation.HasPendingOfflineRewards);
        double gearsBeforeSecond = session.Simulation.Gears;

        // 다음 12시간 오프라인 정산: 이전 미수령분 자동 수령 후 새 12시간 정상 정산(0으로 잠기지 않음)
        session.EnterOffline(t0.AddHours(12));
        var second = session.SettleOffline(t0.AddHours(24));
        Assert.Equal(12 * 3600.0, second.AppliedSeconds, Tol);
        double expectedOfflineGears = EconomyRules.GearsPerMin * 720.0 * EconomyRules.OfflineProductionRate;
        Assert.True(session.Simulation.Gears > gearsBeforeSecond); // 이전 오프라인 톱니 자동 수령 확인
        Assert.Equal(expectedOfflineGears, session.Simulation.PendingOfflineGears, Tol);

        // 시계 역행(음수 경과): 보상 0이지만 OfflineSinceUtc는 정상 null 초기화되어 차고 고착 방지
        session.EnterOffline(t0.AddHours(25));
        var neg = session.SettleOffline(t0.AddHours(24));
        Assert.Equal(0.0, neg.AppliedSeconds, Tol);
        Assert.Null(session.OfflineSinceUtc);
        Assert.False(session.IsInGarage);

        // M-2 & 오너 결정 4: LoadAndSettle — 5분 미만은 자동 수령, 5분 이상은 배지 대기(수령함 유지)
        var baseSnap = GameSession.CreateNew(ch0).CaptureSnapshot(t0);
        var (shortSession, shortSettle) = GameSession.LoadAndSettle(baseSnap, new[] { ch0 }, t0.AddMinutes(3));
        Assert.Equal(180.0, shortSettle.AppliedSeconds, Tol);
        Assert.False(shortSession.IsInGarage);
        Assert.False(shortSession.Simulation.HasPendingOfflineRewards); // 5분 미만 자동 수령
        Assert.True(shortSession.Simulation.Gears > 0.0);

        var (longSession, longSettle) = GameSession.LoadAndSettle(baseSnap, new[] { ch0 }, t0.AddMinutes(10));
        Assert.Equal(600.0, longSettle.AppliedSeconds, Tol);
        Assert.False(longSession.IsInGarage);
        Assert.True(longSession.Simulation.HasPendingOfflineRewards); // 5분 이상 HUD 배지 대기
    }

    [Fact]
    public void OfflineSinceUtc_UnifiedGarageSaveRestorePreventsLossAndDoubleSettlement()
    {
        var ch0 = LoadChapter0();
        var session = GameSession.CreateNew(ch0);
        var t0 = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // 차고 진입(10:00) → 30분 뒤 자동 저장(10:30)이 일어나도 OfflineSinceUtc는 10:00으로 보존(H2)
        session.EnterOffline(t0);
        Assert.True(session.IsInGarage);
        session.Advance(600.0, NoBuff); // 차고 중에는 실시간 Tick 생략
        Assert.Equal(0.0, session.Simulation.ElapsedSeconds, Tol);

        var autoSave = session.CaptureSnapshot(t0.AddMinutes(30));
        Assert.Equal(t0, autoSave.OfflineSinceUtc);

        // 2시간 뒤(12:00) 복원 및 정산 → 10:00~12:00 전체 2시간 정산 후 OfflineSinceUtc null
        var restored = GameSession.FromSnapshot(autoSave, new[] { ch0 });
        var settled = restored.SettleOffline(t0.AddHours(2));
        Assert.Equal(2 * 3600.0, settled.AppliedSeconds, Tol);
        Assert.Null(restored.OfflineSinceUtc);
        Assert.False(restored.IsInGarage);

        // 재정산 호출 시 이중 정산 0
        var again = restored.SettleOffline(t0.AddHours(2).AddMinutes(5));
        Assert.Equal(0.0, again.AppliedSeconds, Tol);
    }

    [Fact]
    public void SnapshotJson_RejectsFutureSchemaVersionAndClampsCorruptFields()
    {
        string futureJson = """{ "schemaVersion": 99 }""";
        Assert.Throws<NotSupportedException>(() => SnapshotJson.Deserialize(futureJson));

        var corruptTrain = new TrainStateSnapshot
        {
            Section = 99,
            MaxUnlockedSection = -5,
            Coins = -100,
            FuelTank = 999_999,
            Zones = new(), // 빈 구역 목록
            Crew = new()
            {
                new CrewMemberSnapshot("c1", "브람", CrewKind.Story, true, (ZoneType)99), // 잘못된 구역
            },
        };

        var sim = TrainSimulation.FromSnapshot(corruptTrain);
        Assert.Equal(6, sim.MaxUnlockedSection);
        Assert.Equal(6, sim.Section);
        Assert.Equal(0.0, sim.Coins, Tol);
        Assert.Equal(sim.TankCapacity, sim.FuelTank, Tol);
        Assert.Equal(4, sim.TotalVisualCarCount); // 4구역 최소 1칸 보장
        Assert.Equal(3, sim.TotalCabinCount); // 3구역 최소 1선실 보장
        Assert.False(sim.Crew[0].IsAssigned); // 잘못된 구역 배치는 미배치로 안전 강등
    }
}
