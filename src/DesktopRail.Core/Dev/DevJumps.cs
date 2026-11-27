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

        // PHASE3D_TECH 6.1절: 개발 점프는 출발 기적(TrainDeparted)을 울리지 않도록 EnsureRunningForDev 단일 경로 사용
        session.Simulation.EnsureRunningForDev();
        session.Simulation.SetLegProgressRatioForDev(ratio);
    }

    /// <summary>현재 정차·정지를 해소하고 다음 역에 정식 도착(운임·사연·정차 처리 포함)시킨다.</summary>
    public static bool JumpToNextStation(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return false;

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
    /// 일반 역을 건너뛰어 다음 핵심 대화(사연 단계·전조·승무원 합류)가 뜨는 정류장까지 순차 진행한다(PHASE3E_TECH 3.4절).
    /// 사연은 앞 단계를 확인해야 진행하므로, 점프 전에 쌓여 있던 대화와 건너뛴 역의 대화는 확인 처리한다.
    /// 목표 역의 대화는 확인하지 않고 남겨 바로 읽을 수 있게 한다.
    /// </summary>
    public static bool JumpToNextStoryStop(GameSession session, int maxStopsToSearch = 40)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage || maxStopsToSearch <= 0) return false;

        for (int i = 0; i < maxStopsToSearch; i++)
        {
            ConfirmAllBubbles(session);

            if (!JumpToNextStation(session))
                return false;

            if (session.Story.LastStationArrivalResult?.HasCoreDialogue == true)
                return true;
        }

        return false;
    }

    /// <summary>누적 경과 시간을 지정 초만큼 정식으로 전진시킨다(예: 1시간 경과 확인).</summary>
    public static void AdvanceElapsed(GameSession session, double seconds)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0.0)
            return;

        double remaining = seconds;
        while (remaining > 0.0)
        {
            double step = Math.Min(remaining, 60.0);
            session.Advance(step, NoBuff);
            remaining -= step;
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
    /// 현재 구간의 필수 사연이 모두 완료될 때까지 순차 진행해 감정 조율 직전 상태를 만든다(PHASE3E_TECH 3.4절).
    /// 사연 완료는 마지막 단계를 확인한 순간이므로 점프 중 뜬 대화는 모두 자동 확인한다.
    /// 확인 시점에 따라 구간 정차 수가 달라지므로 고정 정차 수 대신 완료 여부로 멈추고, 안전 상한을 둔다.
    /// </summary>
    public static bool JumpToSectionClimaxReady(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return false;
        if (session.Story.GetChapterForSection(session.Simulation.Section)?.Emotion is not { } emo)
            return false;

        int maxStops = session.Simulation.RequiredStopsForCurrentSection * 2 + 10;
        int guard = 0;
        ConfirmAllBubbles(session);
        while (!AllRequiredStoriesCompleted(session, emo) && guard++ < maxStops)
        {
            if (!JumpToNextStation(session))
                break;
            ConfirmAllBubbles(session);
        }

        if (!AllRequiredStoriesCompleted(session, emo))
            return false;

        // 업그레이드 없이 1레벨 공방으로만 점프하면 조율 톱니가 부족할 수 있으므로 부족분을 채워 조율 직전 상태를 보장한다.
        double reqGears = EconomyRules.EmotionTunerCost(session.Simulation.Section);
        if (session.Simulation.Gears < reqGears)
            session.Simulation.GrantResources(0.0, reqGears - session.Simulation.Gears);

        return true;
    }

    private static bool AllRequiredStoriesCompleted(GameSession session, EmotionDef emo) =>
        emo.RequiredStoryIds.All(id => session.Story.CompletedStoryIds.Contains(id));

    /// <summary>
    /// 점프 중 뜬 대화를 모두 확인한다. 컷신 채널로 뜬 핵심 정류장 이벤트가 D7 대기를 걸고 있으면 그 컷신도 완료한다
    /// (오프닝 같은 다른 강제 컷신은 건드리지 않는다).
    /// </summary>
    private static void ConfirmAllBubbles(GameSession session)
    {
        if (session.Story.GetPendingCoreEntryId(session.Simulation.Section) is { } coreId
            && session.Story.PendingCutsceneIds.Contains(coreId))
            session.CompleteCutscene(coreId);
        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            session.AcknowledgeBubble(bubble.EntryId);
    }
}
