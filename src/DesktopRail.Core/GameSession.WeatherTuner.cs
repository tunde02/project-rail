using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

/// <summary>
/// 동반자 v2 단위 ②: 기상 조율기 · 게임 내 90분 하루 · 조율 기상 지속 · 포모도로 보상(COMPANION_V2_TECH 2.3·2.5·4절).
/// - GameTimeHours와 조율 기상 남은 시간은 매 프레임 흐르는 실행 중 상태라 필드로 들고, 저장할 때만 CompanionSettings에 넣는다.
///   매 프레임 MarkDirty()를 세우지 않는다(60초 주기 저장이 담당, 5초 디바운스 I/O 폭주 방지).
/// - UpdateCompanionSettings가 오래된 스냅샷 값으로 이 둘을 되돌리지 않도록 그쪽에서 실행 중 값을 덮어쓴다.
/// </summary>
public sealed partial class GameSession
{
    private double _gameTimeHours = CompanionStateSnapshot.DefaultGameTimeHours;
    private WeatherKind? _tunedWeatherKind;
    private double _tunedWeatherRemainingSec;

    /// <summary>게임 내 시각(0~24). 「기쁨」 해금 후 게임 내 하루 모드에서만 흐른다.</summary>
    public double GameTimeHours => _gameTimeHours;

    /// <summary>플레이어가 조율해 지금 열려 있는 기상(없으면 null).</summary>
    public WeatherKind? TunedWeatherKind => _tunedWeatherKind;

    public double TunedWeatherRemainingSec => _tunedWeatherRemainingSec;

    /// <summary>마지막 집중 완료에서 지급한 보상(0구간 포함). 완료 전이면 null.</summary>
    public FocusRewardResult? LastFocusReward { get; private set; }

    /// <summary>기상 조율기 예열이 끝나 조율 기상이 열릴 때(GameSession 상태 반영 뒤 발행).</summary>
    public event Action<WeatherKind>? WeatherTunerTriggered;

    /// <summary>예열이 주행 중에 끝나 냉각 정차했을 때(전용 효과음·토스트용, FuelStalled와 분리).</summary>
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

    /// <summary>
    /// 실행 중 값(게임 시각·조율 기상·퀘스트 목록)을 동반자 스냅샷에 넣는다. 미해석 조율 기상 이름(하위 빌드가 모르는 단위 ④ 기상 등)은
    /// 실행 중 상태가 없을 때 원래 문자열을 그대로 둔다. 퀘스트는 AttachQuests 뒤에만 덮어쓴다(GameSession.Quest.cs).
    /// </summary>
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

    /// <summary>
    /// 게임 내 시각을 실경과(개발 배속 시 speedScale 반영)만큼 흘린다(1배속 하루 = 실시간 90분).
    /// 해금 전·고정 황혼 모드·부재·차고 중에는 멈춘다. dirty를 세우지 않는다. 흘렀으면 true.
    /// </summary>
    public bool AdvanceGameTime(double wallDeltaSeconds, double speedScale = 1.0)
    {
        if (IsInGarage || IsAway || !IsCompanionUnlocked) return false;
        if (!CompanionStateSnapshot.IsCyclingSkyMode(CompanionSettings.SkyTimeMode)) return false;
        double next = AtmosphereDirector.AdvanceGameHours(_gameTimeHours, wallDeltaSeconds, speedScale);
        if (next == _gameTimeHours) return false;
        _gameTimeHours = next;
        return true;
    }

    /// <summary>개발 옵션·테스트용 게임 시각 지정.</summary>
    public void SetGameTimeHours(double hours) => _gameTimeHours = SnapshotJson.WrapGameHours(hours);

    /// <summary>
    /// WeatherDirector가 흘린 조율 기상 남은 시간을 받아 저장 상태에 맞춘다(매 프레임 호출, dirty 미발행).
    /// 조율 기상이 끝났으면 kind = null.
    /// </summary>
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

    /// <summary>기상 조율기 모듈을 톱니로 1회 해금한다(20/25/30톱니, 2.3절).</summary>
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

    /// <summary>
    /// 해금한 모듈로 조율기를 가동한다: 정비 톱니 10 + 탱크 80% 즉시 차감 → 60초 예열 → 냉각 정차(또는 역 도착) 때 기상이 열린다.
    /// 성공하면 평생 조율 횟수를 올리고 스탬프(weather_1)를 확인한다.
    /// </summary>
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

    /// <summary>
    /// 앱 종료 저장 직전 전용(Main.Quit): 예열 중이던 조율을 즉시 발동 완료로 확정한다.
    /// 평상시 자동 저장에서는 부르지 않는다. 확정했으면 그 기상을 돌려준다.
    /// </summary>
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

    /// <summary>
    /// 집중 완료 보상: 0구간(해금 전)부터 즉시 지급한다(D-V2-2). 5분 미만이거나 실경과 95% 미달이면 0.
    /// 금화는 현재 구간 기본 분당 수입 기준, 연료는 탱크 용량 비율로 채우되 넘치는 양은 버린다(초과 매각 차단).
    /// </summary>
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
