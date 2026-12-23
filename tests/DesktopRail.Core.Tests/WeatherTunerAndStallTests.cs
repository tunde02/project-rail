using DesktopRail.Core.Companion;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>기상 조율기 과부하·냉각 정차와 연료 정지 최소 3분(COMPANION_V2_TECH 2.2·2.3절).</summary>
public class WeatherTunerAndStallTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static GameSession NewSession(bool unlocked = true, double gears = 20_000.0)
    {
        var baseSession = new GameSession(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);
        var snap = baseSession.CaptureSnapshot(T0);
        if (unlocked)
            snap.Story!.UnlockedEmotionIds.Add(CompanionGate.FirstEmotionId);
        snap = snap with { Train = snap.Train with { Gears = gears } };
        var s = GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
        s.Simulation.SetFuelTank(s.Simulation.TankCapacity);
        return s;
    }

    private static GameSession NewTunerReadySession(WeatherKind kind = WeatherKind.Fireflies)
    {
        var s = NewSession();
        Assert.True(s.TryUnlockWeatherModule(kind, out var fail), fail);
        return s;
    }

    [Fact]
    public void EconomyRules_TankIsTwoHoursAndMinimumStallIsThreeMinutes()
    {
        Assert.Equal(2.0, EconomyRules.TankHours);
        Assert.Equal(180.0, EconomyRules.MinStallSeconds);
        var sim = new TrainSimulation();
        Assert.Equal(EconomyRules.FuelPerMin * 120.0 * sim.LoadMultiplier, sim.TankCapacity, 6);
    }

    [Fact]
    public void Catalog_HasSixModulesWithDesignedCosts()
    {
        Assert.Equal(new[] { WeatherKind.LightRain, WeatherKind.Fireflies, WeatherKind.MeteorShower,
                WeatherKind.FrostSnow, WeatherKind.GoldenSteamMist, WeatherKind.SunshowerSparkle },
            WeatherTunerCatalog.All.Select(m => m.Kind));
        Assert.Equal(new[] { 2_000.0, 2_500.0, 3_000.0, 4_000.0, 4_500.0, 5_000.0 }, WeatherTunerCatalog.All.Select(m => (double)m.UnlockGears));
        Assert.Equal(1_000.0, WeatherTunerCatalog.MaintenanceGears);
        Assert.Equal(0.80, WeatherTunerCatalog.FuelRatio);
        Assert.Equal(60.0, WeatherTunerCatalog.WarmupSeconds);
        Assert.Equal(1800.0, WeatherTunerCatalog.DurationSeconds);
        Assert.True(WeatherTunerCatalog.TryParseKind("fireflies", out var k));
        Assert.Equal(WeatherKind.Fireflies, k);
        Assert.False(WeatherTunerCatalog.TryParseKind("clear", out _));
        Assert.False(WeatherTunerCatalog.TryParseKind("2", out _));
        Assert.False(WeatherTunerCatalog.TryParseKind("aurora", out _));
    }

    [Fact]
    public void FuelStall_WaitsAtLeastThreeMinutesEvenWithEnoughFuel()
    {
        var s = NewSession(unlocked: false);
        Assert.True(DevJumps.TriggerFuelStall(s));
        Assert.Equal(TrainMotionState.StalledOutOfFuel, s.Simulation.MotionState);
        Assert.Equal(StallReason.OutOfFuel, s.Simulation.CurrentStallReason);
        int stalls = s.Simulation.StallCount;

        s.Simulation.SetFuelTank(s.Simulation.TankCapacity);
        s.Advance(EconomyRules.MinStallSeconds - 2.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, s.Simulation.MotionState);

        s.Advance(3.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, s.Simulation.MotionState);
        Assert.Equal(StallReason.None, s.Simulation.CurrentStallReason);
        Assert.Equal(0.0, s.Simulation.StallElapsedSeconds);
        Assert.Equal(stalls, s.Simulation.StallCount);
    }

    [Fact]
    public void UnlockModule_SpendsGearsOnceAndRequiresCompanionGate()
    {
        var locked = NewSession(unlocked: false);
        Assert.False(locked.TryUnlockWeatherModule(WeatherKind.LightRain, out var lockedFail));
        Assert.NotNull(lockedFail);

        var s = NewSession(gears: 2_600.0);
        Assert.True(s.TryUnlockWeatherModule(WeatherKind.Fireflies, out _));
        Assert.Equal(100.0, s.Simulation.Gears, 6);
        Assert.True(s.IsWeatherModuleUnlocked(WeatherKind.Fireflies));
        Assert.False(s.TryUnlockWeatherModule(WeatherKind.Fireflies, out _));
        Assert.False(s.TryUnlockWeatherModule(WeatherKind.MeteorShower, out var poorFail));
        Assert.Contains("톱니", poorFail);
    }

    [Fact]
    public void StartTuner_ChargesMaintenanceAndEightyPercentFuelImmediately()
    {
        var s = NewTunerReadySession();
        double gears = s.Simulation.Gears;
        double cap = s.Simulation.TankCapacity;
        long tuningsBefore = s.Lifetime.TotalWeatherTunings;

        Assert.True(s.TryStartWeatherTuner(WeatherKind.Fireflies, out var fail), fail);

        Assert.Equal(gears - WeatherTunerCatalog.MaintenanceGears, s.Simulation.Gears, 6);
        Assert.Equal(cap * 0.2, s.Simulation.FuelTank, 6);
        Assert.True(s.Simulation.IsWeatherTunerWarmingUp);
        Assert.Equal(60.0, s.Simulation.OverloadRemainingSeconds);
        Assert.Equal(WeatherKind.Fireflies, s.Simulation.PendingTunedWeather);
        Assert.Equal(tuningsBefore + 1, s.Lifetime.TotalWeatherTunings);
        Assert.False(s.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
    }

    [Fact]
    public void StartTuner_RejectsLowFuelLowGearsLockedModuleAndNonRunning()
    {
        var lowFuel = NewTunerReadySession();
        lowFuel.Simulation.SetFuelTank(lowFuel.Simulation.TankCapacity * 0.79);
        Assert.False(lowFuel.TryStartWeatherTuner(WeatherKind.Fireflies, out var fuelFail));
        Assert.Contains("연료", fuelFail);

        var lowGears = NewSession(gears: 2_500.0);
        Assert.True(lowGears.TryUnlockWeatherModule(WeatherKind.Fireflies, out _));
        Assert.False(lowGears.TryStartWeatherTuner(WeatherKind.Fireflies, out var gearFail));
        Assert.Contains("톱니", gearFail);

        var notUnlocked = NewSession();
        Assert.False(notUnlocked.TryStartWeatherTuner(WeatherKind.MeteorShower, out _));

        var stalled = NewTunerReadySession();
        Assert.True(DevJumps.TriggerFuelStall(stalled));
        stalled.Simulation.SetFuelTank(stalled.Simulation.TankCapacity);
        Assert.False(stalled.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
    }

    [Fact]
    public void Warmup_DrainsRemainingFuelLinearlyThenTunerStallsWithoutFuelStall()
    {
        var s = NewTunerReadySession();
        DevJumps.SetLegProgressRatio(s, 0.0);
        int stallCount = s.Simulation.StallCount;
        int fuelStalls = 0;
        var triggered = new List<WeatherKind>();
        var tunerStalls = new List<WeatherKind>();
        s.Simulation.FuelStalled += _ => fuelStalls++;
        s.WeatherTunerTriggered += k => triggered.Add(k);
        s.WeatherTunerStalled += k => tunerStalls.Add(k);

        Assert.True(s.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
        double startFuel = s.Simulation.FuelTank;
        s.Advance(30.0, NoBuff);
        Assert.True(s.Simulation.FuelTank < startFuel * 0.6, "30초 뒤 남은 연료가 절반 가까이 줄어야 한다");
        Assert.True(s.Simulation.FuelTank > startFuel * 0.3);
        Assert.Equal(TrainMotionState.Running, s.Simulation.MotionState);

        s.Advance(30.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, s.Simulation.MotionState);
        Assert.Equal(StallReason.WeatherTuner, s.Simulation.CurrentStallReason);
        Assert.Equal(stallCount, s.Simulation.StallCount);
        Assert.Equal(0, fuelStalls);
        Assert.Equal(new[] { WeatherKind.Fireflies }, triggered);
        Assert.Equal(new[] { WeatherKind.Fireflies }, tunerStalls);
        Assert.Equal(WeatherKind.Fireflies, s.TunedWeatherKind);
        Assert.Equal(1800.0, s.TunedWeatherRemainingSec);
        Assert.False(s.Simulation.IsWeatherTunerWarmingUp);
        Assert.Null(s.Simulation.PendingTunedWeather);
    }

    [Theory]
    [InlineData(WeatherKind.FrostSnow, "frostsnow")]
    [InlineData(WeatherKind.GoldenSteamMist, "goldensteammist")]
    [InlineData(WeatherKind.SunshowerSparkle, "sunshowersparkle")]
    public void Unit4Weathers_WarmUpTriggerAndSaveRestore(WeatherKind kind, string saveName)
    {
        var s = NewTunerReadySession(kind);
        DevJumps.SetLegProgressRatio(s, 0.0);
        var triggered = new List<WeatherKind>();
        s.WeatherTunerTriggered += k => triggered.Add(k);

        Assert.True(s.TryStartWeatherTuner(kind, out var fail), fail);
        Assert.True(s.Simulation.IsWeatherTunerWarmingUp);
        Assert.Equal(kind, s.Simulation.PendingTunedWeather);

        // 예열 중 저장 → 불러와 정산하면 예열이 확정된다.
        var warmSnap = s.CaptureSnapshot(T0);
        var (settled, _) = GameSession.LoadAndSettle(warmSnap, Array.Empty<StoryChapterData>(), T0.AddSeconds(30));
        Assert.Equal(kind, settled.TunedWeatherKind);

        s.Advance(60.0, NoBuff);
        Assert.Equal(new[] { kind }, triggered);
        Assert.Equal(kind, s.TunedWeatherKind);

        var snap = s.CaptureSnapshot(T0.AddMinutes(1));
        Assert.Equal(saveName, snap.Companion!.TunedWeatherKind);
        var restored = GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
        Assert.Equal(kind, restored.TunedWeatherKind);
        Assert.True(WeatherTunerCatalog.TryParseKind(saveName, out var parsed));
        Assert.Equal(kind, parsed);
    }

    [Fact]
    public void Warmup_ArrivingAtStationTriggersWeatherWithoutSecondStall()
    {
        var s = NewTunerReadySession();
        double unitsPerSec = s.Simulation.SpeedMultiplier() / (EconomyRules.BaseStopMinutes * 60.0);
        double ratio = 1.0 - unitsPerSec * 20.0 / s.Simulation.CurrentLegDistance;
        DevJumps.SetLegProgressRatio(s, ratio);
        int arrivals = 0;
        var tunerStalls = new List<WeatherKind>();
        var triggered = new List<WeatherKind>();
        s.Simulation.StationArrived += _ => arrivals++;
        s.WeatherTunerStalled += k => tunerStalls.Add(k);
        s.WeatherTunerTriggered += k => triggered.Add(k);

        Assert.True(s.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
        s.Advance(30.0, NoBuff);

        Assert.Equal(1, arrivals);
        Assert.Equal(new[] { WeatherKind.Fireflies }, triggered);
        Assert.Empty(tunerStalls);
        Assert.NotEqual(TrainMotionState.StalledOutOfFuel, s.Simulation.MotionState);
        Assert.False(s.Simulation.IsWeatherTunerWarmingUp);

        s.Advance(60.0, NoBuff);
        Assert.Single(triggered);
        Assert.Empty(tunerStalls);
    }

    [Fact]
    public void TunerStall_AlsoWaitsMinimumThreeMinutesBeforeRestart()
    {
        var s = NewTunerReadySession();
        DevJumps.SetLegProgressRatio(s, 0.0);
        Assert.True(s.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
        s.Advance(60.0, NoBuff);
        Assert.Equal(StallReason.WeatherTuner, s.Simulation.CurrentStallReason);

        s.Simulation.SetFuelTank(s.Simulation.TankCapacity);
        s.Advance(EconomyRules.MinStallSeconds - 2.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, s.Simulation.MotionState);
        s.Advance(3.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, s.Simulation.MotionState);
        Assert.Equal(StallReason.None, s.Simulation.CurrentStallReason);
    }

    [Fact]
    public void CaptureSnapshot_KeepsWarmupButEnterOfflineFinalizesIt()
    {
        var s = NewTunerReadySession();
        DevJumps.SetLegProgressRatio(s, 0.0);
        Assert.True(s.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
        s.Advance(10.0, NoBuff);

        var snap = s.CaptureSnapshot(T0);
        Assert.True(s.Simulation.IsWeatherTunerWarmingUp);
        Assert.Equal(WeatherKind.Fireflies, snap.Train.PendingTunedWeather);
        Assert.InRange(snap.Train.OverloadRemainingSeconds, 49.0, 51.0);
        Assert.Null(snap.Companion!.TunedWeatherKind);

        var restored = GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
        Assert.True(restored.Simulation.IsWeatherTunerWarmingUp);

        var triggered = new List<WeatherKind>();
        s.WeatherTunerTriggered += k => triggered.Add(k);
        s.EnterOffline(T0.AddMinutes(1));
        Assert.Equal(new[] { WeatherKind.Fireflies }, triggered);
        Assert.False(s.Simulation.IsWeatherTunerWarmingUp);
        Assert.Equal(WeatherKind.Fireflies, s.TunedWeatherKind);
        Assert.Equal(TrainMotionState.Running, s.Simulation.MotionState);

        var offlineSnap = s.CaptureSnapshot(T0.AddMinutes(1));
        Assert.Equal("fireflies", offlineSnap.Companion!.TunedWeatherKind);
        Assert.Equal(1800.0, offlineSnap.Companion.TunedWeatherRemainingSec);
        Assert.Null(offlineSnap.Train.PendingTunedWeather);
    }

    [Fact]
    public void LoadAndSettle_FinalizesSavedWarmup()
    {
        var s = NewTunerReadySession();
        DevJumps.SetLegProgressRatio(s, 0.0);
        Assert.True(s.TryStartWeatherTuner(WeatherKind.Fireflies, out _));
        var snap = s.CaptureSnapshot(T0);

        var (loaded, _) = GameSession.LoadAndSettle(snap, Array.Empty<StoryChapterData>(), T0.AddSeconds(30));
        Assert.False(loaded.Simulation.IsWeatherTunerWarmingUp);
        Assert.Equal(WeatherKind.Fireflies, loaded.TunedWeatherKind);
        Assert.Equal(StallReason.None, loaded.Simulation.CurrentStallReason);
    }

    [Fact]
    public void Snapshot_ClampsInvalidOverloadState()
    {
        var sim = new TrainSimulation();
        var bad = sim.CaptureSnapshot() with { OverloadRemainingSeconds = 999.0, PendingTunedWeather = WeatherKind.LightRain };
        var restored = TrainSimulation.FromSnapshot(bad);
        Assert.Equal(60.0, restored.OverloadRemainingSeconds);

        var orphan = sim.CaptureSnapshot() with { OverloadRemainingSeconds = 30.0, PendingTunedWeather = null };
        var restoredOrphan = TrainSimulation.FromSnapshot(orphan);
        Assert.Equal(0.0, restoredOrphan.OverloadRemainingSeconds);
        Assert.False(restoredOrphan.IsWeatherTunerWarmingUp);
    }

    [Fact]
    public void TunedWeather_SyncAndSaveRoundTripWithoutDirtyEachFrame()
    {
        var s = NewSession();
        s.ClearDirty();
        s.SyncTunedWeather(WeatherKind.MeteorShower, 900.0);
        Assert.False(s.IsDirty);

        var snap = s.CaptureSnapshot(T0);
        Assert.Equal("meteorshower", snap.Companion!.TunedWeatherKind);
        Assert.Equal(900.0, snap.Companion.TunedWeatherRemainingSec);

        var restored = GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
        Assert.Equal(WeatherKind.MeteorShower, restored.TunedWeatherKind);
        Assert.Equal(900.0, restored.TunedWeatherRemainingSec);

        restored.SyncTunedWeather(null, 0.0);
        Assert.Null(restored.CaptureSnapshot(T0).Companion!.TunedWeatherKind);
    }

    [Fact]
    public void UpdateCompanionSettings_DoesNotRevertLiveGameTimeOrTunedWeather()
    {
        var s = NewSession();
        var stale = s.CompanionSettings;
        s.SetGameTimeHours(5.0);
        Assert.True(s.AdvanceGameTime(5.0));
        s.SyncTunedWeather(WeatherKind.LightRain, 600.0);

        s.UpdateCompanionSettings(stale with { FocusWorkMinutes = 30 });

        Assert.Equal(5.0 + 5.0 / 5400.0 * 24.0, s.GameTimeHours, 9);
        Assert.Equal(WeatherKind.LightRain, s.TunedWeatherKind);
        Assert.Equal(600.0, s.TunedWeatherRemainingSec);
        Assert.Equal(s.GameTimeHours, s.CompanionSettings.GameTimeHours, 9);
        Assert.Equal("lightrain", s.CompanionSettings.TunedWeatherKind);
    }

    [Fact]
    public void RefillFuelClamped_NeverCreatesSurplus()
    {
        var sim = new TrainSimulation();
        sim.SetFuelTank(sim.TankCapacity - 5.0);
        double surplus = sim.SurplusFuel;
        Assert.Equal(5.0, sim.RefillFuelClamped(100.0), 6);
        Assert.Equal(sim.TankCapacity, sim.FuelTank, 6);
        Assert.Equal(surplus, sim.SurplusFuel, 6);
        Assert.Equal(0.0, sim.RefillFuelClamped(-3.0));
    }

    [Fact]
    public void FrameGuard_ReportsUnscaledWallDelta()
    {
        var s = NewSession();
        var guard = new SessionFrameGuard(T0);
        var outcome = guard.ProcessFrame(s, rawDeltaSeconds: 1.0, speedScale: 10.0, NoBuff, T0.AddSeconds(1));
        Assert.Equal(1.0, outcome.AppliedWallDeltaSeconds, 6);
        Assert.True(outcome.AppliedRealtimeDelta > outcome.AppliedWallDeltaSeconds);
    }
}
