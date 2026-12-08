namespace DesktopRail.Core.Companion;

/// <summary>
/// 마감 시각(EndsAtUtc) 기반 포모도로 집중 주행 타이머(Godot 비의존, COMPANION_CONTENT_TECH.md 2.2절).
/// - 시뮬레이션 배속과 무관하게 SessionFrameGuard와 동일한 utcNow 벽시계로만 판정한다.
/// - 잠금/절전 진입 시 자동 일시정지해 남은 시간을 보존하고, 자리 비움 중 완료 부풀림을 차단한다.
/// - 앱 재시작 시 진행 중 타이머는 저장하지 않고 Idle로 시작한다.
/// </summary>
public sealed class FocusTimer
{
    public const int MinMinutes = 1;
    public const int MaxMinutes = 180;

    private DateTimeOffset? _endsAtUtc;
    private TimeSpan _pausedRemaining;
    private FocusTimerState _pausedPhase = FocusTimerState.Focusing;

    public FocusTimerState State { get; private set; } = FocusTimerState.Idle;
    public int WorkMinutes { get; private set; } = 25;
    public int BreakMinutes { get; private set; } = 5;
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

        State = FocusTimerState.Focusing;
        _pausedPhase = FocusTimerState.Focusing;
        _pausedRemaining = TimeSpan.Zero;
        _endsAtUtc = utcNow + TimeSpan.FromMinutes(WorkMinutes);
    }

    public void StartBreak(DateTimeOffset utcNow)
    {
        State = FocusTimerState.Break;
        _pausedPhase = FocusTimerState.Break;
        _pausedRemaining = TimeSpan.Zero;
        _endsAtUtc = utcNow + TimeSpan.FromMinutes(BreakMinutes);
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
        TimeSpan maxCap = TimeSpan.FromMinutes(State == FocusTimerState.Focusing ? WorkMinutes : BreakMinutes);
        // 시스템 시계가 과거로 되돌려진 경우 남은 시간이 설정 길이를 초과하지 않도록 클램프
        if (rem > maxCap)
            rem = maxCap;
        return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
    }

    /// <summary>
    /// 현재 시각으로 타이머를 갱신한다. 잠금/절전(isAwayOrGarage) 중이면 자동 일시정지한다.
    /// 집중이 끝나면 자동으로 휴식 단계로 넘어가며 FocusCompleted를 반환하고, 휴식이 끝나면 Idle로 돌아가며 BreakCompleted를 반환한다.
    /// </summary>
    public FocusTimerEvent Update(DateTimeOffset utcNow, bool isAwayOrGarage)
    {
        if (State is not (FocusTimerState.Focusing or FocusTimerState.Break))
            return FocusTimerEvent.None;

        if (isAwayOrGarage)
        {
            Pause(utcNow);
            return FocusTimerEvent.None;
        }

        if (!_endsAtUtc.HasValue)
            return FocusTimerEvent.None;

        // 시계 역행 보정: 마감 시각이 현재 + 설정 길이를 넘어가면 마감 시각을 당겨 준다
        TimeSpan maxCap = TimeSpan.FromMinutes(State == FocusTimerState.Focusing ? WorkMinutes : BreakMinutes);
        if (_endsAtUtc.Value - utcNow > maxCap)
            _endsAtUtc = utcNow + maxCap;

        if (utcNow < _endsAtUtc.Value)
            return FocusTimerEvent.None;

        if (State == FocusTimerState.Focusing)
        {
            StartBreak(utcNow);
            return FocusTimerEvent.FocusCompleted;
        }

        Stop();
        return FocusTimerEvent.BreakCompleted;
    }
}
