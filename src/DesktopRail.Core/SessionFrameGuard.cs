namespace DesktopRail.Core;

public enum DesktopSystemEvent
{
    SessionLocked,
    SessionUnlocked,
    PowerSuspend,
    PowerResume,
    SessionEnding,
    SessionEndingCancelled,
}

public readonly record struct FrameStepOutcome(
    bool SettledOffline,
    OfflineSettlement Settlement,
    bool AutoClaimedOffline,
    bool SessionEndingRequested,
    double AppliedRealtimeDelta,
    bool EnteredGarage = false,
    double AppliedWallDeltaSeconds = 0.0)
{
   }

public sealed class SessionFrameGuard
{
     public const double MaxRealtimeDeltaSeconds = 5.0;

     public const double WallClockGapThresholdSeconds = 30.0;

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
