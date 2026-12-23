using System;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 객실 클릭(외부 열차 칸 · 구역 상세 패널) 시 열리는 별개의 객실 내부 확대 UI 연결부.
/// </summary>
public partial class Main
{
    private const string RoomDetailOverlayScenePath = "res://ui/RoomDetailOverlay.tscn";
    private RoomDetailOverlay? _roomDetailOverlay;

    private bool IsRoomDetailOpen => _roomDetailOverlay?.IsOpen == true;

    private void SetupRoomDetailOverlay()
    {
        if (_controlLayer is null) return;
        var packed = ResourceLoader.Load<PackedScene>(RoomDetailOverlayScenePath);
        if (packed is null)
        {
            GD.PushWarning($"객실 내부 UI 장면 로드 실패: {RoomDetailOverlayScenePath}");
            return;
        }
        _roomDetailOverlay = packed.Instantiate<RoomDetailOverlay>();
        _roomDetailOverlay.CloseRequested += CloseRoomDetail;
        _roomDetailOverlay.ZoneChanged += OnRoomDetailZoneChanged;
        _controlLayer.AddChild(_roomDetailOverlay);
    }

    private void TeardownRoomDetailOverlay()
    {
        if (_roomDetailOverlay is null) return;
        _roomDetailOverlay.CloseRequested -= CloseRoomDetail;
        _roomDetailOverlay.ZoneChanged -= OnRoomDetailZoneChanged;
    }

    private void OpenRoomDetail(ZoneType zone)
    {
        if (_roomDetailOverlay is null || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium)
            return;
        _tooltip.Hide();
        _soundPanel?.Close();
        AudioController.TryPlaySfx("ui_click");
        _interior.SelectZone(zone);
        _roomDetailOverlay.Open(zone);
        UpdateControlUiLayout(0f);
        UpdateHoverAndClickThrough(0f, force: true);
        QueueWorldRedraw();
    }

    private void CloseRoomDetail()
    {
        if (_roomDetailOverlay is null || !_roomDetailOverlay.IsOpen)
            return;
        AudioController.TryPlaySfx("ui_click");
        _roomDetailOverlay.Close();
        UpdateControlUiLayout(0f);
        UpdateHoverAndClickThrough(0f, force: true);
        QueueWorldRedraw();
    }

    private void OnRoomDetailZoneChanged(ZoneType zone)
    {
        AudioController.TryPlaySfx("ui_click");
        _interior.SelectZone(zone);
        QueueWorldRedraw();
    }

    private void UpdateRoomDetailLayout()
    {
        if (_roomDetailOverlay is null) return;
        if (!_roomDetailOverlay.IsOpen)
        {
            _roomDetailOverlay.Visible = false;
            return;
        }
        if (_cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium)
        {
            _roomDetailOverlay.Close();
            return;
        }

        // ControlOverlayLayer.Offset.Y = _canvasOffsetY이므로,
        // fixed-canvas 전체 영역(0.._osWinSize)을 덮으려면 Overlay Position.Y = -_canvasOffsetY로 맞춘다.
        Vector2 overlayPos = IsFixedCanvasActive ? new Vector2(0, -_canvasOffsetY) : Vector2.Zero;
        Vector2 overlaySize = IsFixedCanvasActive
            ? new Vector2(_osWinSize.X, _osWinSize.Y)
            : new Vector2(_winSize.X, _winSize.Y);
        float visibleWorldH = IsFixedCanvasActive
            ? MathF.Max(1f, _revealAnim.CurrentHeight)
            : overlaySize.Y;
        _roomDetailOverlay.UpdateState(overlayPos, overlaySize, visibleWorldH, _scale, Sim);
    }
}
