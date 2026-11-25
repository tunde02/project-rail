using System;
using System.Collections.Generic;
using System.IO;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 최소화 뷰(접힘 미니 탭)와 UI 설정 저장(docs/VIEW_RENDER_STUDY.md 18절, 2026-11-26 오너 지시).
/// - 최소화 뷰를 뺀 모든 상태에서 창 위 휠클릭 = 최소화 뷰로(반투명·클릭 통과 토글은 제거).
/// - 최소화 뷰는 좌클릭 드래그로 옮긴다(4dp 문턱). 위치는 UI 설정에 저장해 다른 뷰에 갔다 와도, 다시 실행해도 유지한다.
///   화면 구성이 바뀌어 화면 밖이 되면 가장 가까운 모니터 안으로 끌어온다.
/// - 최소화 뷰를 짧게 좌클릭하면 일반 뷰로 간다(일반 뷰는 위치와 관계없이 기본 모니터 하단).
/// - UI 설정은 Phase 3D 통합 세이브 전까지 user://ui_settings.json에 따로 쓴다(--no-save면 읽지도 쓰지도 않는다).
/// </summary>
public partial class Main
{
    private const string UiSettingsPath = "user://ui_settings.json";

    private bool _miniTabPressed;
    private bool _miniTabDragging;
    private Vector2I _miniTabPressMouse;
    private Vector2I _miniTabPressWindow;

    private void LoadUiSettings()
    {
        if (_noSaveMode) return;
        try
        {
            string path = ProjectSettings.GlobalizePath(UiSettingsPath);
            if (!File.Exists(path)) return;
            var loaded = SnapshotJson.DeserializeUiSettings(File.ReadAllText(path));
            if (loaded is not null)
                _session.UiSettings = loaded;
        }
        catch (Exception e)
        {
            GD.PushWarning($"UI 설정 읽기 실패(기본값으로 계속): {e.Message}");
        }
    }

    private void SaveUiSettings()
    {
        if (_noSaveMode) return;
        try
        {
            string path = ProjectSettings.GlobalizePath(UiSettingsPath);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, SnapshotJson.SerializeUiSettings(_session.UiSettings));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e)
        {
            GD.PushWarning($"UI 설정 저장 실패: {e.Message}");
        }
    }

    /// <summary>최소화 뷰를 둘 화면 사각형. 저장 위치가 화면 밖이면 보이는 곳으로 끌어온다.</summary>
    private Rect2I ResolveMiniTabRect(int size, Rect2I primaryUsable, int? x, int? y)
    {
        var rects = new List<MiniTabPlacement.IntRect>();
        int count = DisplayServer.GetScreenCount();
        for (int i = 0; i < count; i++)
        {
            Rect2I u = DisplayServer.ScreenGetUsableRect(i);
            rects.Add(new MiniTabPlacement.IntRect(u.Position.X, u.Position.Y, u.Size.X, u.Size.Y));
        }
        var primary = new MiniTabPlacement.IntRect(primaryUsable.Position.X, primaryUsable.Position.Y, primaryUsable.Size.X, primaryUsable.Size.Y);
        var r = MiniTabPlacement.Resolve(x, y, size, rects, primary);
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
        _tooltip.Hide();
        ApplyState(DockState.Collapsed);
    }

    /// <summary>최소화 뷰의 입력: 좌클릭 누름에서 드래그를 준비하고, 떼면 드래그였으면 위치 저장, 아니면 일반 뷰로.</summary>
    private void HandleMiniTabInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed)
            {
                _miniTabPressed = true;
                _miniTabDragging = false;
                _miniTabPressMouse = DisplayServer.MouseGetPosition();
                _miniTabPressWindow = DisplayServer.WindowGetPosition();
            }
            else if (_miniTabPressed)
            {
                FinishMiniTabPress(click: !_miniTabDragging);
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
        if (_state != DockState.Collapsed)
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
            Rect2I rect = ResolveMiniTabRect(_winSize.X, DisplayServer.ScreenGetUsableRect(screen), target.X, target.Y);
            if (rect.Position != DisplayServer.WindowGetPosition())
                DisplayServer.WindowSetPosition(rect.Position);
        }

        // 떼기 이벤트를 놓친 경우(캡처 해제 등) 드래그를 끝낸다.
        if ((DisplayServer.MouseGetButtonState() & MouseButtonMask.Left) == 0 && _miniTabDragging)
            FinishMiniTabPress(click: false);
    }

    private void FinishMiniTabPress(bool click)
    {
        _miniTabPressed = false;
        if (_miniTabDragging)
        {
            _miniTabDragging = false;
            Vector2I p = DisplayServer.WindowGetPosition();
            _session.UiSettings = _session.UiSettings with { CollapsedTabX = p.X, CollapsedTabY = p.Y };
            SaveUiSettings();
            return;
        }

        if (!click) return;
        SwitchToNormalBar();
        SyncForcedCutscene();
        // 15.2절: 최소화 뷰의 대화 알림을 눌렀으면 펼치면서 바로 대화를 연다(강제 컷신이 먼저면 컷신 뒤에 알림으로 남음)
        if (!_cutscene.IsActive && Story.PendingStoryDialogueCount > 0)
            OpenStoryDialogue();
    }
}
