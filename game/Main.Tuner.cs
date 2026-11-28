using DesktopRail.Core;
using DesktopRail.Core.Story;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3C 공방 감정 조율 장치 연동(UI-09b EmotionTunerCard Control 이벤트 처리).
/// </summary>
public partial class Main
{
    private bool IsTunerCardVisible => _view == ActiveView.InteriorView && _interior.SelectedZone == ZoneType.Workshop;

    /// <summary>조율 조건이 모두 갖춰졌는지(구역 상세 탭 알림 점 표시용).</summary>
    private bool IsTunerReady() =>
        _session is not null && EmotionTunerPanel.Evaluate(Story, Sim).Phase == EmotionTunerPhase.Ready;

    private void OnTunerTuneRequested()
    {
        if (_session is null) return;
        double now = _clock.Elapsed.TotalSeconds;
        string? emotionName = Story.GetEmotionTunerStatus(Sim)?.EmotionName;
        var result = _session.TryUnlockCurrentEmotion();
        if (result.Succeeded)
        {
            _tunerCard?.Flash(now);
            string opened = result.SectionAdvanced ? $" · {Sim.MaxUnlockedSection}구간 선로 개통" : "";
            ShowStatusToast($"「{emotionName}」 조율 완료{opened} — [장면 보기]로 확인하세요", now, 6.0);
        }
        else if (result.Failure == EmotionUnlockFailure.InGarage)
        {
            ShowStatusToast("차고 정차 중에는 조율할 수 없습니다.", now);
        }
        else
        {
            var status = Story.GetEmotionTunerStatus(Sim);
            ShowStatusToast(status?.BlockReason ?? "지금은 조율할 수 없습니다.", now);
        }
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void OnTunerViewSceneRequested()
    {
        if (_session is null) return;
        var state = EmotionTunerPanel.Evaluate(Story, Sim);
        if (EmotionTunerPanel.FindPendingClimax(Story, state) is { } climax && !_cutscene.IsForcedActive)
            OpenCutscene(climax, isReplay: false);
        QueueRedraw();
    }
}
