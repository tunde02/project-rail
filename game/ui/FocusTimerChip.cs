using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 포모도로 "집중 주행" 소형 타이머 칩 Control 장면(COMPANION_CONTENT_TECH.md 2.2절).
/// - 도트 아이콘 텍스처 사용(컬러 이모지 금지, 교차 검토 #16).
/// - FocusMode=None(NOACTIVATE 유지), 우클릭·휠클릭 전달.
/// </summary>
public partial class FocusTimerChip : Control
{
    public event Action? PauseResumePressed;
    public event Action? StopPressed;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _panel;
    private HBoxContainer? _hbox;
    private TextureRect? _iconRect;
    private Label? _stateLabel;
    private Label? _timeLabel;
    private Button? _pauseBtn;
    private Button? _stopBtn;

    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private float _appliedScale = -1f;

    public Rect2 ChipRect =>
        Visible && _panel is { Visible: true }
            ? new Rect2(_panel.Position, _panel.Size)
            : new Rect2();

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _panel = GetNodeOrNull<PanelContainer>("ChipPanel");
        _hbox = GetNodeOrNull<HBoxContainer>("ChipPanel/HBox");
        _iconRect = GetNodeOrNull<TextureRect>("ChipPanel/HBox/IconRect");
        _stateLabel = GetNodeOrNull<Label>("ChipPanel/HBox/StateLabel");
        _timeLabel = GetNodeOrNull<Label>("ChipPanel/HBox/TimeLabel");
        _pauseBtn = GetNodeOrNull<Button>("ChipPanel/HBox/PauseButton");
        _stopBtn = GetNodeOrNull<Button>("ChipPanel/HBox/StopButton");

        if (_iconRect is not null)
            _iconRect.Texture = ArtAssets.LoadIcon("station_lantern");

        if (_panel is not null)
            _panel.GuiInput += OnPassthroughGuiInput;

        if (_pauseBtn is not null)
        {
            _pauseBtn.FocusMode = FocusModeEnum.None;
            _pauseBtn.Pressed += OnPausePressed;
            _pauseBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_stopBtn is not null)
        {
            _stopBtn.FocusMode = FocusModeEnum.None;
            _stopBtn.Pressed += OnStopPressed;
            _stopBtn.GuiInput += OnPassthroughGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_iconRect is not null) _iconRect.Texture = null;
        if (_panel is not null) _panel.GuiInput -= OnPassthroughGuiInput;
        if (_pauseBtn is not null) { _pauseBtn.Pressed -= OnPausePressed; _pauseBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_stopBtn is not null) { _stopBtn.Pressed -= OnStopPressed; _stopBtn.GuiInput -= OnPassthroughGuiInput; }

        _panelStyle?.Dispose(); _panelStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int b1 = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        int fs = UiStyle.FontPx(9.5f, scale, 8);

        _panelStyle?.Dispose();
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.09f, 0.15f, 0.94f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 7f * scale,
            ContentMarginRight = 6f * scale,
            ContentMarginTop = 3f * scale,
            ContentMarginBottom = 3f * scale,
        };
        _panel?.AddThemeStyleboxOverride("panel", _panelStyle);
        _hbox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(5f * scale)));

        if (_iconRect is not null)
            _iconRect.CustomMinimumSize = new Vector2(MathF.Max(12f, 14f * scale), MathF.Max(12f, 14f * scale));

        _stateLabel?.AddThemeFontSizeOverride("font_size", fs);
        if (_timeLabel is not null)
        {
            _timeLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 9));
            _timeLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }

        _btnNormalStyle?.Dispose();
        _btnNormalStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.18f, 0.16f, 0.24f, 0.92f),
            BorderColor = UiStyle.BrassDim,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 5f * scale,
            ContentMarginRight = 5f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };
        _btnHoverStyle?.Dispose();
        _btnHoverStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.28f, 0.23f, 0.34f, 0.98f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 5f * scale,
            ContentMarginRight = 5f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };

        foreach (var btn in new[] { _pauseBtn, _stopBtn })
        {
            if (btn is null) continue;
            btn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.5f, scale, 8));
            btn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            btn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
        }
    }

    public void UpdateState(FocusTimer timer, DateTimeOffset utcNow, Vector2 winSize, float scale, float rightMarginX)
    {
        if (timer.State == FocusTimerState.Idle)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = winSize;

        TimeSpan rem = timer.GetRemaining(utcNow);
        int totalSec = Math.Max(0, (int)Math.Ceiling(rem.TotalSeconds));
        int min = totalSec / 60;
        int sec = totalSec % 60;

        if (_stateLabel is not null)
        {
            var (text, col) = timer.State switch
            {
                FocusTimerState.Focusing => ("집중 주행", UiStyle.BrassBright),
                FocusTimerState.Break => ("휴식 정차", UiStyle.SuccessMint),
                FocusTimerState.Paused => (timer.ActiveOrPausedPhase == FocusTimerState.Break ? "휴식 멈춤" : "집중 멈춤", UiStyle.AlertAmber),
                _ => ("집중", UiStyle.TextSecondary),
            };
            _stateLabel.Text = text;
            _stateLabel.AddThemeColorOverride("font_color", col);
            if (_panelStyle is not null)
                _panelStyle.BorderColor = col;
        }

        if (_timeLabel is not null)
            _timeLabel.Text = $"{min:00}:{sec:00}";

        if (_pauseBtn is not null)
            _pauseBtn.Text = timer.State == FocusTimerState.Paused ? "이어서" : "일시정지";

        if (_panel is not null)
        {
            Vector2 sz = _panel.GetCombinedMinimumSize();
            float x = MathF.Max(8f * scale, rightMarginX - sz.X);
            float y = 10f * scale;
            _panel.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
            _panel.Size = new Vector2(Mathf.Round(sz.X), Mathf.Round(sz.Y));
        }
    }

    private void OnPausePressed() => PauseResumePressed?.Invoke();
    private void OnStopPressed() => StopPressed?.Invoke();

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Right)
        {
            AcceptEvent();
            ContextMenuRequested?.Invoke();
        }
        else if (mb.ButtonIndex == MouseButton.Middle)
        {
            AcceptEvent();
            MiddleClickRequested?.Invoke();
        }
    }
}
