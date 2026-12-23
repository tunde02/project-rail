using DesktopRail.Core.Story;

namespace DesktopRail.Core.Dev;

public static class DevJumps
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };
    private static readonly double[] ZeroFuelBuff = { 0.0, 1.0, 1.0, 1.0 };

     public static void SetLegProgressRatio(GameSession session, double ratio)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return;

             session.Simulation.EnsureRunningForDev();
        session.Simulation.SetLegProgressRatioForDev(ratio);
    }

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

     public static bool TriggerFuelStall(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsInGarage) return false;

        session.DepartNow();
        session.Simulation.EnsureRunningForDev();
        session.Simulation.SetFuelTank(0.0);

             session.Advance(1.0, ZeroFuelBuff);
        if (session.Simulation.MotionState == TrainMotionState.StalledOutOfFuel)
            session.Advance(0.01, NoBuff);

        return session.Simulation.MotionState == TrainMotionState.StalledOutOfFuel;
    }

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

             double reqGears = EconomyRules.EmotionTunerCost(session.Simulation.Section);
        if (session.Simulation.Gears < reqGears)
            session.Simulation.GrantResources(0.0, reqGears - session.Simulation.Gears);

        return true;
    }

    private static bool AllRequiredStoriesCompleted(GameSession session, EmotionDef emo) =>
        emo.RequiredStoryIds.All(id => session.Story.CompletedStoryIds.Contains(id));

        private static void ConfirmAllBubbles(GameSession session)
    {
        if (session.Story.GetPendingCoreEntryId(session.Simulation.Section) is { } coreId
            && session.Story.PendingCutsceneIds.Contains(coreId))
            session.CompleteCutscene(coreId);
        while (session.Story.TryPeekBubble(out var bubble) && bubble is not null)
            session.AcknowledgeBubble(bubble.EntryId);
    }
}
