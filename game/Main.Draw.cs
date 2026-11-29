using System;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 2D 게임 월드 렌더링 전용(외부 주행 배경·열차·해금 클라이맥스 2D 무대·구역 상세 2D 차량 단면).
/// 상시 HUD·배지·말풍선·컷신·툴팁·확장 5탭 크롬·일지·승무원·자원·도감은 모두 ControlOverlayLayer(game/ui/*.tscn)가 전담한다.
/// </summary>
public partial class Main
{
    public override void _Draw()
    {
        PerfBeginDraw();
        DrawFrame();
        PerfEndDraw();
    }

    private void DrawFrame()
    {
        double now = _clock.Elapsed.TotalSeconds;
        var brass = UiStyle.Brass;

        if (_state == DockState.Collapsed)
            return; // V2 최소화 뷰 렌더링은 Control 장면(game/ui/MiniTabPanel.tscn, UI-01) 전담.
        if (_state == DockState.Medium)
        {
            DrawMediumView(brass, now);
            return;
        }

        var winVec = new Vector2(_winSize.X, _winSize.Y);

        var theme = SectionPresentation.ThemeFor(Story, Sim.Section);

        // 1. 외부 주행 2D 배경 + 열차
        var fullViewport = new Rect2(Vector2.Zero, winVec);
        _exterior.Draw(this, fullViewport, Sim, _buffs, now, _scale, theme: theme);

        // 2. 컷신 해금 클라이맥스 2D 무대 또는 구역 상세 2D 차량 단면(UI-09 전환 전까지 2D 레이어 유지)
        if (_cutscene.IsActive)
        {
            _cutscene.DrawStage(this, winVec, _hudRect, _scale, theme);
        }
        else if (_state == DockState.Expanded && _view == ActiveView.InteriorView && _expandedRect.Size.X > 1f)
        {
            DrawRect(_expandedRect, UiStyle.PanelBg);
            _interior.Draw(this, _expandedContentRect, Sim, _buffs, now, _scale);
        }
    }

    private void DrawMediumView(Color brass, double now)
    {
        var winVec = new Vector2(_winSize.X, _winSize.Y);
        var fullRect = new Rect2(Vector2.Zero, winVec);

        var theme = SectionPresentation.ThemeFor(Story, Sim.Section);
        _exterior.Draw(this, fullRect, Sim, _buffs, now, _scale, focusLocomotive: true, theme: theme);

        int urgentCount = Story.PendingStoryDialogueCount
            + Story.CountPendingCutscenes(CutsceneDisplayMode.Forced)
            + PendingNotificationCutsceneCount();

        float borderW = Mathf.Max(1f, Px(2));
        Color borderCol;
        if (urgentCount > 0)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
            borderCol = brass.Lerp(UiStyle.BrassBright, _mediumHovered ? 1f : pulse);
            borderCol.A = _mediumHovered ? 1f : (0.70f + 0.30f * pulse);
        }
        else
        {
            borderCol = _mediumHovered ? UiStyle.BrassBright : brass;
        }
        DrawRect(fullRect, borderCol, filled: false, width: borderW);
    }

    private string FormatMotionShort() => Sim.MotionState switch
    {
        TrainMotionState.DockedAtStation => $"정차({Sim.DwellRemainingSeconds:0}s)",
        TrainMotionState.StayingAtStation => "머무르는 중",
        TrainMotionState.StalledOutOfFuel => "연료 정지",
        _ => $"→ {Sim.NextStationName} {Sim.LegProgressRatio * 100:0}%",
    };

    private (string Label, bool Highlighted) GetStayButtonVisual(bool compact)
    {
        if (Sim.MotionState == TrainMotionState.StayingAtStation)
            return ("출발", true);
        if (Sim.StayOnNextStation)
            return ("머무름✓", true);
        return (compact ? "머무름" : "머무르기", false);
    }
}
