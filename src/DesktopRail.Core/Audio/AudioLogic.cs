namespace DesktopRail.Core.Audio;

/// <summary>3채널 오디오 구분(GDD 6.2, PHASE3D_TECH 6절).</summary>
public enum AudioChannel
{
    Asmr,
    Bgm,
    Sfx,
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
