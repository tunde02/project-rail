namespace DesktopRail.Core;

/// <summary>
/// OS 전원·세션 전환 이벤트(DesktopListener → Main 프레임 드레인, docs/PHASE3_TECH.md 4.3절 H1).
/// </summary>
public enum DesktopSystemEvent
{
    SessionLocked,
    SessionUnlocked,
    PowerSuspend,
    PowerResume,
    SessionEnding,
    SessionEndingCancelled,
}

/// <summary>단일 프레임의 H1 오프라인 판정·실시간 진행 결과.</summary>
public readonly record struct FrameStepOutcome(
    bool SettledOffline,
    OfflineSettlement Settlement,
    bool AutoClaimedOffline,
    bool SessionEndingRequested,
    double AppliedRealtimeDelta,
    bool EnteredGarage = false,
    double AppliedWallDeltaSeconds = 0.0)
{
    // AppliedRealtimeDelta는 개발 배속(20~40배)이 곱해진 시뮬레이션 진행량이다.
    // AppliedWallDeltaSeconds는 배속을 곱하지 않은 실제 경과(0~5초)로, 포모도로 95% 실경과 검증과
    // 게임 내 90분 하루 주기는 반드시 이 값을 쓴다(COMPANION_V2_TECH 2.5·4절, 배속 실행에서 왜곡 방지).
}

/// <summary>
/// PHASE3_TECH.md 4.3절 H1 프레임 처리 계약 구현체.
/// 매 프레임 고정 순서: (1) 시스템 이벤트 드레인 → (2) 벽시계 30초 간격·잠금 60분 경계 오프라인 판정 → (3) 5초 상한 실시간 Tick.
/// 절전 복귀 큰 delta와 ApplyOffline의 이중 정산을 구조적으로 차단한다.
/// </summary>
public sealed class SessionFrameGuard
{
    /// <summary>단일 프레임 실시간 Tick delta 상한(초, H1).</summary>
    public const double MaxRealtimeDeltaSeconds = 5.0;

    /// <summary>OS 이벤트를 놓친 절전·프로세스 중단 1차 감지용 벽시계 간격 임계값(초, L-13).</summary>
    public const double WallClockGapThresholdSeconds = 30.0;

    /// <summary>
    /// 절전 진입 실패·Modern Standby 변형·30초 이내 복귀 등으로 PowerResume을 받지 못했을 때
    /// IsInGarage 영구 고착을 푸는 정상 프레임 연속 횟수(M-A).
    /// </summary>
    public const int SuspendSafetyResumeFrames = 2;

    private DateTimeOffset _lastFrameUtc;
    private DateTimeOffset? _lockedAtUtc;
    private bool _sessionEndingPending;
    private int _garageNormalFrameStreak;

    public SessionFrameGuard(DateTimeOffset initialUtc)
    {
        _lastFrameUtc = initialUtc;
    }

    public DateTimeOffset LastFrameUtc => _lastFrameUtc;
    public DateTimeOffset? LockedAtUtc => _lockedAtUtc;
    public bool IsSessionLocked => _lockedAtUtc.HasValue;
    public bool IsSessionEndingPending => _sessionEndingPending;

    public FrameStepOutcome ProcessFrame(
        GameSession session,
        double rawDeltaSeconds,
        double speedScale,
        double[] groupMultipliers,
        DateTimeOffset utcNow,
        IReadOnlyList<DesktopSystemEvent>? systemEvents = null,
        bool autoClaimBelowReportThreshold = true)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(groupMultipliers);

        bool wasInGarage = session.IsInGarage;

        double safeScale = double.IsNaN(speedScale) || double.IsInfinity(speedScale) || speedScale < 0.0
            ? 0.0
            : speedScale;

        DateTimeOffset? preUnlockLockedAt = _lockedAtUtc;
        bool unlockedNow = false;
        bool suspendedNow = false;
        bool powerResumed = false;
        bool sessionEnding = false;
        bool sessionEndingCancelled = false;

        // 1. OS 전원·세션 이벤트 드레인 (정산은 모든 이벤트를 반영한 뒤 한 번만 수행)
        if (systemEvents is not null)
        {
            for (int i = 0; i < systemEvents.Count; i++)
            {
                switch (systemEvents[i])
                {
                    case DesktopSystemEvent.SessionLocked:
                        session.SetAway(true);
                        _lockedAtUtc ??= utcNow;
                        _garageNormalFrameStreak = 0;
                        break;

                    case DesktopSystemEvent.SessionUnlocked:
                        // SetAway(false)는 잠금 중 60분 이내 멈춤 보정(M-B) 직후 적용해 부재 대사가 일지에 정확히 기록되게 한다.
                        _lockedAtUtc = null;
                        unlockedNow = true;
                        break;

                    case DesktopSystemEvent.PowerSuspend:
                        session.EnterOffline(utcNow);
                        suspendedNow = true;
                        _garageNormalFrameStreak = 0;
                        break;

                    case DesktopSystemEvent.PowerResume:
                        powerResumed = true;
                        _garageNormalFrameStreak = 0;
                        break;

                    case DesktopSystemEvent.SessionEnding:
                        session.EnterOffline(utcNow);
                        sessionEnding = true;
                        _sessionEndingPending = true;
                        _garageNormalFrameStreak = 0;
                        break;

                    case DesktopSystemEvent.SessionEndingCancelled:
                        sessionEnding = false;
                        _sessionEndingPending = false;
                        sessionEndingCancelled = true;
                        break;
                }
            }
        }

        // 2. 벽시계 간격 1차 오프라인 감지 + 잠금 60분 경계 판정 (M-B)
        double wallGap = (utcNow - _lastFrameUtc).TotalSeconds;
        bool wallGapExceeded = wallGap > WallClockGapThresholdSeconds;
        double lockCatchUpDelta = 0.0;

        DateTimeOffset? effectiveLockedAt = preUnlockLockedAt ?? _lockedAtUtc;

        if (effectiveLockedAt is { } lockStart && !powerResumed && !session.IsInGarage)
        {
            // 잠금 중(절전 아님) DWM/vsync 멈춤으로 wallGap > 30초가 생겨도 60분 이내 구간은 GDD 4.4.8 계약대로 실시간(IsAway) 보정한다.
            DateTimeOffset garageBoundaryUtc = lockStart.AddSeconds(EconomyRules.LockGraceSeconds);
            if (wallGapExceeded)
            {
                DateTimeOffset realtimeEndUtc = utcNow < garageBoundaryUtc ? utcNow : garageBoundaryUtc;
                double catchUpSeconds = (realtimeEndUtc - _lastFrameUtc).TotalSeconds;
                if (catchUpSeconds > 0.0 && !_sessionEndingPending && safeScale > 0.0)
                {
                    lockCatchUpDelta = catchUpSeconds * safeScale;
                    session.Advance(lockCatchUpDelta, groupMultipliers);
                }
            }

            if (utcNow >= garageBoundaryUtc)
            {
                session.EnterOffline(garageBoundaryUtc);
            }
        }
        else
        {
            if (powerResumed || wallGapExceeded)
            {
                session.EnterOffline(_lastFrameUtc);
            }

            if (_lockedAtUtc is { } activeLockedAt && (utcNow - activeLockedAt).TotalSeconds >= EconomyRules.LockGraceSeconds)
            {
                session.EnterOffline(activeLockedAt.AddSeconds(EconomyRules.LockGraceSeconds));
            }
        }

        if (unlockedNow && !_lockedAtUtc.HasValue)
        {
            session.SetAway(false);
        }

        bool settledOffline = false;
        bool autoClaimed = false;
        OfflineSettlement settlement = default;

        // 잠금이 풀려 있고 차고 진입 이력이 있으면 정산한다.
        // 잠금 중 PowerResume은 SessionUnlocked 시점에 1회 합산 정산한다(PHASE3_TECH 4.3절, L-A).
        // M-A: PowerSuspend 뒤 PowerResume이나 30초 공백 없이 정상 프레임이 연속되면 안전망으로 차고를 해제한다.
        bool canSettle = !_sessionEndingPending && !suspendedNow && session.IsInGarage && !_lockedAtUtc.HasValue;
        bool explicitResume = unlockedNow || powerResumed || wallGapExceeded || sessionEndingCancelled;
        bool safetyNetTriggered = false;

        if (canSettle && !explicitResume)
        {
            _garageNormalFrameStreak++;
            if (_garageNormalFrameStreak >= SuspendSafetyResumeFrames)
                safetyNetTriggered = true;
        }
        else if (!session.IsInGarage || _lockedAtUtc.HasValue || _sessionEndingPending)
        {
            _garageNormalFrameStreak = 0;
        }

        if (canSettle && (explicitResume || safetyNetTriggered))
        {
            settlement = session.SettleOffline(utcNow, autoClaim: false);
            settledOffline = true;
            _garageNormalFrameStreak = 0;

            if (autoClaimBelowReportThreshold
                && session.Simulation.HasPendingOfflineRewards
                && settlement.AppliedSeconds < EconomyRules.OfflineReportMinSeconds)
            {
                session.ClaimOfflineRewards();
                autoClaimed = true;
            }
        }

        _lastFrameUtc = utcNow;

        // 3. 실시간 Tick (오프라인 정산 직후 프레임·차고 중·세션 종료 대기·잠금 멈춤 보정 프레임은 생략, 정상 프레임은 5초 상한 적용)
        double appliedDelta = lockCatchUpDelta;
        double appliedWallDelta = 0.0;
        if (!settledOffline && !_sessionEndingPending && !session.IsInGarage && lockCatchUpDelta <= 0.0)
        {
            double safeDelta = double.IsNaN(rawDeltaSeconds) || double.IsInfinity(rawDeltaSeconds)
                ? 0.0
                : Math.Clamp(rawDeltaSeconds, 0.0, MaxRealtimeDeltaSeconds);

            appliedWallDelta = safeDelta;
            appliedDelta = safeDelta * safeScale;
            if (appliedDelta > 0.0)
                session.Advance(appliedDelta, groupMultipliers);
        }

        bool enteredGarage = !wasInGarage && session.IsInGarage;
        return new FrameStepOutcome(settledOffline, settlement, autoClaimed, sessionEnding, appliedDelta, enteredGarage, appliedWallDelta);
    }
}
