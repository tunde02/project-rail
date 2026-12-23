namespace DesktopRail.Core.Companion;

public enum WeatherKind
{
    Clear,
    LightRain,
    Fireflies,
    MeteorShower,
    FrostSnow,
    GoldenSteamMist,
    SunshowerSparkle,
}

public sealed class WeatherDirector
{
    public const double ClearMinSec = 45.0 * 60.0;
    public const double ClearMaxSec = 90.0 * 60.0;
    public const double ActiveMinSec = 25.0 * 60.0;
    public const double ActiveMaxSec = 35.0 * 60.0;
    public const double TransitionSec = 4.0;

    private double _clearCountdownSec;
    private double _activeRemainingSec;

     private WeatherKind? _queuedKind;
    private double _queuedDurationSec;
    private bool _queuedTuned;

    public WeatherDirector(Random? rng = null)
    {
        _clearCountdownSec = RollRange(rng ?? Random.Shared, ClearMinSec, ClearMaxSec);
    }

    public WeatherKind ActiveKind { get; private set; } = WeatherKind.Clear;
    public WeatherKind TargetKind { get; private set; } = WeatherKind.Clear;
    public float Intensity { get; private set; }
     public bool IsRainAudioActive => (ActiveKind == WeatherKind.LightRain || ActiveKind == WeatherKind.SunshowerSparkle) && Intensity > 0.01f;

     public bool IsTunedByPlayer { get; private set; }

     public double ActiveRemainingSeconds =>
        _queuedKind is not null ? _queuedDurationSec
        : TargetKind != WeatherKind.Clear ? _activeRemainingSec
        : 0.0;

     public WeatherKind? TunedKindForSave =>
        _queuedKind is { } q ? (_queuedTuned ? q : null)
        : IsTunedByPlayer && TargetKind != WeatherKind.Clear ? TargetKind
        : null;

        public void ForceWeather(WeatherKind kind, double durationSeconds = 1800.0, bool isTunedByPlayer = false)
    {
        if (kind == WeatherKind.Clear)
        {
            TargetKind = WeatherKind.Clear;
            _activeRemainingSec = 0.0;
            _queuedKind = null;
            IsTunedByPlayer = false;
            return;
        }

        double duration = Math.Max(10.0, double.IsNaN(durationSeconds) ? 10.0 : durationSeconds);
        if (ActiveKind == kind && _queuedKind is null)
        {
            TargetKind = kind;
            _activeRemainingSec = duration;
            IsTunedByPlayer = isTunedByPlayer;
            return;
        }

        if (ActiveKind != WeatherKind.Clear && Intensity > 0.001f)
        {
            TargetKind = WeatherKind.Clear;
            _activeRemainingSec = 0.0;
            _queuedKind = kind;
            _queuedDurationSec = duration;
            _queuedTuned = isTunedByPlayer;
            IsTunedByPlayer = false;
            return;
        }

        _queuedKind = null;
        ActiveKind = kind;
        TargetKind = kind;
        Intensity = 0f;
        _activeRemainingSec = duration;
        IsTunedByPlayer = isTunedByPlayer;
    }

     public void RestoreTunedWeather(WeatherKind kind, double remainingSeconds)
    {
        if (kind == WeatherKind.Clear || double.IsNaN(remainingSeconds) || remainingSeconds <= 0.0) return;
        ForceWeather(kind, Math.Min(remainingSeconds, WeatherTunerCatalog.DurationSeconds), isTunedByPlayer: true);
    }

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
            _queuedKind = null;
            IsTunedByPlayer = false;
            return false;
        }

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
                IsTunedByPlayer = false;
                _clearCountdownSec = RollRange(random, ClearMinSec, ClearMaxSec);
            }
        }
        else if (ActiveKind != WeatherKind.Clear)
        {
                     double fadeSec = _queuedKind is not null ? TransitionSec * 0.5 : TransitionSec;
            Intensity = MathF.Max(0f, Intensity - (float)(dt / fadeSec));
            if (Intensity <= 0.001f)
            {
                Intensity = 0f;
                ActiveKind = WeatherKind.Clear;
                if (_queuedKind is { } next)
                {
                    _queuedKind = null;
                    ActiveKind = next;
                    TargetKind = next;
                    _activeRemainingSec = _queuedDurationSec;
                    IsTunedByPlayer = _queuedTuned;
                }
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
                     DayPhase.Morning or DayPhase.Day => roll < 50 ? WeatherKind.LightRain
                : roll < 75 ? WeatherKind.SunshowerSparkle
                : roll < 90 ? WeatherKind.GoldenSteamMist
                : WeatherKind.FrostSnow,
                     DayPhase.Twilight => roll < 35 ? WeatherKind.LightRain
                : roll < 65 ? WeatherKind.Fireflies
                : roll < 80 ? WeatherKind.SunshowerSparkle
                : roll < 90 ? WeatherKind.GoldenSteamMist
                : WeatherKind.FrostSnow,
                     DayPhase.Night => roll < 25 ? WeatherKind.LightRain
                : roll < 60 ? WeatherKind.Fireflies
                : roll < 75 ? WeatherKind.MeteorShower
                : roll < 90 ? WeatherKind.FrostSnow
                : WeatherKind.GoldenSteamMist,
            _ => WeatherKind.LightRain,
        };
    }

    private static double RollRange(Random rng, double min, double max) =>
        min + rng.NextDouble() * Math.Max(0.0, max - min);
}
