namespace DesktopRail.Core.Companion;

/// <summary>
/// 희귀 기상 종류(COMPANION_CONTENT_TECH.md 2.1절, COMPANION_V2_TECH 2.3절). 기존 값의 순서는 바꾸지 않는다
/// (Clear=0, LightRain=1, Fireflies=2, MeteorShower=3). 단위 ④가 조율 기상 3종을 뒤에 덧붙였다.
/// </summary>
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

/// <summary>
/// 희귀 기상 연출 스케줄러(Godot 비의존, COMPANION_CONTENT_TECH.md 2.1절, 교차 검토 #10·#11).
/// - Clear 45~90분 유지(시간당 1회 미만) 뒤 25~35분(평균 30분)간 기상 발동, 전환 4초 보간.
/// - 부재·차고·최소화 중에는 타이머를 정지하고, 발동 시 AmbientEventBudget(90초 간격)을 공유한다.
/// - v2 단위 ②: 기상 조율기가 ForceWeather(kind, 1800, isTunedByPlayer: true)로 연다(교차 보간·같은 기상 연장·저장 복원).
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

    // 다른 기상이 떠 있을 때 조율하면 먼저 짧게 페이드아웃한 뒤 이어서 켤 기상(교차 보간, COMPANION_V2_TECH 2.3절 5항).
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
    /// <summary>빗소리를 깔 기상인지(가랑비·여우비).</summary>
    public bool IsRainAudioActive => (ActiveKind == WeatherKind.LightRain || ActiveKind == WeatherKind.SunshowerSparkle) && Intensity > 0.01f;

    /// <summary>지금(또는 교차 전환 뒤) 열릴 기상이 플레이어가 기상 조율기로 연 것인지.</summary>
    public bool IsTunedByPlayer { get; private set; }

    /// <summary>열려 있는(또는 교차 전환 대기 중인) 기상의 남은 시간(초). 맑음이면 0.</summary>
    public double ActiveRemainingSeconds =>
        _queuedKind is not null ? _queuedDurationSec
        : TargetKind != WeatherKind.Clear ? _activeRemainingSec
        : 0.0;

    /// <summary>저장할 조율 기상(플레이어가 연 것만). 자연 기상이거나 끝났으면 null.</summary>
    public WeatherKind? TunedKindForSave =>
        _queuedKind is { } q ? (_queuedTuned ? q : null)
        : IsTunedByPlayer && TargetKind != WeatherKind.Clear ? TargetKind
        : null;

    /// <summary>
    /// 기상을 강제로 연다. 이미 다른 기상이 보이면 짧게(2초) 페이드아웃한 뒤 새 기상을 Intensity 0→1로 4초 보간한다.
    /// 같은 기상이면 세기를 유지한 채 남은 시간만 새로 잡는다(연장). Clear는 현재 기상을 끈다.
    /// </summary>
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

    /// <summary>앱 시작 시 저장된 조율 기상(TunedWeatherKind/RemainingSec)을 이어서 연다.</summary>
    public void RestoreTunedWeather(WeatherKind kind, double remainingSeconds)
    {
        if (kind == WeatherKind.Clear || double.IsNaN(remainingSeconds) || remainingSeconds <= 0.0) return;
        ForceWeather(kind, Math.Min(remainingSeconds, WeatherTunerCatalog.DurationSeconds), isTunedByPlayer: true);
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
            _queuedKind = null;
            IsTunedByPlayer = false;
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
                IsTunedByPlayer = false;
                _clearCountdownSec = RollRange(random, ClearMinSec, ClearMaxSec);
            }
        }
        else if (ActiveKind != WeatherKind.Clear)
        {
            // 교차 전환 중이면 짧게(2초) 걷어 내고 바로 다음 기상을 켠다.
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

    /// <summary>
    /// 자연 기상 분포(단위 ④, 백분율). 해가 있는 아침·낮은 4기상(여우비 포함, 반딧불이·별똥별 없음),
    /// 황혼은 5기상, 밤은 5기상(별똥별 포함, 해가 없어 여우비 없음). 가랑비가 늘 가장 흔하다.
    /// </summary>
    public static WeatherKind PickWeatherForPhase(DayPhase phase, Random rng)
    {
        int roll = rng.Next(100);
        return phase switch
        {
            // 가랑비 50 · 여우비 25 · 황금 증기 15 · 서리눈 10
            DayPhase.Morning or DayPhase.Day => roll < 50 ? WeatherKind.LightRain
                : roll < 75 ? WeatherKind.SunshowerSparkle
                : roll < 90 ? WeatherKind.GoldenSteamMist
                : WeatherKind.FrostSnow,
            // 가랑비 35 · 반딧불이 30 · 여우비 15 · 황금 증기 10 · 서리눈 10
            DayPhase.Twilight => roll < 35 ? WeatherKind.LightRain
                : roll < 65 ? WeatherKind.Fireflies
                : roll < 80 ? WeatherKind.SunshowerSparkle
                : roll < 90 ? WeatherKind.GoldenSteamMist
                : WeatherKind.FrostSnow,
            // 가랑비 25 · 반딧불이 35 · 별똥별 15 · 서리눈 15 · 황금 증기 10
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
