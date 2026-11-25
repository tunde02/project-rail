using DesktopRail.Core.Story;

namespace DesktopRail.Core.Dev;

/// <summary>
/// 개발·테스트 전용 단축 점프 헬퍼(--dev-story / xUnit 전용, L2).
/// GameSession 프로덕션 공개 API 표면을 오염시키지 않기 위해 별도 네임스페이스로 분리했다.
/// 모든 점프는 실제 GameSession.Advance / ArriveAtStation 경로를 정식으로 밟아 도메인 불변식을 유지한다.
/// </summary>
public static class DevJumps
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };
    private static readonly double[] ZeroFuelBuff = { 0.0, 1.0, 1.0, 1.0 };

    /// <summary>현재 구간 주행 진행률을 ratio(0~0.9999)로 이동시킨다(정차 연출 확인용 0.92 등).</summary>
    public static void SetLegProgressRatio(GameSession session, double ratio)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return;

        session.DepartNow();
        session.Simulation.EnsureRunningForDev();
        session.Simulation.SetLegProgressRatioForDev(ratio);
    }

    /// <summary>현재 정차·정지를 해소하고 다음 역에 정식 도착(운임·사연·정차 처리 포함)시킨다.</summary>
    public static bool JumpToNextStation(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return false;

        session.DepartNow();
        session.Simulation.EnsureRunningForDev();

        int targetStops = session.Simulation.TotalStops + 1;
        int guard = 0;
        while (session.Simulation.TotalStops < targetStops && guard++ < 1000)
        {
            if (session.Simulation.MotionState == TrainMotionState.StalledOutOfFuel)
                session.Simulation.EnsureRunningForDev();

            double remDist = Math.Max(0.0, session.Simulation.CurrentLegDistance - session.Simulation.DistanceProgress);
            double speed = Math.Max(0.05, session.Simulation.SpeedMultiplier(1.0));
            double estSec = (remDist / speed) * EconomyRules.BaseStopMinutes * 60.0;
            double step = estSec <= 60.0 ? Math.Max(1.0, Math.Ceiling(estSec)) : 60.0;

            session.Advance(step, NoBuff);
        }

        return session.Simulation.TotalStops >= targetStops;
    }

    /// <summary>
    /// 일반 앰비언트 역을 건너뛰어 다음 핵심 사연·전조 정류장까지 순차 진행한다.
    /// 목표 이벤트 역 도착 시에는 원래 AutoHoldOnEventStation 설정대로 정차 연장이 발동된다(L2).
    /// </summary>
    public static bool JumpToNextStoryStop(GameSession session, int maxStopsToSearch = 40)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage || maxStopsToSearch <= 0) return false;

        bool savedAutoHold = session.AutoHoldOnEventStation;
        try
        {
            for (int i = 0; i < maxStopsToSearch; i++)
            {
                DrainAmbientBubbles(session);
                session.AutoHoldOnEventStation = savedAutoHold;

                if (!JumpToNextStation(session))
                    return false;

                if (session.Story.LastStationArrivalResult?.HasBlockingDialogue == true)
                    return true;

                // 건너뛴 일반 앰비언트 역의 말풍선은 비워 목표 역 대화가 선두에 오게 한다
                DrainAmbientBubbles(session);
            }

            return false;
        }
        finally
        {
            session.AutoHoldOnEventStation = savedAutoHold;
        }
    }

    /// <summary>
    /// 누적 경과 시간을 지정 초만큼 정식으로 전진시킨다(예: 3600초 첫 승무원 검증).
    /// L2: 루프 도중 중간 이벤트 역 홀드에 걸려 멈추지 않도록 AutoHoldOnEventStation을 일시 우회한 뒤 finally에서 복원한다.
    /// </summary>
    public static void AdvanceElapsed(GameSession session, double seconds)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0.0)
            return;

        bool savedAutoHold = session.AutoHoldOnEventStation;
        try
        {
            session.AutoHoldOnEventStation = false;
            session.Story.ClearStationHoldEntries();
            session.Simulation.ReleaseEventHold();

            double remaining = seconds;
            while (remaining > 0.0)
            {
                double step = Math.Min(remaining, 60.0);
                session.Advance(step, NoBuff);
                remaining -= step;
            }
        }
        finally
        {
            session.AutoHoldOnEventStation = savedAutoHold;
        }
    }

    /// <summary>연료 탱크를 비우고 1초 틱을 진행해 StalledOutOfFuel 및 첫 정지 튜토리얼 컷신을 즉시 유발한다.</summary>
    public static bool TriggerFuelStall(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return false;

        session.DepartNow();
        session.Simulation.EnsureRunningForDev();
        session.Simulation.SetFuelTank(0.0);

        // 연료실 레벨과 무관하게 producedFuel(0) < need로 확실히 연료 정지를 유발한 뒤, _lastBuffs만 정상화
        session.Advance(1.0, ZeroFuelBuff);
        if (session.Simulation.MotionState == TrainMotionState.StalledOutOfFuel)
            session.Advance(0.01, NoBuff);

        return session.Simulation.MotionState == TrainMotionState.StalledOutOfFuel;
    }

    /// <summary>
    /// 현재 구간의 마지막 핵심 사연 완료 정차(0구간 28정차)까지 순차 진행해 감정 조율 직전 상태를 만든다.
    /// 마지막 목표 정차 도착 직전에만 원래 AutoHoldOnEventStation을 복원해 목표 역 대화를 바로 확인할 수 있게 한다(L2).
    /// </summary>
    public static bool JumpToSectionClimaxReady(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return false;

        int targetStops = session.Simulation.RequiredStopsForCurrentSection;
        bool savedAutoHold = session.AutoHoldOnEventStation;
        try
        {
            int guard = 0;
            while (session.Simulation.SectionStops < targetStops && guard++ < targetStops + 5)
            {
                bool isFinalTarget = session.Simulation.SectionStops + 1 >= targetStops;
                session.AutoHoldOnEventStation = isFinalTarget && savedAutoHold;

                if (!JumpToNextStation(session))
                    break;

                if (!isFinalTarget)
                    DrainAllBubbles(session);
            }

            return session.Simulation.SectionStops >= targetStops;
        }
        finally
        {
            session.AutoHoldOnEventStation = savedAutoHold;
        }
    }

    private static void DrainAmbientBubbles(GameSession session)
    {
        while (session.Story.TryPeekBubble(out var bubble) && bubble is { Kind: NarrativeKind.Ambient })
            session.Story.AcknowledgeBubble(bubble.EntryId);
    }

    private static void DrainAllBubbles(GameSession session)
    {
        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            session.Story.AcknowledgeBubble(bubble.EntryId);
    }
}
