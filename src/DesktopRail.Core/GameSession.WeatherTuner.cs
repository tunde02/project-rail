using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

public sealed partial class GameSession
{
    private double _gameTimeHours = CompanionStateSnapshot.DefaultGameTimeHours;
    private WeatherKind? _tunedWeatherKind;
    private double _tunedWeatherRemainingSec;

     public double GameTimeHours => _gameTimeHours;

     public WeatherKind? TunedWeatherKind => _tunedWeatherKind;

    public double TunedWeatherRemainingSec => _tunedWeatherRemainingSec;

     public FocusRewardResult? LastFocusReward { get; private set; }

     public event Action<WeatherKind>? WeatherTunerTriggered;

     public event Action<WeatherKind>? WeatherTunerStalled;

    private void InitCompanionRuntimeState()
    {
        _gameTimeHours = SnapshotJson.WrapGameHours(CompanionSettings.GameTimeHours);
        if (WeatherTunerCatalog.TryParseKind(CompanionSettings.TunedWeatherKind, out var kind) && CompanionSettings.TunedWeatherRemainingSec > 0.0)
        {
            _tunedWeatherKind = kind;
            _tunedWeatherRemainingSec = Math.Min(CompanionSettings.TunedWeatherRemainingSec, WeatherTunerCatalog.DurationSeconds);
        }
        Simulation.WeatherTunerTriggered += OnSimWeatherTunerTriggered;
        Simulation.WeatherTunerStalled += OnSimWeatherTunerStalled;
    }

        private CompanionStateSnapshot WithCompanionRuntimeState(CompanionStateSnapshot c)
    {
        var next = WithQuestState(c) with { GameTimeHours = _gameTimeHours };
        if (_tunedWeatherKind is { } kind && _tunedWeatherRemainingSec > 0.0)
        {
            next = next with
            {
                TunedWeatherKind = WeatherTunerCatalog.ToSaveName(kind),
                TunedWeatherRemainingSec = Math.Min(_tunedWeatherRemainingSec, WeatherTunerCatalog.DurationSeconds),
            };
        }
        else if (WeatherTunerCatalog.TryParseKind(c.TunedWeatherKind, out _))
        {
            next = next with { TunedWeatherKind = null, TunedWeatherRemainingSec = 0.0 };
        }
        return next;
    }

        public bool AdvanceGameTime(double wallDeltaSeconds, double speedScale = 1.0)
    {
        if (IsInGarage || IsAway || !IsCompanionUnlocked) return false;
        if (!CompanionStateSnapshot.IsCyclingSkyMode(CompanionSettings.SkyTimeMode)) return false;
        double next = AtmosphereDirector.AdvanceGameHours(_gameTimeHours, wallDeltaSeconds, speedScale);
        if (next == _gameTimeHours) return false;
        _gameTimeHours = next;
        return true;
    }

     public void SetGameTimeHours(double hours) => _gameTimeHours = SnapshotJson.WrapGameHours(hours);

        public void SyncTunedWeather(WeatherKind? kind, double remainingSec)
    {
        if (kind is null || kind == WeatherKind.Clear || double.IsNaN(remainingSec) || remainingSec <= 0.0)
        {
            _tunedWeatherKind = null;
            _tunedWeatherRemainingSec = 0.0;
            return;
        }
        _tunedWeatherKind = kind;
        _tunedWeatherRemainingSec = Math.Min(remainingSec, WeatherTunerCatalog.DurationSeconds);
    }

    public bool IsWeatherModuleUnlocked(WeatherKind kind) =>
        WeatherTunerCatalog.FindByKind(kind) is { } m && CompanionSettings.UnlockedWeatherModules.Contains(m.Id);

     public bool TryUnlockWeatherModule(WeatherKind kind, out string? failReason)
    {
        failReason = null;
        if (!IsCompanionUnlocked)
        {
            failReason = "첫 감정 「기쁨」 해금 후에 기상 조율기를 쓸 수 있습니다.";
            return false;
        }
        if (IsInGarage)
        {
            failReason = "차고 정차 중에는 조율기를 다룰 수 없습니다.";
            return false;
        }
        var module = WeatherTunerCatalog.FindByKind(kind);
        if (module is null)
        {
            failReason = "알 수 없는 조율 모듈입니다.";
            return false;
        }
        if (CompanionSettings.UnlockedWeatherModules.Contains(module.Id))
        {
            failReason = "이미 해금한 모듈입니다.";
            return false;
        }
        var spend = Simulation.SpendGears(module.UnlockGears);
        if (!spend.Succeeded)
        {
            failReason = $"톱니가 부족합니다 (필요 {module.UnlockGears:0}).";
            return false;
        }

        var next = new List<string>(CompanionSettings.UnlockedWeatherModules) { module.Id };
        CompanionSettings = CompanionSettings with { UnlockedWeatherModules = next };
        MarkDirty();
        return true;
    }

        public bool TryStartWeatherTuner(WeatherKind kind, out string? failReason)
    {
        failReason = null;
        if (!IsCompanionUnlocked)
        {
            failReason = "첫 감정 「기쁨」 해금 후에 기상 조율기를 쓸 수 있습니다.";
            return false;
        }
        if (IsInGarage)
        {
            failReason = "차고 정차 중에는 조율기를 가동할 수 없습니다.";
            return false;
        }
        if (!IsWeatherModuleUnlocked(kind))
        {
            failReason = "먼저 모듈을 해금하세요.";
            return false;
        }
        if (!Simulation.TryStartWeatherTunerOverload(kind, out failReason))
            return false;

        Lifetime.AddWeatherTuning();
        CheckMilestones(DateTimeOffset.UtcNow);
        MarkDirty();
        return true;
    }

        public WeatherKind? FinalizePendingWeatherTunerForOffline() =>
        Simulation.FinalizePendingWeatherTunerForOffline();

    private void OnSimWeatherTunerTriggered(WeatherKind kind)
    {
        _tunedWeatherKind = kind;
        _tunedWeatherRemainingSec = WeatherTunerCatalog.DurationSeconds;
        MarkDirty();
        WeatherTunerTriggered?.Invoke(kind);
    }

    private void OnSimWeatherTunerStalled(WeatherKind kind) =>
        WeatherTunerStalled?.Invoke(kind);

        private FocusRewardResult GrantFocusReward()
    {
        int minutes = FocusTimer.SessionWorkMinutes;
        var tier = FocusRewardCalculator.Calculate(minutes);
        bool timeOk = FocusTimer.LastCompletionRewardEligible;
        if (!tier.Eligible || !timeOk)
            return new FocusRewardResult(minutes, tier.Blocks, 0.0, 0.0, tier.FuelRatio, timeOk);

        double coins = tier.CoinMinutes * Simulation.BaseCoinIncomePerMin();
        Simulation.AddCoins(coins);
        double fuelAdded = Simulation.RefillFuelClamped(tier.FuelRatio * Simulation.TankCapacity);
        return new FocusRewardResult(minutes, tier.Blocks, coins, fuelAdded, tier.FuelRatio, timeOk);
    }
}
