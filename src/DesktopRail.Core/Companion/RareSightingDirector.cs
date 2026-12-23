namespace DesktopRail.Core.Companion;

public readonly record struct SightingUpdateContext(
    double DeltaSeconds,
    double NowSeconds,
    bool IsCompanionUnlocked,
    bool IsAway,
    bool IsInGarage,
    bool IsCompactOrMinimized,
    bool IsCutsceneActive,
    bool IsAnyBubbleOpen,
    bool IsExposedInViewport,
    DayPhase Phase,
    IReadOnlyCollection<string> DiscoveredIds,
    WeatherKind ActiveWeather,
    bool IsWeatherTunedByPlayer,
    string? ActiveMusicTrackId);

public sealed class RareSightingDirector
{
    public const double CooldownMinSec = 35.0 * 60.0;
    public const double CooldownMaxSec = 70.0 * 60.0;
    public const double AutoCollectExposureRatio = 0.50;
    public const double TunedCooldownMinSec = 300.0;
    public const double TunedCooldownMaxSec = 720.0;
    public const int UndiscoveredVariantPriorityPercent = 85;
    public const int UndiscoveredPriorityPercent = 75;

    private double _cooldownSec;
    private bool _tunedEdgeConsumed;
    private WeatherKind? _consumedTunedKind;
    private double _elapsedSec;
    private double _visibleExposedSec;
    private bool _collectedThisPass;

    public RareSightingDirector(Random? rng = null)
    {
        _cooldownSec = RollRange(rng ?? Random.Shared, CooldownMinSec, CooldownMaxSec);
    }

    public PostcardDefinition? Active { get; private set; }
     public double CooldownSeconds => _cooldownSec;
    public bool IsActive => Active is not null;
    public double Progress =>
        Active is null || Active.DurationSeconds <= 0.0
            ? 0.0
            : Math.Clamp(_elapsedSec / Active.DurationSeconds, 0.0, 1.0);
    public double ExposureRatio =>
        Active is null || Active.DurationSeconds <= 0.0
            ? 0.0
            : Math.Clamp(_visibleExposedSec / Active.DurationSeconds, 0.0, 1.0);

    public bool ForceSpawn(string postcardId)
    {
        var def = PostcardCatalog.FindById(postcardId);
        if (def is null) return false;
        Active = def;
        _elapsedSec = 0.0;
        _visibleExposedSec = 0.0;
        _collectedThisPass = false;
        return true;
    }

     public void OnPlayerWeatherTuned(WeatherKind kind, Random? rng = null)
    {
        if (kind == WeatherKind.Clear) return;
        if (_tunedEdgeConsumed && (_consumedTunedKind is null || _consumedTunedKind == kind)) return;
        _cooldownSec = Math.Min(_cooldownSec, RollRange(rng ?? Random.Shared, TunedCooldownMinSec, TunedCooldownMaxSec));
        _tunedEdgeConsumed = true;
        _consumedTunedKind = kind;
    }

     public void OnPlayerWeatherTuned(Random? rng = null)
    {
        if (_tunedEdgeConsumed) return;
        _cooldownSec = Math.Min(_cooldownSec, RollRange(rng ?? Random.Shared, TunedCooldownMinSec, TunedCooldownMaxSec));
        _tunedEdgeConsumed = true;
        _consumedTunedKind = null;
    }

     public void MarkTunedWeatherRestored(WeatherKind kind = WeatherKind.Clear)
    {
        _tunedEdgeConsumed = true;
        _consumedTunedKind = kind == WeatherKind.Clear ? null : kind;
    }

        public bool Update(
        in SightingUpdateContext ctx,
        ref double lastAmbientSeconds,
        out PostcardDefinition? autoCollectedPostcard,
        Random? rng = null)
    {
        autoCollectedPostcard = null;
        double dt = Math.Clamp(ctx.DeltaSeconds, 0.0, 5.0);

        if (!ctx.IsCompanionUnlocked)
        {
            Active = null;
            return false;
        }

        var random = rng ?? Random.Shared;

             if (ctx.IsWeatherTunedByPlayer && ctx.ActiveWeather != WeatherKind.Clear)
        {
            if (!_tunedEdgeConsumed)
                OnPlayerWeatherTuned(ctx.ActiveWeather, random);
            else if (_consumedTunedKind is null)
                _consumedTunedKind = ctx.ActiveWeather;
            else if (_consumedTunedKind != ctx.ActiveWeather)
                OnPlayerWeatherTuned(ctx.ActiveWeather, random);
        }
        else
        {
            _tunedEdgeConsumed = false;
            _consumedTunedKind = null;
        }

        if (ctx.IsAway || ctx.IsInGarage || ctx.IsCompactOrMinimized)
            return false;

        if (Active is not null)
        {
            _elapsedSec += dt;
            if (ctx.IsExposedInViewport)
                _visibleExposedSec += dt;

            if (!_collectedThisPass && ExposureRatio >= AutoCollectExposureRatio)
            {
                _collectedThisPass = true;
                autoCollectedPostcard = Active;
            }

            if (_elapsedSec >= Active.DurationSeconds)
            {
                Active = null;
                _elapsedSec = 0.0;
                _visibleExposedSec = 0.0;
                _collectedThisPass = false;
                _cooldownSec = RollRange(random, CooldownMinSec, CooldownMaxSec);
            }
            return false;
        }

        _cooldownSec = Math.Max(0.0, _cooldownSec - dt);
        if (_cooldownSec <= 0.0)
        {
            bool canStart = AmbientEventBudget.CanStartAmbient(
                ctx.NowSeconds,
                lastAmbientSeconds,
                ctx.IsAway,
                ctx.IsInGarage,
                ctx.IsCompactOrMinimized,
                ctx.IsCutsceneActive,
                ctx.IsAnyBubbleOpen);
            if (!canStart)
                return false;

            var picked = PickForContext(ctx.Phase, ctx.ActiveWeather, ctx.ActiveMusicTrackId, ctx.DiscoveredIds, random);
            if (picked is not null)
            {
                Active = picked;
                _elapsedSec = 0.0;
                _visibleExposedSec = 0.0;
                _collectedThisPass = false;
                lastAmbientSeconds = ctx.NowSeconds;
                return true;
            }
            _cooldownSec = 300.0;
        }

        return false;
    }

     public PostcardDefinition? TryClickActive()
    {
        if (Active is null) return null;
        _collectedThisPass = true;
        return Active;
    }

        public static PostcardDefinition? PickForContext(
        DayPhase phase,
        WeatherKind activeWeather,
        string? activeMusicTrackId,
        IReadOnlyCollection<string> discoveredIds,
        Random rng)
    {
        var eligible = new List<PostcardDefinition>(PostcardCatalog.All.Length);
        var undiscovered = new List<PostcardDefinition>(PostcardCatalog.All.Length);
        var undiscoveredVariants = new List<PostcardDefinition>(PostcardCatalog.All.Length);
        for (int i = 0; i < PostcardCatalog.All.Length; i++)
        {
            var item = PostcardCatalog.All[i];
            if (!item.Matches(phase, activeWeather, activeMusicTrackId)) continue;
            eligible.Add(item);
            if (discoveredIds.Contains(item.Id)) continue;
            undiscovered.Add(item);
            if (item.IsConditionalVariant)
                undiscoveredVariants.Add(item);
        }

        List<PostcardDefinition> pool;
        if (undiscoveredVariants.Count > 0 && rng.Next(100) < UndiscoveredVariantPriorityPercent)
            pool = undiscoveredVariants;
        else if (undiscovered.Count > 0 && rng.Next(100) < UndiscoveredPriorityPercent)
            pool = undiscovered;
        else
            pool = eligible;
        if (pool.Count == 0) return null;
        return pool[rng.Next(pool.Count)];
    }

    private static double RollRange(Random rng, double min, double max) =>
        min + rng.NextDouble() * Math.Max(0.0, max - min);
}
