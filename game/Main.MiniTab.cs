using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

public partial class Main
{
    private bool _miniTabPressed;
    private bool _miniTabDragging;
    private Vector2I _miniTabPressMouse;
    private Vector2I _miniTabPressWindow;
    private Vector2 _miniTabPressLocal;

    private bool IsCompactDraggableState => _state is DockState.Collapsed or DockState.Medium;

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

             if (_state == DockState.Medium)
            return;

             SwitchToNormalBar();
        SyncForcedCutscene();
             if (!_cutscene.IsActive && Story.PendingStoryDialogueCount == 0 && QuestAlertCount > 0) OpenQuestPanel();
    }

     private void OnMediumAlertBubblePressed()
    {
        if (_state != DockState.Medium) return;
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
        }
    }
}
