namespace DesktopRail.Core.Audio;

public enum AudioChannel
{
    Asmr,
    Bgm,
    Sfx,
}

public enum AsmrLayerChannel
{
    Rail,
    Rain,
    Firebox,
    Clocktower,
    NightWind,
}

public static class AudioMath
{
    public const float MuteThreshold = 0.0001f;
    public const float MinDb = -80f;
    public static readonly int[] MenuVolumeSteps = { 0, 25, 50, 75, 100 };

    public static (float Db, bool EffectiveMute) LinearToDbOrMute(float linear, bool muted)
    {
        float clamped = SnapshotJson.SanitizeVolume(linear, 0f);
        if (muted || clamped <= MuteThreshold)
            return (MinDb, true);

        float db = 20f * MathF.Log10(clamped);
        if (float.IsNaN(db) || float.IsInfinity(db) || db < MinDb)
            return (MinDb, true);

        return (db, false);
    }

    public static float PercentToLinear(int percent) =>
        Math.Clamp(percent, 0, 100) / 100f;

    public static int LinearToPercent(float linear) =>
        (int)MathF.Round(SnapshotJson.SanitizeVolume(linear, 0f) * 100f);

    public static float GetVolume(AudioSettingsSnapshot settings, AudioChannel channel) => channel switch
    {
        AudioChannel.Asmr => settings.AsmrVolume,
        AudioChannel.Bgm => settings.BgmVolume,
        AudioChannel.Sfx => settings.SfxVolume,
        _ => 0f,
    };

    public static bool IsMuted(AudioSettingsSnapshot settings, AudioChannel channel) => channel switch
    {
        AudioChannel.Asmr => settings.AsmrMuted,
        AudioChannel.Bgm => settings.BgmMuted,
        AudioChannel.Sfx => settings.SfxMuted,
        _ => true,
    };

    public static AudioSettingsSnapshot WithVolume(AudioSettingsSnapshot settings, AudioChannel channel, float linear)
    {
        float v = SnapshotJson.SanitizeVolume(linear, 0f);
        return channel switch
        {
            AudioChannel.Asmr => settings with { AsmrVolume = v },
            AudioChannel.Bgm => settings with { BgmVolume = v },
            AudioChannel.Sfx => settings with { SfxVolume = v },
            _ => settings,
        };
    }

    public static AudioSettingsSnapshot WithMuted(AudioSettingsSnapshot settings, AudioChannel channel, bool muted) => channel switch
    {
        AudioChannel.Asmr => settings with { AsmrMuted = muted },
        AudioChannel.Bgm => settings with { BgmMuted = muted },
        AudioChannel.Sfx => settings with { SfxMuted = muted },
        _ => settings,
    };

     public const float WeatherRainGain = 0.65f;

     public const float LayerStopThreshold = 0.001f;

    public static readonly AsmrLayerChannel[] AllAsmrLayers =
    {
        AsmrLayerChannel.Rail, AsmrLayerChannel.Rain, AsmrLayerChannel.Firebox,
        AsmrLayerChannel.Clocktower, AsmrLayerChannel.NightWind,
    };

    public static float GetLayerVolume(AudioSettingsSnapshot settings, AsmrLayerChannel layer) => layer switch
    {
        AsmrLayerChannel.Rail => settings.AsmrRailVolume,
        AsmrLayerChannel.Rain => settings.AsmrRainVolume,
        AsmrLayerChannel.Firebox => settings.AsmrFireboxVolume,
        AsmrLayerChannel.Clocktower => settings.AsmrClocktowerVolume,
        AsmrLayerChannel.NightWind => settings.AsmrNightWindVolume,
        _ => 0f,
    };

    public static AudioSettingsSnapshot WithLayerVolume(AudioSettingsSnapshot settings, AsmrLayerChannel layer, float linear)
    {
        float v = SnapshotJson.SanitizeVolume(linear, 0f);
        return layer switch
        {
            AsmrLayerChannel.Rail => settings with { AsmrRailVolume = v },
            AsmrLayerChannel.Rain => settings with { AsmrRainVolume = v },
            AsmrLayerChannel.Firebox => settings with { AsmrFireboxVolume = v },
            AsmrLayerChannel.Clocktower => settings with { AsmrClocktowerVolume = v },
            AsmrLayerChannel.NightWind => settings with { AsmrNightWindVolume = v },
            _ => settings,
        };
    }

           public static float ComputeEffectiveAsmrLayerVolume(
        AudioSettingsSnapshot settings,
        AsmrLayerChannel layer,
        bool isAway,
        bool isInGarage,
        float railFade,
        float weatherRainIntensity)
    {
        if (settings is null || isAway || isInGarage) return 0f;
        float volume = SnapshotJson.SanitizeVolume(GetLayerVolume(settings, layer), 0f);
        float result = layer switch
        {
            AsmrLayerChannel.Rail => Math.Clamp(railFade, 0f, 1f) * volume,
            AsmrLayerChannel.Rain => settings.AsmrRainWeatherLink
                ? MathF.Max(Math.Clamp(weatherRainIntensity, 0f, 1f) * WeatherRainGain, volume)
                : volume,
            _ => volume,
        };
        if (float.IsNaN(result) || result <= LayerStopThreshold) return 0f;
        return Math.Clamp(result, 0f, 1f);
    }

     public static bool ShouldStopLayer(float effectiveVolume) => effectiveVolume <= LayerStopThreshold;
}

public sealed class SfxCooldownTracker
{
    private readonly double _minIntervalSeconds;
    private readonly Dictionary<string, double> _lastPlayed = new(StringComparer.Ordinal);

    public SfxCooldownTracker(double minIntervalSeconds = 0.3)
    {
        _minIntervalSeconds = Math.Max(0.0, minIntervalSeconds);
    }

    public bool TryConsume(string sfxKey, double nowSeconds)
    {
        if (string.IsNullOrWhiteSpace(sfxKey) || double.IsNaN(nowSeconds) || double.IsInfinity(nowSeconds))
            return false;

        if (_lastPlayed.TryGetValue(sfxKey, out double last) && nowSeconds - last < _minIntervalSeconds)
            return false;

        _lastPlayed[sfxKey] = nowSeconds;
        return true;
    }

    public void Reset() => _lastPlayed.Clear();
}

public static class AmbientPlaybackPolicy
{
    public static bool ShouldPlayAsmr(TrainMotionState motionState, bool isInGarage, bool isAway) =>
        !isAway && !isInGarage && motionState == TrainMotionState.Running;

    public static bool ShouldPlayBgm(bool isInGarage, bool isAway) =>
        !isAway && !isInGarage;
}
