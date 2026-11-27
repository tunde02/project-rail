using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 최소화 뷰(208×64dp) 및 중간 뷰(320×136dp) 공용 위치 해석·드래그·클릭 처리(docs/V1_V2_TECH.md, docs/VIEW_RENDER_STUDY.md 18절).
/// - 창 위 휠클릭 = 4단계 순환(일반 → 확대 → 최소화 → 중간 → 일반). 드래그 중 휠클릭은 무시한다.
/// - 최소화·중간 뷰 모두 좌클릭 드래그(4dp 문턱)로 옮기고 각자 독립 좌표(CollapsedTabX/Y, MediumViewX/Y)를 저장한다.
/// - 최소화 뷰 짧게 좌클릭 = 일반 뷰 복귀.
/// - 중간 뷰 말풍선 알림 클릭 = 컷신은 바로 열어 종료 후 중간 뷰 복귀, 스토리 대화는 일반 뷰로 펼쳐 열기.
///   중간 뷰 배경 짧게 좌클릭 = 무시(드래그·휠클릭·우클릭만 허용, 2026-11-28 오너 결정 D-V1-1 B).
/// </summary>
public partial class Main
{
    private bool _miniTabPressed;
    private bool _miniTabDragging;
    private Vector2I _miniTabPressMouse;
    private Vector2I _miniTabPressWindow;
    private Vector2 _miniTabPressLocal;

    private bool IsCompactDraggableState => _state is DockState.Collapsed or DockState.Medium;

    /// <summary>최소화·중간 뷰의 화면 사각형 계산. 저장 위치가 화면 밖이면 보이는 모니터 안으로 끌어온다(검토 #7·#8).</summary>
    private Rect2I ResolveCompactWindowRect(
        Vector2I size, Rect2I primaryUsable, int? x, int? y, Vector2I? monitorSelectSize = null)
    {
        var rects = new List<MiniTabPlacement.IntRect>();
        int count = DisplayServer.GetScreenCount();
        for (int i = 0; i < count; i++)
        {
            Rect2I u = DisplayServer.ScreenGetUsableRect(i);
            rects.Add(new MiniTabPlacement.IntRect(u.Position.X, u.Position.Y, u.Size.X, u.Size.Y));
        }
        var primary = new MiniTabPlacement.IntRect(primaryUsable.Position.X, primaryUsable.Position.Y, primaryUsable.Size.X, primaryUsable.Size.Y);
        var r = MiniTabPlacement.Resolve(x, y, size.X, size.Y, rects, primary, monitorSelectSize?.X, monitorSelectSize?.Y);
        return new Rect2I(r.X, r.Y, r.Width, r.Height);
    }

    /// <summary>휠클릭·메뉴 공통: 최소화 뷰로 바꾼다. 재생 중인 컷신은 완료 처리 없이 닫는다(강제 컷신은 펼칠 때 다시 열린다).</summary>
    private void CollapseToMiniTab()
    {
        if (_state == DockState.Collapsed) return;
        if (_cutscene.IsActive)
        {
            _cutscene.CloseWithoutComplete();
            _preCutsceneState = null;
        }
        _soundPanel?.CloseImmediate();
        _tooltip.Hide();
        ApplyState(DockState.Collapsed);
    }

    /// <summary>휠클릭·메뉴 공통: 중간 뷰(320×136dp)로 바꾼다.</summary>
    private void SwitchToMediumView()
    {
        if (_state == DockState.Medium) return;
        if (_cutscene.IsActive)
        {
            _cutscene.CloseWithoutComplete();
            _preCutsceneState = null;
        }
        _soundPanel?.CloseImmediate();
        _tooltip.Hide();
        ApplyState(DockState.Medium);
    }

    /// <summary>최소화·중간 뷰 공용 입력: 우클릭은 메뉴, 좌클릭은 드래그 이동 또는 클릭 동작.</summary>
    private void HandleCompactWindowInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            ShowMiniTabContextMenu();
            return;
        }
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed)
            {
                _miniTabPressed = true;
                _miniTabDragging = false;
                _miniTabPressMouse = DisplayServer.MouseGetPosition();
                _miniTabPressWindow = DisplayServer.WindowGetPosition();
                _miniTabPressLocal = mb.Position;
            }
            else if (_miniTabPressed)
            {
                FinishMiniTabPress(click: !_miniTabDragging, clickLocalPos: mb.Position);
            }
        }
        else if (e is InputEventMouseMotion)
        {
            UpdateMiniTabDrag();
        }
    }

    /// <summary>
    /// 드래그 중이면 창을 커서를 따라 옮긴다. 창 로컬 좌표는 창이 움직이면 바뀌므로 화면 좌표로 계산한다.
    /// 매 프레임과 마우스 이동 이벤트에서 부른다.
    /// </summary>
    private void UpdateMiniTabDrag()
    {
        if (!_miniTabPressed) return;
        if (!IsCompactDraggableState)
        {
            _miniTabPressed = _miniTabDragging = false;
            return;
        }

        Vector2I mouse = DisplayServer.MouseGetPosition();
        Vector2I delta = mouse - _miniTabPressMouse;
        if (!_miniTabDragging && MiniTabPlacement.IsDrag(delta.X, delta.Y, _scale))
            _miniTabDragging = true;

        if (_miniTabDragging)
        {
            Vector2I target = _miniTabPressWindow + delta;
            int screen = DisplayServer.GetPrimaryScreen();
            Rect2I rect = ResolveCompactWindowRect(_winSize, DisplayServer.ScreenGetUsableRect(screen), target.X, target.Y);
            if (rect.Position != DisplayServer.WindowGetPosition())
                DisplayServer.WindowSetPosition(rect.Position);
        }

        // 떼기 이벤트를 놓친 경우(캡처 해제 등) 드래그를 끝낸다.
        if ((DisplayServer.MouseGetButtonState() & MouseButtonMask.Left) == 0 && _miniTabDragging)
            FinishMiniTabPress(click: false, clickLocalPos: _miniTabPressLocal);
    }

    private void FinishMiniTabPress(bool click, Vector2 clickLocalPos)
    {
        _miniTabPressed = false;
        if (_miniTabDragging)
        {
            _miniTabDragging = false;
            Vector2I p = DisplayServer.WindowGetPosition();
            if (_state == DockState.Collapsed)
                _session.UpdateUiSettings(_session.UiSettings with { CollapsedTabX = p.X, CollapsedTabY = p.Y });
            else if (_state == DockState.Medium)
                _session.UpdateUiSettings(_session.UiSettings with { MediumViewX = p.X, MediumViewY = p.Y });
            return;
        }

        if (!click) return;

        // 중간 뷰: 말풍선 알림 클릭만 처리하고, 배경 짧은 좌클릭은 무시한다(2026-11-28 오너 결정 D-V1-1 B)
        if (_state == DockState.Medium)
        {
            if (_mediumBubbleAlertRect.Size.X > 1f
                && (_mediumBubbleAlertRect.HasPoint(clickLocalPos) || _mediumBubbleAlertRect.HasPoint(_miniTabPressLocal)))
            {
                if (Story.TryPeekCutscene(CutsceneDisplayMode.Forced, out var forced) && forced is not null)
                {
                    OpenCutscene(forced, isReplay: false);
                    QueueRedraw();
                    return;
                }
                if (Story.PendingStoryDialogueCount > 0)
                {
                    SwitchToNormalBar();
                    OpenStoryDialogue();
                    return;
                }
                if (NextNotificationCutscene() is { } notif)
                {
                    OpenCutscene(notif, isReplay: false);
                    QueueRedraw();
                    return;
                }
            }
            return;
        }

        // 최소화 뷰 짧은 좌클릭: 일반 뷰 복귀
        SwitchToNormalBar();
        SyncForcedCutscene();
    }
}
