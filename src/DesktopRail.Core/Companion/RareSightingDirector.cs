namespace DesktopRail.Core.Companion;

/// <summary>희귀 풍경 감독이 매 프레임 받는 상태 묶음(COMPANION_V2_TECH.md 3.3절).</summary>
/// <param name="ActiveWeather">지금 하늘에 걸린 기상(조율 기상이 있으면 그것).</param>
/// <param name="IsWeatherTunedByPlayer">플레이어가 기상 조율기로 건 기상인지.</param>
/// <param name="ActiveMusicTrackId">선택된 오르골 곡 ID(없으면 null).</param>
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

/// <summary>
/// 희귀 풍경 목격 스케줄러(Godot 비의존, COMPANION_CONTENT_TECH.md 2.5절, D-C2 B안, COMPANION_V2_TECH.md 3.3절).
/// - CompanionGate 해금 후 35~70분 간격으로 발동하며 AmbientEventBudget(90초 간격)을 공유한다.
/// - 통과 시간의 50% 이상이 노출 영역에 있었으면 자동 수집(CollectReason=AutoExposed),
///   통과 중 클릭 시 즉시 수집 + 소녀 코멘트(CollectReason=Clicked)를 반환한다.
/// - 시간대·기상·오르골 3조건이 맞는 풍경만 후보로 삼고, 조건부 변종을 아직 못 봤으면 85%로 우선한다.
/// - 플레이어가 기상을 새로 조율한 순간(상승 에지) 딱 한 번 남은 대기를 5~12분 이하로 줄인다.
///   매 프레임 줄이면 300초로 수렴하므로(설계 리뷰 #24) 에지를 소비 표시로 막고, 세이브에서 복원한 조율 기상은 에지로 치지 않는다.
/// </summary>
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
    /// <summary>다음 풍경까지 남은 대기(초).</summary>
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

    /// <summary>플레이어가 기상을 새로 조율하거나 다른 조율 기상으로 바꾼 순간 한 번만 남은 대기를 5~12분 이하로 줄인다.</summary>
    public void OnPlayerWeatherTuned(WeatherKind kind, Random? rng = null)
    {
        if (kind == WeatherKind.Clear) return;
        if (_tunedEdgeConsumed && (_consumedTunedKind is null || _consumedTunedKind == kind)) return;
        _cooldownSec = Math.Min(_cooldownSec, RollRange(rng ?? Random.Shared, TunedCooldownMinSec, TunedCooldownMaxSec));
        _tunedEdgeConsumed = true;
        _consumedTunedKind = kind;
    }

    /// <summary>플레이어가 기상을 새로 조율한 순간 한 번만 남은 대기를 5~12분 이하로 줄인다.</summary>
    public void OnPlayerWeatherTuned(Random? rng = null)
    {
        if (_tunedEdgeConsumed) return;
        _cooldownSec = Math.Min(_cooldownSec, RollRange(rng ?? Random.Shared, TunedCooldownMinSec, TunedCooldownMaxSec));
        _tunedEdgeConsumed = true;
        _consumedTunedKind = null;
    }

    /// <summary>세이브에서 복원한 조율 기상은 새 조율 에지로 치지 않는다.</summary>
    public void MarkTunedWeatherRestored(WeatherKind kind = WeatherKind.Clear)
    {
        _tunedEdgeConsumed = true;
        _consumedTunedKind = kind == WeatherKind.Clear ? null : kind;
    }

    /// <summary>
    /// 매 프레임 희귀 풍경 진행을 갱신한다.
    /// 노출 50%+ 자동 수집이 성사된 프레임에 autoCollectedPostcard에 해당 엽서를 반환한다.
    /// </summary>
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

        // 조율 에지: 조율 기상이 켜진 첫 프레임이나 다른 조율 기상으로 바뀐 순간 한 번만 쿨다운을 줄이고, 꺼지면 다시 장전한다.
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

    /// <summary>통과 중인 희귀 풍경을 사용자가 클릭했을 때 즉시 수집 마킹 및 엽서 정보를 반환한다.</summary>
    public PostcardDefinition? TryClickActive()
    {
        if (Active is null) return null;
        _collectedThisPass = true;
        return Active;
    }

    /// <summary>
    /// 시간대·기상·오르골 3조건이 모두 맞는 풍경 중 하나를 고른다.
    /// 아직 못 본 조건부 변종이 있으면 85%로 그중에서, 아니면 못 본 풍경을 75%로 우선한다.
    /// </summary>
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
