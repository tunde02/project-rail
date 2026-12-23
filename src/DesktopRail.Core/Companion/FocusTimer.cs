namespace DesktopRail.Core.Companion;

public sealed class FocusTimer
{
    public const int MinMinutes = 1;
    public const int MaxMinutes = 180;

     private const double MaxActiveDeltaSeconds = 5.0;

    private DateTimeOffset? _endsAtUtc;
    private TimeSpan _pausedRemaining;
    private FocusTimerState _pausedPhase = FocusTimerState.Focusing;

    public FocusTimerState State { get; private set; } = FocusTimerState.Idle;
     public int WorkMinutes { get; private set; } = 25;
     public int BreakMinutes { get; private set; } = 5;
     public int SessionWorkMinutes { get; private set; } = 25;
     public int SessionBreakMinutes { get; private set; } = 5;
     public double ActiveFocusedSeconds { get; private set; }
     public bool LastCompletionRewardEligible { get; private set; }

    public FocusTimerState ActiveOrPausedPhase => State == FocusTimerState.Paused ? _pausedPhase : State;

    public void ConfigurePresets(int workMinutes, int breakMinutes)
    {
        WorkMinutes = Math.Clamp(workMinutes, MinMinutes, MaxMinutes);
        BreakMinutes = Math.Clamp(breakMinutes, MinMinutes, MaxMinutes);
    }

    public void StartFocus(DateTimeOffset utcNow, int? workMinutes = null, int? breakMinutes = null)
    {
        if (workMinutes.HasValue) WorkMinutes = Math.Clamp(workMinutes.Value, MinMinutes, MaxMinutes);
        if (breakMinutes.HasValue) BreakMinutes = Math.Clamp(breakMinutes.Value, MinMinutes, MaxMinutes);

        SessionWorkMinutes = WorkMinutes;
        SessionBreakMinutes = BreakMinutes;
        ActiveFocusedSeconds = 0.0;
        LastCompletionRewardEligible = false;

        State = FocusTimerState.Focusing;
        _pausedPhase = FocusTimerState.Focusing;
        _pausedRemaining = TimeSpan.Zero;
        _endsAtUtc = utcNow + TimeSpan.FromMinutes(SessionWorkMinutes);
    }

    public void StartBreak(DateTimeOffset utcNow)
    {
        State = FocusTimerState.Break;
        _pausedPhase = FocusTimerState.Break;
        _pausedRemaining = TimeSpan.Zero;
        _endsAtUtc = utcNow + TimeSpan.FromMinutes(SessionBreakMinutes);
    }

    public void Pause(DateTimeOffset utcNow)
    {
        if (State is not (FocusTimerState.Focusing or FocusTimerState.Break))
            return;

        _pausedPhase = State;
        _pausedRemaining = GetRemaining(utcNow);
        if (_pausedRemaining < TimeSpan.FromSeconds(1))
            _pausedRemaining = TimeSpan.FromSeconds(1);
        _endsAtUtc = null;
        State = FocusTimerState.Paused;
    }

    public void Resume(DateTimeOffset utcNow)
    {
        if (State != FocusTimerState.Paused)
            return;

        State = _pausedPhase;
        _endsAtUtc = utcNow + _pausedRemaining;
        _pausedRemaining = TimeSpan.Zero;
    }

    public void Stop()
    {
        State = FocusTimerState.Idle;
        _endsAtUtc = null;
        _pausedRemaining = TimeSpan.Zero;
    }

    public TimeSpan GetRemaining(DateTimeOffset utcNow)
    {
        if (State == FocusTimerState.Idle)
            return TimeSpan.Zero;
        if (State == FocusTimerState.Paused)
            return _pausedRemaining;
        if (!_endsAtUtc.HasValue)
            return TimeSpan.Zero;

        TimeSpan rem = _endsAtUtc.Value - utcNow;
        TimeSpan maxCap = PhaseLength(State);
             if (rem > maxCap)
            rem = maxCap;
        return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
    }

         public FocusTimerEvent Update(DateTimeOffset utcNow, bool isAwayOrGarage, double activeDeltaSeconds = 0.0)
    {
        if (State is not (FocusTimerState.Focusing or FocusTimerState.Break))
            return FocusTimerEvent.None;

        if (isAwayOrGarage)
        {
            Pause(utcNow);
            return FocusTimerEvent.None;
        }

        if (State == FocusTimerState.Focusing
            && !double.IsNaN(activeDeltaSeconds) && !double.IsInfinity(activeDeltaSeconds) && activeDeltaSeconds > 0.0)
        {
            ActiveFocusedSeconds += Math.Min(activeDeltaSeconds, MaxActiveDeltaSeconds);
        }

        if (!_endsAtUtc.HasValue)
            return FocusTimerEvent.None;

             TimeSpan maxCap = PhaseLength(State);
        if (_endsAtUtc.Value - utcNow > maxCap)
            _endsAtUtc = utcNow + maxCap;

        if (utcNow < _endsAtUtc.Value)
            return FocusTimerEvent.None;

        if (State == FocusTimerState.Focusing)
        {
            LastCompletionRewardEligible = FocusRewardCalculator.PassesActiveTimeCheck(ActiveFocusedSeconds, SessionWorkMinutes);
            StartBreak(utcNow);
            return FocusTimerEvent.FocusCompleted;
        }

        Stop();
        return FocusTimerEvent.BreakCompleted;
    }

    private TimeSpan PhaseLength(FocusTimerState phase) =>
        TimeSpan.FromMinutes(phase == FocusTimerState.Focusing ? SessionWorkMinutes : SessionBreakMinutes);
}
