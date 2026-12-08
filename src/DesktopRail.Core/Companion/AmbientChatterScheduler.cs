using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

/// <summary>
/// 승무원·태엽 소녀 자율 미니 잡담 스케줄러(Godot 비의존, COMPANION_CONTENT_TECH.md 2.3절).
/// - CompanionGate.IsUnlocked(「기쁨」 해금) 이후에만 발동하며, 일지·세이브에 부작용을 주지 않는다.
/// - AmbientEventBudget.CanStartAmbient(90초 최소 간격 + 부재/차고/최소화/컷신/큰 말풍선 차단)을 준수한다.
/// - 일반 뷰(allowTwoLines=false)에서는 1줄 대사만 선택하고, 확대 외부 뷰에서만 2줄 대사를 허용한다(교차 검토 #9).
/// </summary>
public sealed class AmbientChatterScheduler
{
    public const double SingleLineDurationSec = 7.0;
    public const double FirstOfTwoLineDurationSec = 3.5;
    public const double TwoLineTotalDurationSec = 8.0;
    public const double FadeInDurationSec = 0.25;
    public const double FadeOutDurationSec = 0.80;

    public const double InitialDelayMinSec = 90.0;
    public const double InitialDelayMaxSec = 150.0;
    public const double IntervalMinSec = 180.0;
    public const double IntervalMaxSec = 360.0;

    private readonly GirlChatCatalog _catalog;
    private readonly Queue<string> _pendingTriggers = new();
    private double _nextIntervalCountdown;
    private int _lastKeystrokeMilestone;
    private bool _milestoneInitialized;

    public AmbientChatterScheduler(GirlChatCatalog catalog, Random? rng = null)
    {
        _catalog = catalog ?? GirlChatCatalog.Empty;
        _nextIntervalCountdown = RollRange(rng ?? Random.Shared, InitialDelayMinSec, InitialDelayMaxSec);
    }

    public GirlChatEntry? ActiveEntry { get; private set; }
    public double ActiveElapsedSec { get; private set; }
    public bool IsActive => ActiveEntry is not null;

    public double ActiveDurationSec =>
        ActiveEntry is null ? 0.0
        : ActiveEntry.Lines.Count >= 2 ? TwoLineTotalDurationSec
        : SingleLineDurationSec;

    public int ActiveLineIndex
    {
        get
        {
            if (ActiveEntry is null || ActiveEntry.Lines.Count <= 1)
                return 0;
            return ActiveElapsedSec >= FirstOfTwoLineDurationSec ? 1 : 0;
        }
    }

    public DialogueLine? ActiveLine =>
        ActiveEntry is null || ActiveEntry.Lines.Count == 0
            ? null
            : ActiveEntry.Lines[Math.Clamp(ActiveLineIndex, 0, ActiveEntry.Lines.Count - 1)];

    public float FadeAlpha
    {
        get
        {
            if (ActiveEntry is null) return 0f;
            double dur = ActiveDurationSec;
            if (dur <= 0.0) return 0f;
            if (ActiveElapsedSec < FadeInDurationSec)
                return (float)Math.Clamp(ActiveElapsedSec / FadeInDurationSec, 0.0, 1.0);
            double remain = dur - ActiveElapsedSec;
            if (remain < FadeOutDurationSec)
                return (float)Math.Clamp(remain / FadeOutDurationSec, 0.0, 1.0);
            return 1f;
        }
    }

    public void Dismiss()
    {
        ActiveEntry = null;
        ActiveElapsedSec = 0.0;
    }

    /// <summary>날씨 시작·포모도로 완료 등 단발성 트리거를 예약한다(중복 예약 방지).</summary>
    public void RequestTrigger(string trigger)
    {
        if (string.IsNullOrWhiteSpace(trigger)) return;
        if (_pendingTriggers.Count >= 4) return;
        if (!_pendingTriggers.Contains(trigger))
            _pendingTriggers.Enqueue(trigger);
    }

    /// <summary>
    /// 매 프레임 스케줄러를 갱신한다. 새 잡담이 시작되면 true를 반환하고 lastAmbientSeconds를 갱신한다.
    /// </summary>
    public bool Update(
        double deltaSeconds,
        double nowSeconds,
        ref double lastAmbientSeconds,
        bool isCompanionUnlocked,
        bool autonomousEnabled,
        bool isAway,
        bool isInGarage,
        bool isCompactOrMinimized,
        bool isCutsceneActive,
        bool isAnyBubbleOpen,
        bool allowTwoLines,
        int keystrokesToday,
        GirlChatContext ctx,
        Random? rng = null)
    {
        double dt = Math.Clamp(deltaSeconds, 0.0, 5.0);

        // 1,000타 마일스톤 추적(초기값 동기화 및 자정 롤오버 대응)
        int currentMilestone = Math.Max(0, keystrokesToday) / 1000;
        if (!_milestoneInitialized)
        {
            _lastKeystrokeMilestone = currentMilestone;
            _milestoneInitialized = true;
        }
        else if (currentMilestone < _lastKeystrokeMilestone)
        {
            _lastKeystrokeMilestone = currentMilestone;
        }
        else if (currentMilestone > _lastKeystrokeMilestone)
        {
            _lastKeystrokeMilestone = currentMilestone;
            if (isCompanionUnlocked && autonomousEnabled)
                RequestTrigger("keystrokes_1000");
        }

        bool blocked = !isCompanionUnlocked
            || !autonomousEnabled
            || isAway
            || isInGarage
            || isCompactOrMinimized
            || isCutsceneActive
            || isAnyBubbleOpen;

        if (blocked)
        {
            if (IsActive)
                Dismiss();
            return false;
        }

        // 활성 미니 잡담 진행 및 자동 페이드아웃 종료
        if (IsActive)
        {
            ActiveElapsedSec += dt;
            if (ActiveElapsedSec >= ActiveDurationSec)
                Dismiss();
            return false;
        }

        if (_catalog.Entries.Count == 0)
            return false;

        _nextIntervalCountdown = Math.Max(0.0, _nextIntervalCountdown - dt);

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

        int maxLines = allowTwoLines ? 2 : 1;
        var random = rng ?? Random.Shared;

        // 1) 예약된 이벤트 트리거 우선 소비
        while (_pendingTriggers.Count > 0)
        {
            string trig = _pendingTriggers.Dequeue();
            var picked = _catalog.PickNext(ctx, random, triggerFilter: trig, maxAllowedLines: maxLines);
            if (picked is not null)
            {
                StartEntry(picked, nowSeconds, ref lastAmbientSeconds, random);
                return true;
            }
        }

        // 2) 일반 주기 잡담
        if (_nextIntervalCountdown <= 0.0)
        {
            var picked = _catalog.PickNext(ctx, random, triggerFilter: "interval", maxAllowedLines: maxLines);
            if (picked is not null)
            {
                StartEntry(picked, nowSeconds, ref lastAmbientSeconds, random);
                return true;
            }
            // 현재 컨텍스트에 맞는 대사가 없으면 짧게 재시도 대기
            _nextIntervalCountdown = 60.0;
        }

        return false;
    }

    private void StartEntry(GirlChatEntry entry, double nowSeconds, ref double lastAmbientSeconds, Random rng)
    {
        ActiveEntry = entry;
        ActiveElapsedSec = 0.0;
        lastAmbientSeconds = nowSeconds;
        _nextIntervalCountdown = RollRange(rng, IntervalMinSec, IntervalMaxSec);
    }

    private static double RollRange(Random rng, double min, double max) =>
        min + rng.NextDouble() * Math.Max(0.0, max - min);
}
