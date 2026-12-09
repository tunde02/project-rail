using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

/// <summary>
/// 정지 진입·재출발 단일 진입점과 기상 조율기 2단계 연소(COMPANION_V2_TECH 2.2·2.3절).
/// - 정지 사유는 TrainMotionState에 새 값을 더하지 않고 CurrentStallReason으로 나눈다(1.4절 1항 열거형 동결).
/// - 조율기 냉각 정차는 StallCount·FuelStalled에서 빠지고 WeatherTunerStalled로만 알린다(0구간 연료 정지 튜토리얼 오발동 방지, #12).
/// </summary>
public sealed partial class TrainSimulation
{
    /// <summary>60초 예열(과부하 연소)이 진행 중인지.</summary>
    public bool IsWeatherTunerWarmingUp => OverloadRemainingSeconds > 0.0 && PendingTunedWeather is not null;

    /// <summary>
    /// 정지 상태로 바꾼다. 연료 부족 정지만 StallCount를 올린다. 정지 경과는 0부터 다시 센다.
    /// 예열 중이던 조율은 호출 쪽이 먼저 정리한다.
    /// </summary>
    private void TransitionToStalled(StallReason reason)
    {
        TransitionTo(TrainMotionState.StalledOutOfFuel);
        CurrentStallReason = reason;
        StallElapsedSeconds = 0.0;
        if (reason == StallReason.OutOfFuel)
            StallCount++;
    }

    /// <summary>
    /// 정지에서 주행으로 돌아가는 단일 진입점(StepSingle·ClaimOfflineRewards·EnsureRunningForDev 공통).
    /// 정지 경과·사유·예열 상태를 한 번에 지운다.
    /// </summary>
    private void RestartFromStall(bool emitDeparted = false)
    {
        StallElapsedSeconds = 0.0;
        CurrentStallReason = StallReason.None;
        OverloadRemainingSeconds = 0.0;
        PendingTunedWeather = null;
        TransitionTo(TrainMotionState.Running, emitDeparted);
    }

    /// <summary>
    /// 기상 조율기 예열을 시작한다(모듈 해금·「기쁨」 해금·차고 여부는 GameSession이 먼저 확인한다).
    /// 정비 톱니 10을 내고 탱크 보유량의 80%(용량 80% 상한)를 즉시 태운 뒤, 남은 연료를 60초 동안 선형으로 태운다.
    /// </summary>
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
        // 80% 보유 경계에서도 16%가 남아 첫 1초 즉시 정지를 막는다(#4).
        double instantDrain = Math.Min(FuelTank * WeatherTunerCatalog.FuelRatio, fuelNeed);
        FuelTank = Math.Max(0.0, FuelTank - instantDrain);
        OverloadRemainingSeconds = WeatherTunerCatalog.WarmupSeconds;
        PendingTunedWeather = kind;
        StateMutated?.Invoke();
        return true;
    }

    /// <summary>
    /// 예열 1스텝: 이번 스텝에 태울 과부하 연료를 돌려준다. 남은 시간이 다 되면 예열을 끝내고 그 기상을 tunerEnded로 알린다.
    /// available = 이번 스텝 기본 주행 소비를 뺀 연료(탱크 + 생산 − 주행). 끝나는 스텝에 정확히 0이 된다.
    /// </summary>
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

    /// <summary>예열 상태를 지우고 열 기상을 돌려준다.</summary>
    private WeatherKind? EndWeatherTunerWarmup()
    {
        var kind = PendingTunedWeather;
        OverloadRemainingSeconds = 0.0;
        PendingTunedWeather = null;
        return kind;
    }

    /// <summary>
    /// 차고 진입·앱 종료 직전 전용: 예열 중이던 조율을 즉시 발동 완료로 확정한다(비용을 낸 날씨를 잃지 않게, 2.3절 5항·#13).
    /// 평상시 자동 저장(CaptureSnapshot)에서는 부르지 않는다 — 5초 dirty 저장이 예열을 조기 종료하지 않게.
    /// 확정했으면 그 기상을, 예열 중이 아니었으면 null을 돌려준다.
    /// </summary>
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

    /// <summary>포모도로 보상 등 외부 지급 금화(dirty 신호 발행).</summary>
    public void AddCoins(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return;
        Coins += amount;
        StateMutated?.Invoke();
    }

    /// <summary>
    /// 탱크 용량까지만 연료를 채운다. 넘는 양은 버리고 SurplusFuel(다음 역 자동 판매)로 보내지 않는다(포모도로 보상 초과 매각 차단, 4절).
    /// 실제로 채운 양을 돌려준다.
    /// </summary>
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

    /// <summary>
    /// 승객 퀘스트 보상 톱니(단위 ③). 창고(3시간분)를 넘는 양은 생산과 같이 SurplusGears로 보내 다음 역에서 자동 판매한다.
    /// </summary>
    public void AddGears(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return;
        double room = Math.Max(0.0, GearStorageCapacity - Gears);
        double stored = Math.Min(room, amount);
        Gears += stored;
        SurplusGears += amount - stored;
        StateMutated?.Invoke();
    }

    /// <summary>납품 퀘스트용 톱니 차감. 모자라면 아무것도 바꾸지 않고 false.</summary>
    public bool TrySpendGears(double amount) => SpendGears(amount).Succeeded;

    /// <summary>
    /// 납품 퀘스트용 연료 차감(탱크 비율이 아닌 실수량). 모자라면 아무것도 바꾸지 않고 false. 탱크는 음수가 되지 않는다.
    /// </summary>
    public bool TrySpendFuel(double amount)
    {
        if (amount <= 0.0 || double.IsNaN(amount) || double.IsInfinity(amount)) return false;
        if (FuelTank + 1e-9 < amount) return false;
        FuelTank = Math.Max(0.0, FuelTank - amount);
        StateMutated?.Invoke();
        return true;
    }
}
