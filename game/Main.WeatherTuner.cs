using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Companion;

namespace DesktopRail.Game;

/// <summary>
/// 동반자 v2 단위 ②: 기상 조율기 연동(COMPANION_V2_TECH 2.3절).
/// - 세션 이벤트(조율 발동·냉각 정차)를 받아 WeatherDirector에 조율 기상(30분)을 연다.
/// - 앱 시작 때 저장된 조율 기상(TunedWeatherKind/RemainingSec)을 이어서 연다.
/// - 감정 조율 카드의 기상 탭 상태를 만들고 해금·가동 요청을 처리한다.
/// </summary>
public partial class Main
{
    private void InitWeatherTuner()
    {
        _session.WeatherTunerTriggered += OnWeatherTunerTriggered;
        _session.WeatherTunerStalled += OnWeatherTunerStalled;
        // 로드 정산(LoadAndSettle)에서 예열이 확정된 경우도 세션 상태에 이미 반영돼 있다.
        if (_session.TunedWeatherKind is { } kind)
            _weatherDirector.RestoreTunedWeather(kind, _session.TunedWeatherRemainingSec);
    }

    private void TeardownWeatherTuner()
    {
        if (_session is null) return;
        _session.WeatherTunerTriggered -= OnWeatherTunerTriggered;
        _session.WeatherTunerStalled -= OnWeatherTunerStalled;
    }

    private void OnWeatherTunerTriggered(WeatherKind kind)
    {
        _weatherDirector.ForceWeather(kind, WeatherTunerCatalog.DurationSeconds, isTunedByPlayer: true);
        // 냉각 정차로 열린 경우는 OnWeatherTunerStalled가 안내한다(역 도착·종료 확정만 여기서 안내).
        if (Sim.CurrentStallReason == StallReason.WeatherTuner) return;
        string name = WeatherNameOf(kind);
        ShowStatusToast($"조율 기상 「{name}」{SubjectParticle(name)} 열렸습니다 (30분).", _clock.Elapsed.TotalSeconds, 5.0);
    }

    private void OnWeatherTunerStalled(WeatherKind kind)
    {
        string name = WeatherNameOf(kind);
        ShowStatusToast($"기상 조율기 냉각 정차 — {name}{SubjectParticle(name)} 열립니다.", _clock.Elapsed.TotalSeconds, 6.0);
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private static string WeatherNameOf(WeatherKind kind) =>
        WeatherTunerCatalog.FindByKind(kind)?.WeatherName ?? kind.ToString();

    private static string SubjectParticle(string word) => EmotionTunerCard.SubjectParticle(word);

    private WeatherTunerCardState BuildWeatherTunerCardState()
    {
        var modules = new List<WeatherTunerModuleView>(WeatherTunerCatalog.All.Count);
        foreach (var m in WeatherTunerCatalog.All)
            modules.Add(new WeatherTunerModuleView(m, _session.IsWeatherModuleUnlocked(m.Kind)));
        double cap = Sim.TankCapacity;
        return new WeatherTunerCardState(
            Available: _session.IsCompanionUnlocked,
            Modules: modules,
            Gears: Sim.Gears,
            FuelRatio: cap > 0.0 ? Sim.FuelTank / cap : 0.0,
            IsRunning: Sim.MotionState == TrainMotionState.Running,
            InGarage: _session.IsInGarage,
            WarmupKind: Sim.IsWeatherTunerWarmingUp ? Sim.PendingTunedWeather : null,
            WarmupRemainingSec: Sim.OverloadRemainingSeconds,
            ActiveTunedKind: _weatherDirector.TunedKindForSave,
            ActiveRemainingSec: _weatherDirector.ActiveRemainingSeconds);
    }

    private void OnWeatherUnlockRequested(WeatherKind kind)
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (_session.TryUnlockWeatherModule(kind, out var fail))
        {
            AudioController.TryPlaySfx("unlock", 0.3f);
            _tunerCard?.Flash(now);
            var m = WeatherTunerCatalog.FindByKind(kind);
            ShowStatusToast($"「{m?.DisplayName}」 해금 — 주행 중 [가동]으로 「{m?.WeatherName}」 기상을 부를 수 있습니다.", now, 5.0);
        }
        else
        {
            ShowStatusToast(fail ?? "지금은 해금할 수 없습니다.", now);
        }
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void OnWeatherStartRequested(WeatherKind kind)
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (_session.TryStartWeatherTuner(kind, out var fail))
        {
            ShowStatusToast($"기상 조율기 과부하 가동 — {WeatherTunerCatalog.WarmupSeconds:0}초 예열 뒤 냉각 정차합니다.", now, 5.0);
        }
        else
        {
            ShowStatusToast(fail ?? "지금은 가동할 수 없습니다.", now);
        }
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }
}
