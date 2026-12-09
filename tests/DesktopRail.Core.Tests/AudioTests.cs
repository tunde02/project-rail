using DesktopRail.Core;
using DesktopRail.Core.Audio;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// Phase 3D 단위 ⑤ (3D-2 3채널 오디오) 단위 테스트(docs/PHASE3D_TECH.md 6·7절).
/// </summary>
public sealed class AudioTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static void AdvanceUntilDocked(GameSession session, int maxSeconds = 1200)
    {
        for (int i = 0; i < maxSeconds; i++)
        {
            session.Advance(1.0, NoBuff);
            if (session.Simulation.MotionState == TrainMotionState.DockedAtStation)
                return;
        }
    }

    private static StoryChapterData MakeTestChapter() => new()
    {
        ChapterId = "ch0_test",
        Section = 0,
        Title = "테스트 구간",
        Events = new List<StoryEventDef>
        {
            new()
            {
                Id = "ev_opening",
                Kind = NarrativeKind.Cutscene,
                DisplayMode = CutsceneDisplayMode.Forced,
                Title = "오프닝",
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnGameStart },
                Lines = new List<DialogueLine> { new() { Speaker = "girl", Text = "시작" } },
            },
            new()
            {
                Id = "ev_stop1",
                Kind = NarrativeKind.Bubble,
                Presentation = DialoguePresentation.Story,
                Title = "첫 정차",
                BypassAlertCooldown = true,
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnStationArrival, MinSectionStops = 1 },
                Lines = new List<DialogueLine> { new() { Speaker = "girl", Text = "도착했다." } },
            },
            new()
            {
                Id = "ev_stall",
                Kind = NarrativeKind.Tutorial,
                DisplayMode = CutsceneDisplayMode.Notification,
                Title = "연료 정지",
                BypassAlertCooldown = true,
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.OnFuelStall, MinStallCount = 1 },
                Lines = new List<DialogueLine> { new() { Speaker = "girl", Text = "연료가 떨어졌다." } },
            },
            new()
            {
                Id = "ev_climax",
                Kind = NarrativeKind.Cutscene,
                DisplayMode = CutsceneDisplayMode.Forced,
                Title = "해금 장면",
                Trigger = new StoryTriggerDef { Type = StoryTriggerType.ManualOnly },
                Lines = new List<DialogueLine> { new() { Speaker = "girl", Text = "기쁨이 돌아왔다." } },
            },
        },
        Emotion = new EmotionDef
        {
            Id = "joy",
            Name = "기쁨",
            RequiredStoryIds = new List<string>(),
            RequiredMaterials = new List<string>(),
            MinSectionStops = 0,
            TunerGearCost = 10,
            ClimaxEventId = "ev_climax",
        },
    };

    [Fact]
    public void AudioEvents_FireAfterStoryEngineProcessing()
    {
        var session = GameSession.CreateNew(MakeTestChapter());
        bool storyAlreadyRecordedOnArrival = false;
        int arrivalEvents = 0;

        session.StationArrived += _ =>
        {
            arrivalEvents++;
            if (arrivalEvents == 1)
                storyAlreadyRecordedOnArrival = session.Story.FiredEventIds.Contains("ev_stop1");
        };

        // 첫 정차까지 진행
        AdvanceUntilDocked(session);

        Assert.Equal(1, arrivalEvents);
        Assert.True(storyAlreadyRecordedOnArrival, "StationArrived must fire after StoryEngine.OnStationArrived.");
    }

    [Fact]
    public void AudioEvents_LargeDtMultipleArrivals_FiresNTimes()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        int arrivalCount = 0;
        session.StationArrived += _ => arrivalCount++;

        // 0구간 첫 정차 6분 + 이후 12분/정차 + 정차 20초 -> 1시간(3600초)에 여러 번 도착
        session.Advance(3600.0, NoBuff);

        Assert.True(arrivalCount >= 4, $"Expected >= 4 arrivals, got {arrivalCount}");
        Assert.Equal(session.Simulation.TotalStops, arrivalCount);
    }

    [Fact]
    public void TrainDeparted_FiresOnlyOnNormalDepartures_NotFuelRecoveryOrDevJump()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        int departedCount = 0;
        session.TrainDeparted += () => departedCount++;

        // 1) 정류장 도착 후 Dwell 자동 출발 -> 1회
        AdvanceUntilDocked(session);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        Assert.Equal(0, departedCount);

        session.Advance(EconomyRules.DwellSeconds + 1.0, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(1, departedCount);

        // 2) 다음 역 도착 후 DepartNow -> 2회
        AdvanceUntilDocked(session);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        session.DepartNow();
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(2, departedCount);

        // 3) 머무르기 중 ToggleStay 해제 -> 3회
        AdvanceUntilDocked(session);
        session.Simulation.ToggleStay();
        Assert.Equal(TrainMotionState.StayingAtStation, session.Simulation.MotionState);
        session.Simulation.ToggleStay();
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(3, departedCount);

        // 4) 연료 정지 후 연료 회복 -> 미발행 (최소 3분 정차 뒤에만 재출발, COMPANION_V2_TECH 2.2절)
        session.Simulation.SetFuelTank(0.0);
        session.Advance(1.0, new[] { 1.0, 2.0, 1.0, 1.0 });
        Assert.Equal(TrainMotionState.StalledOutOfFuel, session.Simulation.MotionState);
        session.Simulation.SetFuelTank(session.Simulation.TankCapacity);
        int beforeRecoveryTick = departedCount;
        session.Advance(1.0, NoBuff);
        Assert.Equal(TrainMotionState.StalledOutOfFuel, session.Simulation.MotionState);
        session.Advance(EconomyRules.MinStallSeconds, NoBuff);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(beforeRecoveryTick, departedCount);

        // 5) DevJumps(EnsureRunningForDev) -> 미발행
        AdvanceUntilDocked(session);
        Assert.Equal(TrainMotionState.DockedAtStation, session.Simulation.MotionState);
        int beforeDev = departedCount;
        DevJumps.SetLegProgressRatio(session, 0.5);
        Assert.Equal(TrainMotionState.Running, session.Simulation.MotionState);
        Assert.Equal(beforeDev, departedCount);
    }

    [Fact]
    public void EmotionUnlocked_AndFuelStalled_FireEvents()
    {
        var session = GameSession.CreateNew(MakeTestChapter());
        int stallEvents = 0;
        bool stallStoryAlreadyFired = false;
        int unlockEvents = 0;

        session.FuelStalled += _ =>
        {
            stallEvents++;
            stallStoryAlreadyFired = session.Story.FiredEventIds.Contains("ev_stall");
        };
        session.EmotionUnlocked += _ => unlockEvents++;

        // 연료 정지
        session.Simulation.SetFuelTank(0.0);
        session.Advance(1.0, new[] { 1.0, 2.0, 1.0, 1.0 });
        Assert.Equal(1, stallEvents);
        Assert.True(stallStoryAlreadyFired, "FuelStalled must fire after StoryEngine.OnFuelStalled.");

        // 톱니 부족 시 해금 실패 -> 미발행
        var fail = session.TryUnlockCurrentEmotion();
        Assert.False(fail.Succeeded);
        Assert.Equal(0, unlockEvents);

        // 톱니 지급 후 해금 성공 -> 1회 발행
        session.Simulation.GrantResources(0, 100);
        var ok = session.TryUnlockCurrentEmotion();
        Assert.True(ok.Succeeded);
        Assert.Equal(1, unlockEvents);
    }

    [Fact]
    public void NarrativeAlert_FiresForCutsceneAndBubble_SuppressedWhenAwayOrRestored()
    {
        var ch = MakeTestChapter();
        var session = GameSession.CreateNew(ch);
        var alerts = new List<NarrativePresentation>();
        session.NarrativeAlert += p => alerts.Add(p);

        // 오프닝(Cutscene, PlayAlertSound=true) -> 1회
        session.Start();
        Assert.Single(alerts);
        Assert.Equal("ev_opening", alerts[0].SourceId);

        // 부재 중 도착 -> PlayAlertSound=false -> 미발행
        session.SetAway(true);
        AdvanceUntilDocked(session);
        Assert.Single(alerts);

        // 스냅샷 복원 시 미완료 컷신이 큐에 재적재되어도 알림음은 울리지 않는다
        var snap = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        var restored = GameSession.FromSnapshot(snap, new[] { ch });
        int restoredAlerts = 0;
        restored.NarrativeAlert += _ => restoredAlerts++;
        Assert.Equal(0, restoredAlerts);
    }

    [Fact]
    public void AudioMath_ZeroVolumeIsMuted_NeverInfiniteDb_AndMenuStepsRoundTrip()
    {
        var (dbZero, muteZero) = AudioMath.LinearToDbOrMute(0f, muted: false);
        Assert.True(muteZero);
        Assert.False(float.IsInfinity(dbZero));
        Assert.False(float.IsNaN(dbZero));

        var (dbMuted, muteFlag) = AudioMath.LinearToDbOrMute(0.8f, muted: true);
        Assert.True(muteFlag);
        Assert.Equal(AudioMath.MinDb, dbMuted);

        var (dbFull, muteFull) = AudioMath.LinearToDbOrMute(1.0f, muted: false);
        Assert.False(muteFull);
        Assert.InRange(dbFull, -0.01f, 0.01f);

        foreach (int step in AudioMath.MenuVolumeSteps)
        {
            float linear = AudioMath.PercentToLinear(step);
            Assert.InRange(linear, 0f, 1f);
            Assert.Equal(step, AudioMath.LinearToPercent(linear));
        }

        var settings = new AudioSettingsSnapshot();
        var updated = AudioMath.WithVolume(settings, AudioChannel.Bgm, 0.25f);
        updated = AudioMath.WithMuted(updated, AudioChannel.Sfx, true);
        Assert.Equal(0.25f, AudioMath.GetVolume(updated, AudioChannel.Bgm));
        Assert.True(AudioMath.IsMuted(updated, AudioChannel.Sfx));
        Assert.False(AudioMath.IsMuted(updated, AudioChannel.Asmr));
    }

    [Fact]
    public void SfxCooldownTracker_BlocksSameKeyWithin300ms_AllowsDifferentKeyAndAfterWindow()
    {
        var tracker = new SfxCooldownTracker(0.3);

        Assert.True(tracker.TryConsume("station_bell", 10.0));
        Assert.False(tracker.TryConsume("station_bell", 10.1));
        Assert.False(tracker.TryConsume("station_bell", 10.29));
        Assert.True(tracker.TryConsume("depart_whistle", 10.15));
        Assert.True(tracker.TryConsume("station_bell", 10.30));
    }

    [Fact]
    public void AmbientPlaybackPolicy_StopsWhenAwayOrInGarage_ResumesOnReturn()
    {
        Assert.True(AmbientPlaybackPolicy.ShouldPlayAsmr(TrainMotionState.Running, isInGarage: false, isAway: false));
        Assert.True(AmbientPlaybackPolicy.ShouldPlayBgm(isInGarage: false, isAway: false));

        // 정차·연료 정지: ASMR만 정지, BGM은 유지
        Assert.False(AmbientPlaybackPolicy.ShouldPlayAsmr(TrainMotionState.DockedAtStation, isInGarage: false, isAway: false));
        Assert.False(AmbientPlaybackPolicy.ShouldPlayAsmr(TrainMotionState.StalledOutOfFuel, isInGarage: false, isAway: false));
        Assert.True(AmbientPlaybackPolicy.ShouldPlayBgm(isInGarage: false, isAway: false));

        // 부재(잠금): 둘 다 정지 -> 복귀 시 재개
        Assert.False(AmbientPlaybackPolicy.ShouldPlayAsmr(TrainMotionState.Running, isInGarage: false, isAway: true));
        Assert.False(AmbientPlaybackPolicy.ShouldPlayBgm(isInGarage: false, isAway: true));

        // 차고(오프라인): 둘 다 정지
        Assert.False(AmbientPlaybackPolicy.ShouldPlayAsmr(TrainMotionState.Running, isInGarage: true, isAway: false));
        Assert.False(AmbientPlaybackPolicy.ShouldPlayBgm(isInGarage: true, isAway: false));
    }

    // ── 동반자 v2 단위 ②: 설비 환경음 5채널 믹서(COMPANION_V2_TECH 3절) ──

    [Fact]
    public void AsmrLayers_FiveChannelsReadAndWriteMatchingSettings()
    {
        Assert.Equal(5, AudioMath.AllAsmrLayers.Length);
        Assert.Equal(5, Enum.GetValues<AsmrLayerChannel>().Length);
        var settings = new AudioSettingsSnapshot();
        float v = 0.1f;
        foreach (var layer in AudioMath.AllAsmrLayers)
        {
            settings = AudioMath.WithLayerVolume(settings, layer, v);
            Assert.Equal(v, AudioMath.GetLayerVolume(settings, layer), 5);
            v += 0.15f;
        }
        Assert.Equal(1f, AudioMath.GetLayerVolume(AudioMath.WithLayerVolume(settings, AsmrLayerChannel.Firebox, 3f), AsmrLayerChannel.Firebox));
        Assert.Equal(0f, AudioMath.GetLayerVolume(AudioMath.WithLayerVolume(settings, AsmrLayerChannel.Firebox, -1f), AsmrLayerChannel.Firebox));
    }

    [Fact]
    public void EffectiveRainLayer_FollowsWeatherOnlyWhenLinked()
    {
        var linked = new AudioSettingsSnapshot { AsmrRainVolume = 0.2f, AsmrRainWeatherLink = true };
        Assert.Equal(0.65f, AudioMath.ComputeEffectiveAsmrLayerVolume(linked, AsmrLayerChannel.Rain, false, false, 1f, 1f), 5);
        Assert.Equal(0.2f, AudioMath.ComputeEffectiveAsmrLayerVolume(linked, AsmrLayerChannel.Rain, false, false, 1f, 0f), 5);

        var unlinked = linked with { AsmrRainWeatherLink = false };
        Assert.Equal(0.2f, AudioMath.ComputeEffectiveAsmrLayerVolume(unlinked, AsmrLayerChannel.Rain, false, false, 1f, 1f), 5);
        var silent = unlinked with { AsmrRainVolume = 0f };
        Assert.Equal(0f, AudioMath.ComputeEffectiveAsmrLayerVolume(silent, AsmrLayerChannel.Rain, false, false, 1f, 1f));
    }

    [Fact]
    public void EffectiveLayers_AreZeroInGarageOrAwayAndRailUsesFade()
    {
        var all = new AudioSettingsSnapshot
        {
            AsmrRailVolume = 0.8f, AsmrRainVolume = 0.5f, AsmrFireboxVolume = 0.5f,
            AsmrClocktowerVolume = 0.5f, AsmrNightWindVolume = 0.5f,
        };
        foreach (var layer in AudioMath.AllAsmrLayers)
        {
            Assert.Equal(0f, AudioMath.ComputeEffectiveAsmrLayerVolume(all, layer, isAway: true, isInGarage: false, 1f, 1f));
            Assert.Equal(0f, AudioMath.ComputeEffectiveAsmrLayerVolume(all, layer, isAway: false, isInGarage: true, 1f, 1f));
        }
        Assert.Equal(0.4f, AudioMath.ComputeEffectiveAsmrLayerVolume(all, AsmrLayerChannel.Rail, false, false, 0.5f, 0f), 5);
        Assert.Equal(0.5f, AudioMath.ComputeEffectiveAsmrLayerVolume(all, AsmrLayerChannel.Clocktower, false, false, 0f, 0f), 5);
    }

    [Fact]
    public void LayerVolumeZero_StopsPlayer()
    {
        var off = new AudioSettingsSnapshot { AsmrFireboxVolume = 0f };
        float eff = AudioMath.ComputeEffectiveAsmrLayerVolume(off, AsmrLayerChannel.Firebox, false, false, 1f, 0f);
        Assert.True(AudioMath.ShouldStopLayer(eff));
        Assert.False(AudioMath.ShouldStopLayer(0.3f));
        var railStopped = new AudioSettingsSnapshot { AsmrRailVolume = 1f };
        Assert.True(AudioMath.ShouldStopLayer(AudioMath.ComputeEffectiveAsmrLayerVolume(railStopped, AsmrLayerChannel.Rail, false, false, 0f, 0f)));
    }
}
