namespace DesktopRail.Core.Audio;

/// <summary>3채널 오디오 구분(GDD 6.2, PHASE3D_TECH 6절).</summary>
public enum AudioChannel
{
    Asmr,
    Bgm,
    Sfx,
}

/// <summary>
/// ASMR 버스 아래 5개 설비 환경음 하위 채널(COMPANION_V2_TECH 2.4절, #26).
/// 마스터 ASMR 버스(AudioChannel.Asmr) 볼륨·음소거는 그대로 두고, 채널마다 별도 플레이어 볼륨을 곱한다.
/// </summary>
public enum AsmrLayerChannel
{
    Rail,
    Rain,
    Firebox,
    Clocktower,
    NightWind,
}

/// <summary>
/// 0..1 정규화 볼륨과 데시벨·음소거·메뉴 단계(0/25/50/75/100%) 변환 순수 로직.
/// 볼륨 0은 LinearToDb(-inf) 대신 음소거로 처리한다(PHASE3D_TECH 6.2절).
/// </summary>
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

    /// <summary>기상 빗소리 연동 시 기상 세기에 곱하는 빗소리 볼륨(단위 3 빗소리 ASMR과 같은 0.65).</summary>
    public const float WeatherRainGain = 0.65f;

    /// <summary>이 값 이하이면 플레이어를 Stop()한다.</summary>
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

    /// <summary>
    /// 하위 채널 하나의 실제 플레이어 볼륨(0..1, 마스터 ASMR 버스 볼륨은 따로 곱해진다). 0이면 Stop() 대상.
    /// - 부재·차고 중에는 모두 0.
    /// - Rail: 주행 페이드(railFade, 정차·정지 때 0) × 선로 볼륨.
    /// - Rain: 기상 빗소리 연동이 켜져 있으면 max(기상 빗소리 세기 × 0.65, 빗소리 볼륨), 꺼져 있으면 빗소리 볼륨만.
    /// - Firebox·Clocktower·NightWind: 연속 루프 × 각 볼륨(정차 중에도 울린다).
    /// </summary>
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

    /// <summary>유효 볼륨이 0이라 플레이어를 멈춰야 하는지.</summary>
    public static bool ShouldStopLayer(float effectiveVolume) => effectiveVolume <= LayerStopThreshold;
}

/// <summary>
/// 같은 SFX가 짧은 시간(기본 0.3초) 안에 겹쳐 울리는 것을 막는 쿨다운 추적기(PHASE3D_TECH 6.2절).
/// </summary>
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

/// <summary>
/// ASMR·BGM 재생 허용 판정(PHASE3D_TECH 6.2절).
/// - ASMR: 주행 중이고 차고·부재(잠금)가 아닐 때만 재생.
/// - BGM: 차고·부재(잠금)가 아닐 때 재생.
/// </summary>
public static class AmbientPlaybackPolicy
{
    public static bool ShouldPlayAsmr(TrainMotionState motionState, bool isInGarage, bool isAway) =>
        !isAway && !isInGarage && motionState == TrainMotionState.Running;

    public static bool ShouldPlayBgm(bool isInGarage, bool isAway) =>
        !isAway && !isInGarage;
}
