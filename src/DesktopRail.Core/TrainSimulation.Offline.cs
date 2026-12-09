namespace DesktopRail.Core;

public sealed partial class TrainSimulation
{
    /// <summary>
    /// 차고 정차(오프라인) 경과 시간을 해석적으로 정산해 별도 수령함에 적립한다(GDD 4.4.8, L4).
    /// ElapsedSeconds·TotalStops·SectionStops·Coins는 변경하지 않으며, 누적 12시간 상한을 강제한다.
    /// </summary>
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

        // COMPANION_V2_TECH 2.2절: 정지 경과는 여기 한 곳에서만 더한다(차고 시간도 최소 정차에 포함).
        if (applied > 0.0 && MotionState == TrainMotionState.StalledOutOfFuel)
            StallElapsedSeconds += applied;

        if (autoClaim)
            ClaimOfflineRewards();
        else if (applied > 0.0)
            StateMutated?.Invoke();

        return new OfflineSettlement(elapsedSeconds, applied, fuel, gears, wasCapped, coins);
    }

    /// <summary>
    /// 수령함에 쌓인 오프라인 보상을 반영하고 수령함(PendingOfflineSeconds 포함)을 0으로 초기화한다(L4).
    /// 톱니는 창고 상한을 무시하고 지급되며, 연료는 탱크 우선 → 초과분 SurplusFuel 적립, 금화는 즉시 지급된다(2026-11-27 오너 결정 B안).
    /// </summary>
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
        // 잠깐 차고에 들어갔다 나와 최소 3분 정차를 건너뛰지 못하게 경과도 함께 본다(#14).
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
