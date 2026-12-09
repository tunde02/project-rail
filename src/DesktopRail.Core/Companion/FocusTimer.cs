namespace DesktopRail.Core.Companion;

/// <summary>
/// 마감 시각(EndsAtUtc) 기반 포모도로 집중 주행 타이머(Godot 비의존, COMPANION_CONTENT_TECH.md 2.2절).
/// - 시뮬레이션 배속과 무관하게 SessionFrameGuard와 동일한 utcNow 벽시계로만 판정한다.
/// - 잠금/절전 진입 시 자동 일시정지해 남은 시간을 보존하고, 자리 비움 중 완료 부풀림을 차단한다.
/// - 앱 재시작 시 진행 중 타이머는 저장하지 않고 Idle로 시작한다.
/// - v2 단위 ②(COMPANION_V2_TECH 4절 3중 방어): 시작할 때 집중·휴식 길이를 세션 값으로 고정하고(도중 프리셋 변경 무시),
///   배속을 곱하지 않은 프레임 실경과로 ActiveFocusedSeconds를 따로 쌓아 완료 순간 95% 이상일 때만 보상 자격을 준다.
///   완료 이벤트(휴식 진입)는 기존처럼 벽시계로 판정한다 — 자격만 막아 기존 호출·테스트와 호환한다.
/// </summary>
public sealed class FocusTimer
{
    public const int MinMinutes = 1;
    public const int MaxMinutes = 180;

    /// <summary>한 프레임 실경과 가산 상한(SessionFrameGuard.MaxRealtimeDeltaSeconds와 같음).</summary>
    private const double MaxActiveDeltaSeconds = 5.0;

    private DateTimeOffset? _endsAtUtc;
    private TimeSpan _pausedRemaining;
    private FocusTimerState _pausedPhase = FocusTimerState.Focusing;

    public FocusTimerState State { get; private set; } = FocusTimerState.Idle;
    /// <summary>다음 세션에 쓸 집중 길이 프리셋(분).</summary>
    public int WorkMinutes { get; private set; } = 25;
    /// <summary>다음 세션에 쓸 휴식 길이 프리셋(분).</summary>
    public int BreakMinutes { get; private set; } = 5;
    /// <summary>진행 중(또는 마지막) 세션에 고정된 집중 길이(분). 보상·통계는 이 값을 쓴다.</summary>
    public int SessionWorkMinutes { get; private set; } = 25;
    /// <summary>진행 중(또는 마지막) 세션에 고정된 휴식 길이(분).</summary>
    public int SessionBreakMinutes { get; private set; } = 5;
    /// <summary>이번 집중 세션에서 실제로 흐른(부재·차고 제외, 배속 미적용) 초.</summary>
    public double ActiveFocusedSeconds { get; private set; }
    /// <summary>마지막 FocusCompleted에서 95% 실경과 검증을 통과했는지(자원 보상 자격).</summary>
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
        // 시스템 시계가 과거로 되돌려진 경우 남은 시간이 설정 길이를 초과하지 않도록 클램프
        if (rem > maxCap)
            rem = maxCap;
        return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
    }

    /// <summary>
    /// 현재 시각으로 타이머를 갱신한다. 잠금/절전(isAwayOrGarage) 중이면 자동 일시정지한다.
    /// 집중이 끝나면 자동으로 휴식 단계로 넘어가며 FocusCompleted를 반환하고, 휴식이 끝나면 Idle로 돌아가며 BreakCompleted를 반환한다.
    /// activeDeltaSeconds는 이 프레임의 배속 미적용 실경과(FrameStepOutcome.AppliedWallDeltaSeconds)이며 집중 중에만 쌓인다.
    /// </summary>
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

        // 시계 역행 보정: 마감 시각이 현재 + 설정 길이를 넘어가면 마감 시각을 당겨 준다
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
