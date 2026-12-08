namespace DesktopRail.Core.Companion;

/// <summary>희귀 기상 종류(COMPANION_CONTENT_TECH.md 2.1절).</summary>
public enum WeatherKind
{
    Clear,
    LightRain,
    Fireflies,
    MeteorShower,
}

/// <summary>
/// 희귀 기상 연출 스케줄러(Godot 비의존, COMPANION_CONTENT_TECH.md 2.1절, 교차 검토 #10·#11).
/// - Clear 45~90분 유지(시간당 1회 미만) 뒤 25~35분(평균 30분)간 기상 발동, 전환 4초 보간.
/// - 부재·차고·최소화 중에는 타이머를 정지하고, 발동 시 AmbientEventBudget(90초 간격)을 공유한다.
/// </summary>
public sealed class WeatherDirector
{
    public const double ClearMinSec = 45.0 * 60.0;
    public const double ClearMaxSec = 90.0 * 60.0;
    public const double ActiveMinSec = 25.0 * 60.0;
    public const double ActiveMaxSec = 35.0 * 60.0;
    public const double TransitionSec = 4.0;

    private double _clearCountdownSec;
    private double _activeRemainingSec;

    public WeatherDirector(Random? rng = null)
    {
        _clearCountdownSec = RollRange(rng ?? Random.Shared, ClearMinSec, ClearMaxSec);
    }

    public WeatherKind ActiveKind { get; private set; } = WeatherKind.Clear;
    public WeatherKind TargetKind { get; private set; } = WeatherKind.Clear;
    public float Intensity { get; private set; }
    public bool IsRainAudioActive => ActiveKind == WeatherKind.LightRain && Intensity > 0.01f;

    public void ForceWeather(WeatherKind kind, double durationSeconds = 1800.0)
    {
        if (kind == WeatherKind.Clear)
        {
            TargetKind = WeatherKind.Clear;
            _activeRemainingSec = 0.0;
            return;
        }
        ActiveKind = kind;
        TargetKind = kind;
        _activeRemainingSec = Math.Max(10.0, durationSeconds);
    }

    /// <summary>
    /// 매 프레임 기상 상태를 갱신한다. 새 기상이 시작된 프레임에 true를 반환한다.
    /// </summary>
    public bool Update(
        double deltaSeconds,
        double nowSeconds,
        ref double lastAmbientSeconds,
        bool isCompanionUnlocked,
        bool isAway,
        bool isInGarage,
        bool isCompactOrMinimized,
        bool isCutsceneActive,
        bool isAnyBubbleOpen,
        DayPhase phase,
        Random? rng = null)
    {
        double dt = Math.Clamp(deltaSeconds, 0.0, 5.0);

        if (!isCompanionUnlocked)
        {
            ActiveKind = WeatherKind.Clear;
            TargetKind = WeatherKind.Clear;
            Intensity = 0f;
            return false;
        }

        // 부재·차고·최소화 중에는 기상 타이머를 정지한다(교차 검토 #10).
        if (isAway || isInGarage || isCompactOrMinimized)
            return false;

        var random = rng ?? Random.Shared;
        bool startedNew = false;

        if (TargetKind != WeatherKind.Clear)
        {
            _activeRemainingSec = Math.Max(0.0, _activeRemainingSec - dt);
            Intensity = MathF.Min(1f, Intensity + (float)(dt / TransitionSec));
            if (_activeRemainingSec <= 0.0)
            {
                TargetKind = WeatherKind.Clear;
                _clearCountdownSec = RollRange(random, ClearMinSec, ClearMaxSec);
            }
        }
        else if (ActiveKind != WeatherKind.Clear)
        {
            Intensity = MathF.Max(0f, Intensity - (float)(dt / TransitionSec));
            if (Intensity <= 0.001f)
            {
                Intensity = 0f;
                ActiveKind = WeatherKind.Clear;
            }
        }
        else
        {
            _clearCountdownSec = Math.Max(0.0, _clearCountdownSec - dt);
            if (_clearCountdownSec <= 0.0)
            {
                bool canStart = AmbientEventBudget.CanStartAmbient(
                    nowSeconds,
                    lastAmbientSeconds,
                    isAway,
                    isInGarage,
                    isCompactOrMinimized,
                    isCutsceneActive,
                    isAnyBubbleOpen);
                if (canStart)
                {
                    WeatherKind picked = PickWeatherForPhase(phase, random);
                    ActiveKind = picked;
                    TargetKind = picked;
                    _activeRemainingSec = RollRange(random, ActiveMinSec, ActiveMaxSec);
                    Intensity = 0f;
                    lastAmbientSeconds = nowSeconds;
                    startedNew = true;
                }
            }
        }

        return startedNew;
    }

    public static WeatherKind PickWeatherForPhase(DayPhase phase, Random rng)
    {
        int roll = rng.Next(100);
        return phase switch
        {
            DayPhase.Morning or DayPhase.Day => WeatherKind.LightRain,
            DayPhase.Twilight => roll < 55 ? WeatherKind.LightRain : WeatherKind.Fireflies,
            DayPhase.Night => roll < 40 ? WeatherKind.LightRain
                : roll < 85 ? WeatherKind.Fireflies
                : WeatherKind.MeteorShower,
            _ => WeatherKind.LightRain,
        };
    }

    private static double RollRange(Random rng, double min, double max) =>
        min + rng.NextDouble() * Math.Max(0.0, max - min);
}
