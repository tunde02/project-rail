namespace DesktopRail.Core.Companion;

/// <summary>
/// 희귀 풍경 목격 스케줄러(Godot 비의존, COMPANION_CONTENT_TECH.md 2.5절, D-C2 B안).
/// - CompanionGate 해금 후 35~70분 간격으로 발동하며 AmbientEventBudget(90초 간격)을 공유한다.
/// - 통과 시간의 50% 이상이 노출 영역에 있었으면 자동 수집(CollectReason=AutoExposed),
///   통과 중 클릭 시 즉시 수집 + 소녀 코멘트(CollectReason=Clicked)를 반환한다.
/// </summary>
public sealed class RareSightingDirector
{
    public const double CooldownMinSec = 35.0 * 60.0;
    public const double CooldownMaxSec = 70.0 * 60.0;
    public const double AutoCollectExposureRatio = 0.50;

    private double _cooldownSec;
    private double _elapsedSec;
    private double _visibleExposedSec;
    private bool _collectedThisPass;

    public RareSightingDirector(Random? rng = null)
    {
        _cooldownSec = RollRange(rng ?? Random.Shared, CooldownMinSec, CooldownMaxSec);
    }

    public PostcardDefinition? Active { get; private set; }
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

    /// <summary>
    /// 매 프레임 희귀 풍경 진행을 갱신한다.
    /// 노출 50%+ 자동 수집이 성사된 프레임에 autoCollectedPostcard에 해당 엽서를 반환한다.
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
        bool isExposedInViewport,
        DayPhase phase,
        IReadOnlyCollection<string> discoveredIds,
        out PostcardDefinition? autoCollectedPostcard,
        Random? rng = null)
    {
        autoCollectedPostcard = null;
        double dt = Math.Clamp(deltaSeconds, 0.0, 5.0);

        if (!isCompanionUnlocked)
        {
            Active = null;
            return false;
        }

        if (isAway || isInGarage || isCompactOrMinimized)
            return false;

        var random = rng ?? Random.Shared;

        if (Active is not null)
        {
            _elapsedSec += dt;
            if (isExposedInViewport)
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
                nowSeconds,
                lastAmbientSeconds,
                isAway,
                isInGarage,
                isCompactOrMinimized,
                isCutsceneActive,
                isAnyBubbleOpen);
            if (!canStart)
                return false;

            var picked = PickForPhase(phase, discoveredIds, random);
            if (picked is not null)
            {
                Active = picked;
                _elapsedSec = 0.0;
                _visibleExposedSec = 0.0;
                _collectedThisPass = false;
                lastAmbientSeconds = nowSeconds;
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

    public static PostcardDefinition? PickForPhase(DayPhase phase, IReadOnlyCollection<string> discoveredIds, Random rng)
    {
        var eligible = new List<PostcardDefinition>(PostcardCatalog.All.Length);
        var undiscovered = new List<PostcardDefinition>(PostcardCatalog.All.Length);
        for (int i = 0; i < PostcardCatalog.All.Length; i++)
        {
            var item = PostcardCatalog.All[i];
            if (!item.AllowedPhases.Contains(phase)) continue;
            eligible.Add(item);
            if (!discoveredIds.Contains(item.Id))
                undiscovered.Add(item);
        }

        // 미수집 풍경이 있으면 75% 확률로 우선 등장시켜 장기 수집 피로도를 줄인다.
        var pool = (undiscovered.Count > 0 && rng.Next(100) < 75) ? undiscovered : eligible;
        if (pool.Count == 0) return null;
        return pool[rng.Next(pool.Count)];
    }

    private static double RollRange(Random rng, double min, double max) =>
        min + rng.NextDouble() * Math.Max(0.0, max - min);
}
