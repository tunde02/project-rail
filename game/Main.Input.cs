using System;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

public partial class Main
{
    public override void _Input(InputEvent e)
    {
             if (HandleModalEscapeKey(e))
            return;
             if (HandleTextInputKey(e)) return;
             if (e is not InputEventMouseButton { Pressed: true } mb) return;
        _tooltip.Hide();
             Vector2 layerMouse = mb.Position - new Vector2(0, _canvasOffsetY);
        HandleTextInputOutsideClick(layerMouse);
        if (_soundPanel is { IsOpen: true } && !_soundPanel.GetGlobalRect().HasPoint(layerMouse))
            _soundPanel.Close();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_isTextInputFocused && e is InputEventKey) return;
             if (_canvasOffsetY != 0)
            e = MakeInputLocal(e);

        double now = _clock.Elapsed.TotalSeconds;

             if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            CycleViewByMiddleClick();
            return;
        }

             if (_state is DockState.Collapsed or DockState.Medium)
        {
            HandleCompactWindowInput(e);
            return;
        }

             if (_cutscene.IsActive)
            return;

             if (_state is DockState.Docked or DockState.Expanded && _view == ActiveView.InteriorView)
        {
            if (_interior.HandleInput(e, _expandedContentRect, Sim, now, _scale))
            {
                QueueRedraw();
                QueueWorldRedraw();
                return;
            }
        }

        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (_devDiag)
        {
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} view={_view} cut={_cutscene.IsActive} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }

             if (mb.ButtonIndex == MouseButton.Left
            && _view is ActiveView.NormalBar or ActiveView.ExteriorView
            && _rareSightingDirector.IsActive
            && _exterior.RareSightingBounds.Size.X > 1f
            && _exterior.RareSightingBounds.Grow(Px(10)).HasPoint(mb.Position))
        {
            var postcard = _rareSightingDirector.TryClickActive();
            if (postcard is not null)
            {
                bool newlyCollected = _session.DiscoverPostcard(postcard.Id);
                AudioController.TryPlaySfx(newlyCollected ? "unlock" : "ui_click", newlyCollected ? 0.28f : 0.65f);
                if (newlyCollected)
                    ShowStatusToast($"★ 희귀 풍경 엽서 수집: {postcard.Title} (도감에서 확인)", now, 5.5);

                             bool observed = newlyCollected && TryPlaySightingObservationScript(postcard, fromUserClick: true);
                if (!observed && CanOpenGirlChat && !_bubble.IsCasualOpen)
                {
                    var line = new DesktopRail.Core.Story.DialogueLine
                    {
                        Speaker = "girl",
                        Mood = _session.IsCompanionUnlocked ? "smile" : "neutral",
                        Text = postcard.GirlComment,
                    };
                    var pres = new DesktopRail.Core.Story.NarrativePresentation(
                        EntryId: $"casual:postcard:{postcard.Id}",
                        SourceId: postcard.Id,
                        Kind: DesktopRail.Core.Story.NarrativeKind.Bubble,
                        DisplayMode: DesktopRail.Core.Story.CutsceneDisplayMode.Notification,
                        Title: postcard.Title,
                        Lines: new[] { line },
                        PlayAlertSound: false,
                        OccurredAtElapsedSeconds: Sim.ElapsedSeconds,
                        Priority: 0,
                        Presentation: DesktopRail.Core.Story.DialoguePresentation.Ambient);
                    if (_bubble.OpenCasual(pres, Story.GirlMoodState, Story.PendingStoryDialogueCount))
                        _bubble.Update(0f, _session, canDisplay: true);
                }
                UpdateControlUiLayout(0f);
                QueueRedraw();
                return;
            }
        }

             if (mb.ButtonIndex == MouseButton.Left && !IsRoomDetailOpen)
        {
            bool overPanel = _state is DockState.Docked or DockState.Expanded && IsPanelExpandedView && _expandedRect.HasPoint(mb.Position);
            bool overHud = _hudRect.Size.X > 1f && _hudRect.HasPoint(mb.Position);
            if (!overPanel && !overHud)
            {
                float revealH = IsFixedCanvasActive ? MathF.Max(1f, _revealAnim.CurrentHeight) : _winSize.Y;
                Vector2 worldMouse = mb.Position - new Vector2(0, _winSize.Y - revealH);
                if (_exterior.HitTestCar(worldMouse) is { } carHit)
                {
                    OpenRoomDetail(carHit.Zone);
                    return;
                }
            }
        }

             if (mb.ButtonIndex == MouseButton.Right)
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
        if (_cutscene.IsActive || HasAnyModalPopup) return;
        ShowContextPopup(_viewMenu);
    }
}
