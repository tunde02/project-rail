using System;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 입력 처리: 휠클릭 뷰 순환, 최소화/중간 뷰 격리 입력, 구역 상세(2D Pan & Zoom) 및 배경 우클릭 뷰 메뉴.
/// 상시 HUD·배지·말풍선·컷신·확장 5탭 크롬·일지·승무원·자원·도감 입력은 모두 Control 장면이 전담한다.
/// </summary>
public partial class Main
{
    public override void _Input(InputEvent e)
    {
        // 객실 내부 확대 UI가 열려 있을 때 Esc로 닫는다.
        if (IsRoomDetailOpen && e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            CloseRoomDetail();
            GetViewport().SetInputAsHandled();
            return;
        }
        // 메모 입력 중에는 키 입력을 단축키·디버그 키 처리로 넘기지 않는다(COMPANION_V2_TECH 5.2절, #9).
        if (HandleTextInputKey(e)) return;
        // Stop Control 위 클릭에서도 툴팁 숨김과 사운드 패널 바깥 클릭 닫기가 일관되게 동작하도록 _Input에서 먼저 처리한다(교차 검토 1-8).
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        _tooltip.Hide();
        // 교차 검토 #3: _Input의 mb.Position은 뷰포트 좌표, _soundPanel.GetGlobalRect()는 CanvasLayer 기준 좌표이므로 오프셋을 보정한다.
        Vector2 layerMouse = mb.Position - new Vector2(0, _canvasOffsetY);
        HandleTextInputOutsideClick(layerMouse);
        if (_soundPanel is { IsOpen: true } && !_soundPanel.GetGlobalRect().HasPoint(layerMouse))
            _soundPanel.Close();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_isTextInputFocused && e is InputEventKey) return;
        // 교차 검토 #4: Node2D의 _UnhandledInput은 뷰포트 좌표를 받으므로 Main.Position 오프셋을 역적용한다.
        if (_canvasOffsetY != 0)
            e = MakeInputLocal(e);

        double now = _clock.Elapsed.TotalSeconds;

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

        // 1. 컷신 오버레이 활성 시(UI-06 Control이 카드/버튼/무대 입력 전담): 뒤 UI 오작동 방지
        if (_cutscene.IsActive)
            return;

        // 2. 구역 상세 탭 2D Pan & Zoom 입력(버튼·조율 카드는 InteriorPanel/EmotionTunerCard Control 전담)
        if (_state == DockState.Expanded && _view == ActiveView.InteriorView)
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

        // 3. 희귀 풍경(C-6) 좌클릭 시 즉시 수집 + 소녀 코멘트(D-C2)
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

                // 첫 수집은 3~5줄 관찰 대화를 먼저 열고, 못 열었거나 다시 클릭했으면 1줄 코멘트를 쓴다.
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

        // 3-1. 외부 열차 칸 좌클릭 시 해당 객실 내부 확대 UI 열기
        if (mb.ButtonIndex == MouseButton.Left && !IsRoomDetailOpen)
        {
            bool overPanel = _state == DockState.Expanded && IsPanelExpandedView && _expandedRect.HasPoint(mb.Position);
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

        // 4. 배경 우클릭으로 뷰 컨텍스트 메뉴 열기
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
        if (_cutscene.IsActive) return;
        ShowContextPopup(_viewMenu);
    }
}
