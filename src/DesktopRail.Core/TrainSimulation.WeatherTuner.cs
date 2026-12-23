using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

public sealed partial class TrainSimulation
{
     public bool IsWeatherTunerWarmingUp => OverloadRemainingSeconds > 0.0 && PendingTunedWeather is not null;

        private void TransitionToStalled(StallReason reason)
    {
        TransitionTo(TrainMotionState.StalledOutOfFuel);
        CurrentStallReason = reason;
        StallElapsedSeconds = 0.0;
        if (reason == StallReason.OutOfFuel)
            StallCount++;
    }

        private void RestartFromStall(bool emitDeparted = false)
    {
        StallElapsedSeconds = 0.0;
        CurrentStallReason = StallReason.None;
        OverloadRemainingSeconds = 0.0;
        PendingTunedWeather = null;
        TransitionTo(TrainMotionState.Running, emitDeparted);
    }

        public bool TryStartWeatherTunerOverload(WeatherKind kind, out string? failReason)
    {
        failReason = null;
        if (!Enum.IsDefined(kind) || kind == WeatherKind.Clear)
        {
            failReason = "알 수 없는 기상입니다.";
            return false;
        }
        if (MotionState != TrainMotionState.Running)
        {
            failReason = "열차가 달리는 중에만 가동할 수 있습니다.";
            return false;
        }
        if (OverloadRemainingSeconds > 0.0 || PendingTunedWeather is not null)
        {
            failReason = "이미 조율기를 예열하고 있습니다.";
            return false;
        }
        double fuelNeed = TankCapacity * WeatherTunerCatalog.FuelRatio;
        if (FuelTank + 1e-9 < fuelNeed)
        {
            failReason = $"연료가 부족합니다 (탱크 {WeatherTunerCatalog.FuelRatio:P0} 이상 필요).";
            return false;
        }
        if (Gears + 1e-9 < WeatherTunerCatalog.MaintenanceGears)
        {
            failReason = $"정비 톱니가 부족합니다 (필요 {WeatherTunerCatalog.MaintenanceGears:0}).";
            return false;
        }

        Gears = Math.Max(0.0, Gears - WeatherTunerCatalog.MaintenanceGears);
             double instantDrain = Math.Min(FuelTank * WeatherTunerCatalog.FuelRatio, fuelNeed);
        FuelTank = Math.Max(0.0, FuelTank - instantDrain);
        OverloadRemainingSeconds = WeatherTunerCatalog.WarmupSeconds;
        PendingTunedWeather = kind;
        StateMutated?.Invoke();
        return true;
    }

        private double StepWeatherTunerOverload(double dtSeconds, double available, out WeatherKind? tunerEnded)
    {
        tunerEnded = null;
        double remain = OverloadRemainingSeconds;
        double portion = remain <= dtSeconds + 1e-9 ? 1.0 : dtSeconds / remain;
        double burn = Math.Max(0.0, available) * portion;
        OverloadRemainingSeconds = Math.Max(0.0, remain - dtSeconds);
        if (OverloadRemainingSeconds <= 1e-9)
            tunerEnded = EndWeatherTunerWarmup();
        return burn;
    }

     private WeatherKind? EndWeatherTunerWarmup()
    {
        var kind = PendingTunedWeather;
        OverloadRemainingSeconds = 0.0;
        PendingTunedWeather = null;
        return kind;
    }

         public WeatherKind? FinalizePendingWeatherTunerForOffline()
    {
        if (PendingTunedWeather is null)
        {
            OverloadRemainingSeconds = 0.0;
            return null;
        }
        var kind = EndWeatherTunerWarmup();
        if (kind is { } k)
        {
            WeatherTunerTriggered?.Invoke(k);
            StateMutated?.Invoke();
        }
        return kind;
    }

     public void AddCoins(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return;
        Coins += amount;
        StateMutated?.Invoke();
    }

        public double RefillFuelClamped(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return 0.0;
        double room = Math.Max(0.0, TankCapacity - FuelTank);
        double added = Math.Min(room, amount);
        if (added <= 0.0) return 0.0;
        FuelTank += added;
        StateMutated?.Invoke();
        return added;
    }

       public void AddGears(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return;
        double room = Math.Max(0.0, GearStorageCapacity - Gears);
        double stored = Math.Min(room, amount);
        Gears += stored;
        SurplusGears += amount - stored;
        StateMutated?.Invoke();
    }

     public bool TrySpendGears(double amount) => SpendGears(amount).Succeeded;

       public bool TrySpendFuel(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return false;
        if (FuelTank + 1e-9 < amount) return false;
        FuelTank = Math.Max(0.0, FuelTank - amount);
        StateMutated?.Invoke();
        return true;
    }
}
