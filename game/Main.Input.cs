using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 입력 처리: 마우스·키 입력, 상태 토스트, 손잡이·닫기 판정 영역.
/// </summary>
public partial class Main
{
    // ---- 입력 처리 ----

    public override void _UnhandledInput(InputEvent e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        if (e is InputEventMouseButton { Pressed: true })
            _tooltip.Hide();

        // 휠클릭: 4단계 순환(일반 → 확대 → 최소화 → 중간 → 일반). 드래그 중이면 무시(V1_V2_TECH 3.5절, 검토 #9).
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            CycleViewByMiddleClick();
            return;
        }

        // 최소화·중간 뷰: 맨 앞에서 전용 입력으로 격리해 일반/확장/외부 뷰 유령 클릭을 원천 차단한다(검토 #2·#3).
        if (_state is DockState.Collapsed or DockState.Medium)
        {
            HandleCompactWindowInput(e);
            return;
        }

        // Phase 3D-2(4.6절 3번): 사운드 슬라이더 패널이 열려 있을 때 패널 밖 클릭으로 닫기(백드롭 없이)
        if (_soundPanel is { IsOpen: true } && e is InputEventMouseButton { Pressed: true } spMb
            && !_soundPanel.GetGlobalRect().HasPoint(spMb.Position))
        {
            _soundPanel.Close();
            if (spMb.ButtonIndex == MouseButton.Left)
                return;
        }

        // 1. 컷신 오버레이 활성 시(UI-06 Control이 카드/버튼/무대 입력 전담): 뒤 UI 오작동 방지
        if (_cutscene.IsActive)
            return;

        // 3. 외부 주행 뷰: 우클릭 메뉴 (호버 [◀ 패널] 버튼은 HudOverlays Control 전담)
        if (_view == ActiveView.ExteriorView && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            ShowViewContextMenu();
            return;
        }

        // 4. 확장 패널 뷰별 입력 우선 처리(구역 상세 / 일지 / 승무원 / 자원 효율 / 도감)
        if (!_cutscene.IsActive && _state == DockState.Expanded && IsPanelExpandedView)
        {
            if (_view == ActiveView.InteriorView && HandleTunerInput(e, now))
                return;
            if (_view == ActiveView.InteriorView && _interior.HandleInput(e, _expandedContentRect, Sim, now, _scale))
            {
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.JournalView && _journal.HandleInput(e, _expandedContentRect, _session, _scale, out var requestedCut, out bool isReplay))
            {
                if (requestedCut is not null)
                    OpenCutscene(requestedCut, isReplay);
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.CrewView && _crew.HandleInput(e, _expandedContentRect, _session, now, _scale))
            {
                QueueRedraw();
                return;
            }
            if (_view == ActiveView.CodexView && _codexView.HandleInput(e, _expandedContentRect, _session, now, _scale))
            {
                QueueRedraw();
                return;
            }
        }

        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (_devDiag)
        {
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} view={_view} cut={_cutscene.IsActive} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }

        // 5. 확장 패널 상단 5탭 & 우측 3버튼([머무르기], [외부 뷰], [∨] 접기) — IsPanelExpandedView 가드 필수(3.4절)
        if (!_cutscene.IsActive && _state == DockState.Expanded && IsPanelExpandedView)
        {
            if (ExpandedCloseHitRect().HasPoint(mb.Position))
            {
                if (mb.ButtonIndex == MouseButton.Left)
                    SwitchToNormalBar();
                else if (mb.ButtonIndex == MouseButton.Right)
                    ApplyState(DockState.Collapsed);
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_panelStayBtnRect.Size.X > 1f && _panelStayBtnRect.HasPoint(mb.Position))
                {
                    Sim.ToggleStay();
                    QueueRedraw();
                    return;
                }
                if (_panelExteriorBtnRect.Size.X > 1f && _panelExteriorBtnRect.HasPoint(mb.Position))
                {
                    _lastPanelView = _view;
                    SwitchToExteriorView(expanded: true, hideHud: true);
                    return;
                }
                if (_tabInteriorRect.HasPoint(mb.Position))
                {
                    SwitchToInteriorView();
                    return;
                }
                if (_tabJournalRect.HasPoint(mb.Position))
                {
                    SwitchToJournalView();
                    return;
                }
                if (_tabCrewRect.HasPoint(mb.Position))
                {
                    SwitchToCrewView();
                    return;
                }
                if (_tabResourceRect.HasPoint(mb.Position))
                {
                    SwitchToResourceView();
                    return;
                }
                if (_tabCodexRect.HasPoint(mb.Position))
                {
                    SwitchToCodexView();
                    return;
                }
            }
        }

        // 7. 일반 뷰·확장 패널 우클릭으로 뷰 컨텍스트 메뉴 열기(컴팩트 HUD·배지·말풍선 클릭은 Control 장면 전담)
        if (!_cutscene.IsActive && mb.ButtonIndex == MouseButton.Right)
        {
            ShowViewContextMenu();
        }
    }

    private void ShowStatusToast(string text, double now, double durationSeconds = 4.0)
    {
        _statusToastText = text;
        _statusToastUntil = now + durationSeconds;
    }

    private void ShowViewContextMenu() => ShowContextPopup(_viewMenu);

    private Rect2 ExpandedCloseHitRect()
    {
        float grow = (Px(HandleHitDp) - _expandedCloseRect.Size.X) / 2f;
        return _expandedCloseRect.Grow(grow);
    }
}
