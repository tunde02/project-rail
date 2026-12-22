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
    /// <summary>
    /// 2D 월드 그리기를 담당하는 클리핑 전용 Control 래퍼(교차 검토 #7 2순위).
    /// Node2D의 CanvasItemSetClip과 달리 Control.ClipContents=true는 GL 시저로 자기 _Draw를 확실히 자른다.
    /// </summary>
    private sealed partial class WorldCanvasControl : Control
    {
        private readonly Action<CanvasItem> _onDraw;
        public WorldCanvasControl(Action<CanvasItem> onDraw)
        {
            _onDraw = onDraw;
            Name = "WorldCanvasClip";
            ClipContents = true;
            MouseFilter = MouseFilterEnum.Ignore;
        }
        public override void _Draw() => _onDraw(this);
    }

    private WorldCanvasControl? _worldCanvas;
    private WorldCanvasControl? _interiorCanvasHost;

    private void SetupWorldCanvas()
    {
        _worldCanvas = new WorldCanvasControl(OnWorldCanvasDraw);
        AddChild(_worldCanvas);
    }

    private void SetupInteriorCanvasHost()
    {
        if (_controlLayer is null || _interiorCanvasHost is not null) return;
        _interiorCanvasHost = new WorldCanvasControl(OnInteriorCanvasDraw)
        {
            Name = "InteriorCanvasHost",
            ClipContents = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        _interiorCanvasHost.GuiInput += OnInteriorCanvasGuiInput;
        _controlLayer.AddChild(_interiorCanvasHost);
    }

    private void OnInteriorCanvasGuiInput(InputEvent e)
    {
        if (_cutscene.IsActive || _state is not (DockState.Docked or DockState.Expanded) || _view != ActiveView.InteriorView || _interiorCanvasHost is null)
            return;
        // _interiorCanvasHost 로컬 좌표를 Main 로컬 좌표로 변환해 2D 객실 클릭·드래그·휠을 전달한다.
        InputEvent translated = e;
        if (e is InputEventMouse mouse)
        {
            var copy = (InputEventMouse)mouse.Duplicate();
            copy.Position = mouse.Position + _interiorCanvasHost.Position;
            translated = copy;
        }
        if (_interior.HandleInput(translated, _expandedContentRect, Sim, _clock.Elapsed.TotalSeconds, _scale))
        {
            _interiorCanvasHost.AcceptEvent();
            QueueRedraw();
            QueueWorldRedraw();
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            _interiorCanvasHost.AcceptEvent();
            ShowViewContextMenu();
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            _interiorCanvasHost.AcceptEvent();
            CycleViewByMiddleClick();
        }
    }

    private void OnInteriorCanvasDraw(CanvasItem canvas)
    {
        if (_cutscene.IsActive || _state is not (DockState.Docked or DockState.Expanded) || _view != ActiveView.InteriorView || _expandedRect.Size.X <= 1f || _interiorCanvasHost is null)
            return;
        double now = _clock.Elapsed.TotalSeconds;
        Vector2 origin = _interiorCanvasHost.Position;
        canvas.DrawSetTransform(-origin);
        var bodyRect = new Rect2(
            _expandedRect.Position.X + Px(2),
            _expandedContentRect.Position.Y - Px(2),
            Mathf.Max(0f, _expandedRect.Size.X - Px(4)),
            Mathf.Max(0f, _expandedRect.End.Y - _expandedContentRect.Position.Y));
        canvas.DrawRect(bodyRect, UiStyle.PanelBg);
        _interior.Draw(canvas, _expandedContentRect, Sim, _buffs, now, _scale);
        canvas.DrawSetTransform(Vector2.Zero);
    }

    public override void _Draw()
    {
        // 실제 2D 그리기는 _worldCanvas.QueueRedraw() -> OnWorldCanvasDraw가 수행한다.
    }

    private void QueueWorldRedraw()
    {
        _worldCanvas?.QueueRedraw();
        _interiorCanvasHost?.QueueRedraw();
    }

    private void OnWorldCanvasDraw(CanvasItem canvas)
    {
        PerfBeginDraw();
        DrawFrame(canvas);
        PerfEndDraw();
    }

    private void ApplyFixedCanvasClipAndFade()
    {
        if (_worldCanvas is not null)
        {
            if (IsFixedCanvasActive)
            {
                float revealH = MathF.Max(1f, _revealAnim.CurrentHeight);
                _worldCanvas.ClipContents = true;
                _worldCanvas.Position = new Vector2(0, _winSize.Y - revealH);
                _worldCanvas.Size = new Vector2(_osWinSize.X, revealH);
            }
            else
            {
                _worldCanvas.ClipContents = false;
                _worldCanvas.Position = Vector2.Zero;
                _worldCanvas.Size = new Vector2(_winSize.X, _winSize.Y);
            }
            _worldCanvas.QueueRedraw();
        }
        _interiorCanvasHost?.QueueRedraw();

        // 중앙 별도 팝업은 배경 노출 높이와 무관하게 항상 불투명 표시(Visible로 제어).
        var mod = Colors.White;
        if (_expandedShell is not null) _expandedShell.Modulate = mod;
        if (_interiorCanvasHost is not null) _interiorCanvasHost.Modulate = mod;
        if (_journalTab is not null) _journalTab.Modulate = mod;
        if (_crewTab is not null) _crewTab.Modulate = mod;
        if (_resourceTab is not null) _resourceTab.Modulate = mod;
        if (_codexTab is not null) _codexTab.Modulate = mod;
        if (_interiorPanel is not null) _interiorPanel.Modulate = mod;
        if (_tunerCard is not null) _tunerCard.Modulate = mod;
        if (_cutscenePanel is not null) _cutscenePanel.Modulate = Colors.White;
    }

    private void DrawFrame(CanvasItem canvas)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var brass = UiStyle.Brass;

        if (_state == DockState.Collapsed)
            return; // V2 최소화 뷰 렌더링은 Control 장면(game/ui/MiniTabPanel.tscn, UI-01) 전담.
        if (_state == DockState.Medium)
        {
            DrawMediumView(canvas, brass, now);
            return;
        }

        var winVec = new Vector2(_winSize.X, _winSize.Y);
        var theme = SectionPresentation.ThemeFor(Story, Sim.Section);

        // 1. 외부 주행 2D 배경 + 열차
        // 교차 검토 #1: fixed-canvas에서는 OS 캔버스 전체 높이로 그려 레일 기준선이 1px도 흔들리지 않고,
        // WorldCanvasControl(ClipContents=true)이 위쪽 여백을 스르륵 자른다.
        float revealH = IsFixedCanvasActive ? MathF.Max(1f, _revealAnim.CurrentHeight) : _winSize.Y;
        var fullViewport = IsFixedCanvasActive
            ? new Rect2(0, -(_osWinSize.Y - revealH), _osWinSize.X, _osWinSize.Y)
            : new Rect2(Vector2.Zero, winVec);
        _exterior.Draw(canvas, fullViewport, Sim, _buffs, now, _scale, theme: theme,
            visibleTopY: IsFixedCanvasActive ? 0f : null,
            atmosphere: _currentAtmosphere,
            weather: _weatherDirector.ActiveKind,
            weatherIntensity: _weatherDirector.Intensity,
            rareSighting: _rareSightingDirector.Active,
            rareSightingProgress: _rareSightingDirector.Progress);

        // 2. 컷신 해금 클라이맥스 2D 무대(구역 상세 2D 차량 단면은 _interiorCanvasHost가 DimRect 위·탭 Control 아래에 그린다)
        if (_cutscene.IsActive)
        {
            if (IsFixedCanvasActive)
                canvas.DrawSetTransform(new Vector2(0, revealH - _winSize.Y));
            _cutscene.DrawStage(canvas, winVec, _hudRect, _scale, theme);
            if (IsFixedCanvasActive)
                canvas.DrawSetTransform(Vector2.Zero);
        }
    }

    private void DrawMediumView(CanvasItem canvas, Color brass, double now)
    {
        var winVec = new Vector2(_winSize.X, _winSize.Y);
        var fullRect = new Rect2(Vector2.Zero, winVec);

        var theme = SectionPresentation.ThemeFor(Story, Sim.Section);
        _exterior.Draw(canvas, fullRect, Sim, _buffs, now, _scale, focusLocomotive: true, theme: theme,
            atmosphere: _currentAtmosphere,
            weather: _weatherDirector.ActiveKind,
            weatherIntensity: _weatherDirector.Intensity,
            rareSighting: _rareSightingDirector.Active,
            rareSightingProgress: _rareSightingDirector.Progress);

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
        canvas.DrawRect(fullRect, borderCol, filled: false, width: borderW);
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
