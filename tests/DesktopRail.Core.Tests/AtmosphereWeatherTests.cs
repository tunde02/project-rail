using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public class AtmosphereWeatherTests
{
    [Fact]
    public void AtmosphereDirector_DayPhaseMatchesGirlChatTimeBandBoundaries()
    {
        for (int h = 0; h < 24; h++)
        {
            DayPhase phase = AtmosphereDirector.ClassifyPhase(h);
            string band = GirlChatCatalog.TimeBandToken(h);
            string expected = phase switch
            {
                DayPhase.Morning => "morning",
                DayPhase.Day => "afternoon",
                DayPhase.Twilight => "evening",
                DayPhase.Night => "late_night",
                _ => "",
            };
            Assert.Equal(expected, band);
        }
    }

    [Fact]
    public void AtmosphereDirector_FixedModeOrLocked_ReturnsNeutralTwilight()
    {
        var locked = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeRealTime, 9.0, isCompanionUnlocked: false);
        Assert.True(locked.IsFixedTwilight);
        Assert.Equal(RgbColor.White, locked.NearLayer);
        Assert.Equal(0f, locked.ProceduralSkyBlend);

        var fixedMode = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeFixedTwilight, 2.0, isCompanionUnlocked: true);
        Assert.True(fixedMode.IsFixedTwilight);
        Assert.Equal(RgbColor.White, fixedMode.SkyLayer);
    }

    [Fact]
    public void AtmosphereDirector_RealTime_BlendsBoundariesAndCapsMorningDayLuminance()
    {
        var morning = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeRealTime, 9.0, isCompanionUnlocked: true);
        Assert.Equal(DayPhase.Morning, morning.Phase);
        Assert.Equal(1f, morning.ProceduralSkyBlend);
        Assert.True(morning.SkyGradTop.Luminance < 0.65f);
        Assert.True(morning.SkyGradHorizon.Luminance < 0.72f);

        var day = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeRealTime, 14.0, isCompanionUnlocked: true);
        Assert.Equal(DayPhase.Day, day.Phase);
        Assert.Equal(1f, day.ProceduralSkyBlend);
        Assert.True(day.SkyGradTop.Luminance < 0.65f);

        var night = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeRealTime, 1.0, isCompanionUnlocked: true);
        Assert.Equal(DayPhase.Night, night.Phase);
        Assert.Equal(0f, night.ProceduralSkyBlend);
        Assert.Equal(1f, night.StarOpacity);
        Assert.True(night.NearLayer.B > night.NearLayer.R);

        // 경계 06:00 정확히는 Night와 Morning의 50% 보간
        var dawn = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeRealTime, 6.0, isCompanionUnlocked: true);
        Assert.InRange(dawn.ProceduralSkyBlend, 0.45f, 0.55f);
        Assert.InRange(dawn.StarOpacity, 0.45f, 0.55f);
    }

    [Fact]
    public void AtmosphereDirector_TryParseDevTime_ParsesValidAndRejectsInvalid()
    {
        Assert.True(AtmosphereDirector.TryParseDevTime("08:30", out double h1));
        Assert.Equal(8.5, h1, 3);

        Assert.True(AtmosphereDirector.TryParseDevTime("23:00", out double h2));
        Assert.Equal(23.0, h2, 3);

        Assert.False(AtmosphereDirector.TryParseDevTime("24:00", out _));
        Assert.False(AtmosphereDirector.TryParseDevTime("12:60", out _));
        Assert.False(AtmosphereDirector.TryParseDevTime("abc", out _));
    }

    [Fact]
    public void WeatherDirector_TriggersAfterClearCooldownAndFadesOut()
    {
        var director = new WeatherDirector(new Random(5));
        double lastAmbient = 0.0;

        // Clear 90분 이상 경과시켜 발동 확인
        bool started = false;
        double now = 100.0;
        for (int i = 0; i < 1200; i++)
        {
            now += 5.0;
            if (director.Update(5.0, now, ref lastAmbient, true, false, false, false, false, false, DayPhase.Night, new Random(i)))
            {
                started = true;
                break;
            }
        }

        Assert.True(started);
        Assert.NotEqual(WeatherKind.Clear, director.ActiveKind);
        Assert.Equal(now, lastAmbient);

        // 4초 전환 보간으로 Intensity 1 도달
        director.Update(4.0, now + 4.0, ref lastAmbient, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(1f, director.Intensity);

        // 강제 종료 시 4초간 Clear로 페이드아웃
        director.ForceWeather(WeatherKind.Clear);
        director.Update(2.0, now + 6.0, ref lastAmbient, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.InRange(director.Intensity, 0.45f, 0.55f);
        director.Update(2.5, now + 8.5, ref lastAmbient, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(WeatherKind.Clear, director.ActiveKind);
        Assert.Equal(0f, director.Intensity);
    }

    [Fact]
    public void WeatherDirector_PhaseDistributionIncludesUnit4Weathers()
    {
        // 단위 ④ 자연 분포: 아침·낮 4기상(가랑비 50·여우비 25·증기 15·서리눈 10),
        // 황혼 5기상(가랑비 35·반딧불 30·여우비 15·증기 10·서리눈 10), 밤 5기상(가랑비 25·반딧불 35·유성 15·서리눈 15·증기 10).
        var expected = new Dictionary<DayPhase, WeatherKind[]>
        {
            [DayPhase.Morning] = new[] { WeatherKind.LightRain, WeatherKind.SunshowerSparkle, WeatherKind.GoldenSteamMist, WeatherKind.FrostSnow },
            [DayPhase.Day] = new[] { WeatherKind.LightRain, WeatherKind.SunshowerSparkle, WeatherKind.GoldenSteamMist, WeatherKind.FrostSnow },
            [DayPhase.Twilight] = new[] { WeatherKind.LightRain, WeatherKind.Fireflies, WeatherKind.SunshowerSparkle, WeatherKind.GoldenSteamMist, WeatherKind.FrostSnow },
            [DayPhase.Night] = new[] { WeatherKind.LightRain, WeatherKind.Fireflies, WeatherKind.MeteorShower, WeatherKind.FrostSnow, WeatherKind.GoldenSteamMist },
        };
        var rng = new Random(123);
        foreach (var (phase, kinds) in expected)
        {
            var counts = new Dictionary<WeatherKind, int>();
            for (int i = 0; i < 4000; i++)
            {
                var k = WeatherDirector.PickWeatherForPhase(phase, rng);
                counts[k] = counts.GetValueOrDefault(k) + 1;
            }
            Assert.Equal(kinds.OrderBy(k => k), counts.Keys.OrderBy(k => k));
            Assert.DoesNotContain(WeatherKind.Clear, counts.Keys);
            // 가장 흔한 기상은 아침·낮 가랑비, 밤 반딧불이다.
            var top = counts.MaxBy(kv => kv.Value).Key;
            Assert.Equal(phase == DayPhase.Night ? WeatherKind.Fireflies : WeatherKind.LightRain, top);
        }
    }

    [Fact]
    public void WeatherDirector_SunshowerPlaysRainAudioButFrostAndMistDoNot()
    {
        double lastAmbient = 0.0;
        foreach (var (kind, rainAudio) in new[] { (WeatherKind.SunshowerSparkle, true), (WeatherKind.FrostSnow, false), (WeatherKind.GoldenSteamMist, false) })
        {
            var director = new WeatherDirector(new Random(1));
            director.ForceWeather(kind, 600.0);
            director.Update(4.0, 100.0, ref lastAmbient, true, false, false, false, false, false, DayPhase.Night, new Random(1));
            Assert.Equal(kind, director.ActiveKind);
            Assert.Equal(rainAudio, director.IsRainAudioActive);
        }
    }

    // ── 동반자 v2 단위 ②: 게임 내 90분 하루와 조율 기상 교차 전환(COMPANION_V2_TECH 2.5·2.3절) ──

    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);

    private static GameSession NewCompanionSession(bool unlocked)
    {
        var baseSession = new GameSession(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);
        var snap = baseSession.CaptureSnapshot(T0);
        if (unlocked)
            snap.Story!.UnlockedEmotionIds.Add(CompanionGate.FirstEmotionId);
        return GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
    }

    [Fact]
    public void AdvanceGameHours_FullDayIsNinetyRealMinutesAndWraps()
    {
        Assert.Equal(5400.0, AtmosphereDirector.GameDayRealSeconds);
        Assert.Equal(24.0 / 1080.0, AtmosphereDirector.AdvanceGameHours(0.0, 5.0), 9);

        double h = 18.0;
        for (int i = 0; i < 5400 / 5; i++)
            h = AtmosphereDirector.AdvanceGameHours(h, 5.0);
        Assert.Equal(18.0, h, 6);

        double wrap = 23.9;
        for (int i = 0; i < 90; i++)
            wrap = AtmosphereDirector.AdvanceGameHours(wrap, 5.0);
        Assert.Equal(1.9, wrap, 6);
        // 한 프레임 실경과는 5초로 자른다(긴 정지 뒤 하늘이 튀지 않게)
        Assert.Equal(AtmosphereDirector.AdvanceGameHours(0.0, 5.0), AtmosphereDirector.AdvanceGameHours(0.0, 600.0), 9);
        Assert.Equal(7.0, AtmosphereDirector.AdvanceGameHours(7.0, -3.0), 9);
        // 개발 배속(20×)은 클램프된 실경과에 배속을 곱해 흐른다
        Assert.Equal(20.0 / 5400.0 * 24.0, AtmosphereDirector.AdvanceGameHours(0.0, 1.0, 20.0), 9);
    }

    [Fact]
    public void GameCycleMode_EvaluatesLikeLegacyRealTimeIncludingBoundaryBlend()
    {
        var dawn = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeGameCycle, 6.0, isCompanionUnlocked: true);
        Assert.False(dawn.IsFixedTwilight);
        Assert.InRange(dawn.ProceduralSkyBlend, 0.45f, 0.55f);
        Assert.InRange(dawn.StarOpacity, 0.45f, 0.55f);

        var night = AtmosphereDirector.Evaluate(CompanionStateSnapshot.SkyModeGameCycle, 1.0, isCompanionUnlocked: true);
        Assert.Equal(DayPhase.Night, night.Phase);
    }

    [Fact]
    public void Session_GameTimeAdvancesOnlyWhenUnlockedCyclingAndPresent()
    {
        var locked = NewCompanionSession(unlocked: false);
        double lockedStart = locked.GameTimeHours;
        Assert.False(locked.AdvanceGameTime(5.0));
        Assert.Equal(lockedStart, locked.GameTimeHours);

        var s = NewCompanionSession(unlocked: true);
        s.SetGameTimeHours(10.0);
        s.ClearDirty();
        Assert.True(s.AdvanceGameTime(5.0));
        Assert.Equal(10.0 + 5.0 / 5400.0 * 24.0, s.GameTimeHours, 9);
        Assert.False(s.IsDirty);

        double h = s.GameTimeHours;
        s.SetAway(true);
        Assert.False(s.AdvanceGameTime(5.0));
        s.SetAway(false);
        Assert.Equal(h, s.GameTimeHours);

        s.EnterOffline(T0);
        Assert.False(s.AdvanceGameTime(5.0));
        Assert.Equal(h, s.GameTimeHours);
        s.SettleOffline(T0.AddSeconds(1), autoClaim: true);

        s.UpdateCompanionSettings(s.CompanionSettings with { SkyTimeMode = CompanionStateSnapshot.SkyModeFixedTwilight });
        Assert.False(s.AdvanceGameTime(5.0));
        Assert.Equal(h, s.GameTimeHours);
    }

    [Theory]
    [InlineData(null, CompanionStateSnapshot.SkyModeGameCycle)]
    [InlineData("  ", CompanionStateSnapshot.SkyModeGameCycle)]
    [InlineData("real_time", CompanionStateSnapshot.SkyModeGameCycle)]
    [InlineData("game_cycle", CompanionStateSnapshot.SkyModeGameCycle)]
    [InlineData("fixed_twilight", CompanionStateSnapshot.SkyModeFixedTwilight)]
    [InlineData("invalid_mode", CompanionStateSnapshot.SkyModeFixedTwilight)]
    public void NormalizeSkyMode_MapsLegacyAndUnknownValues(string? input, string expected)
    {
        Assert.Equal(expected, SnapshotJson.NormalizeSkyMode(input));
    }

    [Fact]
    public void ForceWeather_SameKindExtendsAndKeepsIntensity()
    {
        var d = new WeatherDirector(new Random(1));
        double last = 0.0;
        d.ForceWeather(WeatherKind.Fireflies, 1800.0, isTunedByPlayer: true);
        d.Update(4.0, 4.0, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(1f, d.Intensity);
        d.Update(5.0, 9.0, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(1791.0, d.ActiveRemainingSeconds, 6);

        d.ForceWeather(WeatherKind.Fireflies, 1800.0, isTunedByPlayer: true);
        Assert.Equal(1f, d.Intensity);
        Assert.Equal(1800.0, d.ActiveRemainingSeconds, 6);
        Assert.Equal(WeatherKind.Fireflies, d.TunedKindForSave);
    }

    [Fact]
    public void ForceWeather_DifferentKindCrossfadesThenOpensTunedWeather()
    {
        var d = new WeatherDirector(new Random(1));
        double last = 0.0;
        d.ForceWeather(WeatherKind.LightRain, 1500.0);
        d.Update(4.0, 4.0, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Null(d.TunedKindForSave);

        d.ForceWeather(WeatherKind.MeteorShower, 1800.0, isTunedByPlayer: true);
        Assert.Equal(WeatherKind.LightRain, d.ActiveKind);
        Assert.Equal(WeatherKind.MeteorShower, d.TunedKindForSave);
        Assert.Equal(1800.0, d.ActiveRemainingSeconds, 6);

        d.Update(1.0, 5.0, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.InRange(d.Intensity, 0.45f, 0.55f);
        d.Update(1.5, 6.5, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(WeatherKind.MeteorShower, d.ActiveKind);
        Assert.Equal(0f, d.Intensity);
        Assert.True(d.IsTunedByPlayer);

        d.Update(4.0, 10.5, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(1f, d.Intensity);
    }

    [Fact]
    public void TunedWeather_ExpiresAndClearsSaveState_AndPausesWhileAway()
    {
        var d = new WeatherDirector(new Random(1));
        double last = 0.0;
        d.RestoreTunedWeather(WeatherKind.Fireflies, 10.0);
        Assert.Equal(WeatherKind.Fireflies, d.TunedKindForSave);

        d.Update(5.0, 5.0, ref last, true, isAway: true, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Equal(10.0, d.ActiveRemainingSeconds, 6);

        d.Update(5.0, 10.0, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        d.Update(5.0, 15.0, ref last, true, false, false, false, false, false, DayPhase.Night, new Random(1));
        Assert.Null(d.TunedKindForSave);
        Assert.False(d.IsTunedByPlayer);
        Assert.Equal(0.0, d.ActiveRemainingSeconds);
    }
}
