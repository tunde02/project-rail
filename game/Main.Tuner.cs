using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3C 공방 감정 조율 장치 연동(docs/PHASE3_TECH.md 4.2절).
/// 구역 상세 뷰에서 공방 칸을 선택하면 조율 카드를 그리고, [감정 조율 실행] → session.TryUnlockCurrentEmotion(),
/// 성공하면 클라이맥스가 컷신 큐(알림 배지)에 들어가고 카드의 [장면 보기 ▶]로도 같은 항목을 연다.
/// </summary>
public partial class Main
{
    private readonly EmotionTunerView _tuner = new();

    private bool IsTunerCardVisible => _view == ActiveView.InteriorView && _interior.SelectedZone == ZoneType.Workshop;

    /// <summary>조율 조건이 모두 갖춰졌는지(구역 상세 탭 알림 점 표시용).</summary>
    private bool IsTunerReady() =>
        _session is not null && EmotionTunerPanel.Evaluate(Story, Sim).Phase == EmotionTunerPhase.Ready;

    private void DrawTunerCard(double now)
    {
        if (!IsTunerCardVisible)
        {
            _tuner.Hide();
            return;
        }
        var state = EmotionTunerPanel.Evaluate(Story, Sim);
        _tuner.Draw(this, _interior.ViewportRect, state, now, _scale);
    }

    /// <summary>
    /// 조율 카드 클릭을 처리한다. 카드 안 클릭이면 true(뒤 단면 드래그·칸 선택으로 넘기지 않음).
    /// 카드 위 휠도 소비해 뒤 단면이 줌되지 않게 한다(교차 검토 L6).
    /// </summary>
    private bool HandleTunerInput(InputEvent e, double now)
    {
        if (!IsTunerCardVisible || e is not InputEventMouseButton mb)
            return false;
        if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight)
            return _tuner.CardRect.Size.X > 1f && _tuner.CardRect.HasPoint(mb.Position);
        if (mb.ButtonIndex != MouseButton.Left || !mb.Pressed)
            return false;
        if (!_tuner.HandleClick(mb.Position, out var action))
            return false;

        switch (action)
        {
            case EmotionTunerView.Action.Tune:
            {
                // 해금하면 열차가 다음 구간으로 넘어가므로 감정 이름은 실행 전에 잡아 둔다(교차 검토 H1).
                string? emotionName = Story.GetEmotionTunerStatus(Sim)?.EmotionName;
                var result = _session.TryUnlockCurrentEmotion();
                if (result.Succeeded)
                {
                    _tuner.Flash(now);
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
                break;
            }
            case EmotionTunerView.Action.ViewScene:
            {
                var state = EmotionTunerPanel.Evaluate(Story, Sim);
                if (EmotionTunerPanel.FindPendingClimax(Story, state) is { } climax && !_cutscene.IsForcedActive)
                    OpenCutscene(climax, isReplay: false);
                break;
            }
        }
        QueueRedraw();
        return true;
    }
}
