namespace DesktopRail.Core;

public sealed partial class TrainSimulation
{
        public OfflineSettlement ApplyOffline(double elapsedSeconds, bool autoClaim = false)
    {
        if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds <= 0.0)
            return new OfflineSettlement(elapsedSeconds, 0.0, 0.0, 0.0, false);

        double remainingCap = Math.Max(0.0, EconomyRules.OfflineMaxSeconds - PendingOfflineSeconds);
        double applied = Math.Min(elapsedSeconds, remainingCap);
        bool wasCapped = elapsedSeconds > remainingCap + 1e-9;

        double mins = applied / 60.0;
        double fuel = FuelProductionPerMin(1.0) * mins * EconomyRules.OfflineProductionRate;
        double gears = GearProductionPerMin(1.0) * mins * EconomyRules.OfflineProductionRate;
        double coins = BaseCoinIncomePerMin() * mins * EconomyRules.OfflineProductionRate;

        PendingOfflineFuel += fuel;
        PendingOfflineGears += gears;
        PendingOfflineCoins += coins;
        PendingOfflineSeconds += applied;

             if (applied > 0.0 && MotionState == TrainMotionState.StalledOutOfFuel)
            StallElapsedSeconds += applied;

        if (autoClaim)
            ClaimOfflineRewards();
        else if (applied > 0.0)
            StateMutated?.Invoke();

        return new OfflineSettlement(elapsedSeconds, applied, fuel, gears, wasCapped, coins);
    }

        public OfflineClaimResult ClaimOfflineRewards()
    {
        if (!HasPendingOfflineRewards && PendingOfflineSeconds <= 0.0)
            return new OfflineClaimResult(0.0, 0.0, 0.0, 0.0, false, 0.0);

        double secs = PendingOfflineSeconds;
        double fuel = PendingOfflineFuel;
        double gears = PendingOfflineGears;
        double coins = PendingOfflineCoins;

        Gears += gears;
        Coins += coins;
        double room = Math.Max(0.0, TankCapacity - FuelTank);
        double toTank = Math.Min(fuel, room);
        double toSurplus = Math.Max(0.0, fuel - toTank);
        FuelTank += toTank;
        SurplusFuel += toSurplus;

        PendingOfflineFuel = 0.0;
        PendingOfflineGears = 0.0;
        PendingOfflineCoins = 0.0;
        PendingOfflineSeconds = 0.0;

        bool restarted = false;
        double baseRestartNeed = FuelBurnPerMin(1.0) * EconomyRules.RestartMinutes;
             if (MotionState == TrainMotionState.StalledOutOfFuel
            && StallElapsedSeconds + 1e-9 >= EconomyRules.MinStallSeconds
            && FuelTank + 1e-9 >= baseRestartNeed)
        {
            RestartFromStall();
            restarted = true;
        }

        StateMutated?.Invoke();
        return new OfflineClaimResult(secs, toTank, toSurplus, gears, restarted, coins);
    }
}
