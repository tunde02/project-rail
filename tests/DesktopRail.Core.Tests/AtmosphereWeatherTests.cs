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
    public void WeatherDirector_DayPhaseOnlyPicksLightRain()
    {
        var rng = new Random(123);
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal(WeatherKind.LightRain, WeatherDirector.PickWeatherForPhase(DayPhase.Morning, rng));
            Assert.Equal(WeatherKind.LightRain, WeatherDirector.PickWeatherForPhase(DayPhase.Day, rng));
        }
    }
}
