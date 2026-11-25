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

        // 최소화 뷰: 좌클릭 누름·뗌·끌기(드래그로 이동, 짧게 누르면 일반 뷰로). Main.MiniTab.cs
        if (_state == DockState.Collapsed)
        {
            HandleMiniTabInput(e);
            return;
        }

        // 휠클릭: 최소화 뷰를 뺀 모든 상태에서 창 위 휠클릭 = 최소화 뷰로(컷신·말풍선보다 먼저)
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            CollapseToMiniTab();
            return;
        }

        // 0. --dev-story 전용 [DEV] 미니 버튼 클릭 (컷신/확장/외부/기본 바 공통)
        if (_devStoryMode && _state != DockState.Collapsed
            && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } devMb
            && _devBtnRect.Size.X > 1f && _devBtnRect.HasPoint(devMb.Position))
        {
            ShowDevMenu();
            return;
        }

        // 1. 컷신 오버레이 활성 시 컷신 입력 최우선 처리
        if (_cutscene.IsActive)
        {
            if (_cutscene.HandleInput(e, out var completedCut, out bool dismissed, out bool wasReplay))
            {
                if (completedCut is not null)
                {
                    if (!wasReplay)
                    {
                        Story.CompleteCutscene(completedCut.SourceId);
                        Story.MarkJournalRead(completedCut.EntryId);
                    }
                    FinishCutsceneSession();
                }
                else if (dismissed)
                {
                    FinishCutsceneSession();
                }
                QueueRedraw();
                return;
            }
        }

        // 1B. 15.2절: 열린 스토리 대화 말풍선 클릭 = 다음 줄 / 마지막 줄 뒤 닫기(확인 완료 → 정차 조건 충족 시 자동 출발)
        if (!_cutscene.IsActive && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } bubbleMb
            && _bubble.HandleClick(Story, bubbleMb.Position))
        {
            UpdateBadgeLayout();
            QueueRedraw();
            return;
        }

        // 3. 외부 주행 뷰: 우클릭 메뉴 / 우상단 호버 [◀ 패널] 버튼 좌클릭
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && e is InputEventMouseButton { Pressed: true } extMb)
        {
            if (extMb.ButtonIndex == MouseButton.Right)
            {
                ShowViewContextMenu();
                return;
            }
            if (extMb.ButtonIndex == MouseButton.Left && _exteriorReturnBtnRect.Size.X > 1f && _exteriorReturnBtnRect.HasPoint(extMb.Position))
            {
                SwitchToLastPanelView();
                return;
            }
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

        // 6A. 알림/우체통 배지(HUD 표시 중 및 패널형 확장 뷰 공통)
        if (mb.ButtonIndex == MouseButton.Left)
        {
            if (_dialogueBadgeRect.Size.X > 1f && _dialogueBadgeRect.HasPoint(mb.Position))
            {
                if (!_cutscene.IsForcedActive)
                    OpenStoryDialogue();
                return;
            }
            if (_sceneBadgeRect.Size.X > 1f && _sceneBadgeRect.HasPoint(mb.Position))
            {
                if (!_cutscene.IsForcedActive && Story.TryPeekCutscene(CutsceneDisplayMode.Notification, out var notif) && notif is not null)
                {
                    OpenCutscene(notif, isReplay: false);
                    QueueRedraw();
                }
                return;
            }
            if (_journalBadgeRect.Size.X > 1f && _journalBadgeRect.HasPoint(mb.Position))
            {
                if (!_cutscene.IsForcedActive)
                {
                    _journal.FocusUnread(Story);
                    SwitchToJournalView();
                    QueueRedraw();
                }
                return;
            }
            if (_offlineBadgeRect.Size.X > 1f && _offlineBadgeRect.HasPoint(mb.Position))
            {
                var claim = _session.ClaimOfflineRewards();
                double totalFuel = claim.FuelToTank + claim.FuelToSurplus;
                ShowStatusToast($"밤사이 정산 수령 완료 (+연료 {totalFuel:0.0}, +톱니 {claim.GearsClaimed:0.0})", now);
                UpdateBadgeLayout();
                QueueRedraw();
                return;
            }
        }

        // 6B. 컴팩트 HUD 버튼들 — _hudRect.Size.X > 1f 단일 조건으로 유령 클릭 원천 차단(H4)
        bool hudVisible = _hudRect.Size.X > 1f;
        if (hudVisible)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_stayBtnRect.Size.X > 1f && _stayBtnRect.HasPoint(mb.Position))
                {
                    Sim.ToggleStay();
                    QueueRedraw();
                    return;
                }
                if (_exteriorBtnRect.Size.X > 1f && _exteriorBtnRect.HasPoint(mb.Position))
                {
                    if (_cutscene.IsForcedActive) return;
                    if (_view == ActiveView.ExteriorView)
                        SwitchToNormalBar();
                    else
                        SwitchToExteriorView(expanded: true, hideHud: true);
                    return;
                }
            }

            if (_handleRect.Size.X > 1f && HandleHitRect().HasPoint(mb.Position))
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (_cutscene.IsForcedActive) return;
                    if (_state == DockState.Docked)
                        SwitchToLastPanelView();
                    else
                        SwitchToNormalBar();
                }
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    if (_cutscene.IsActive)
                    {
                        _cutscene.CloseWithoutComplete();
                        _preCutsceneState = null;
                    }
                    ApplyState(DockState.Collapsed);
                }
                return;
            }
        }

        // 7. 일반 뷰·확장 패널 우클릭으로 뷰 컨텍스트 메뉴 열기(확장 창 높이 등 접근)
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

    private void ShowViewContextMenu()
    {
        if (_viewMenu == null) return;
        UpdateMenus();
        Vector2I screenPos = DisplayServer.MouseGetPosition();
        _viewMenu.Position = screenPos;
        _viewMenu.ResetSize();
        _viewMenu.Popup();
    }

    private Rect2 HandleHitRect()
    {
        float grow = (Px(HandleHitDp) - _handleRect.Size.X) / 2f;
        return _handleRect.Grow(grow).Intersection(_hudRect);
    }

    private Rect2 ExpandedCloseHitRect()
    {
        float grow = (Px(HandleHitDp) - _expandedCloseRect.Size.X) / 2f;
        return _expandedCloseRect.Grow(grow);
    }
}
