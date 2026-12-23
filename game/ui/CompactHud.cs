using System;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 일반 뷰 컴팩트 HUD(476×114dp) Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-03).
/// - 상단: 도트 PNG 아이콘(금화·톱니·연료) + 운행 상태 + 우상단 확장/복귀 손잡이 버튼(좌클릭 확장/복귀, 우클릭 접기).
/// - 하단 좌측: 4구역 오디오 스펙트럼 비주얼라이저 + 구역별 배율 라벨.
/// - 하단 우측: [머무름] / [외부뷰] 버튼.
/// - 모든 버튼은 FocusMode=None(NOACTIVATE 유지).
/// </summary>
public partial class CompactHud : Control
{
    public event Action? HandleLeftPressed;
    public event Action? HandleRightPressed;
    public event Action? TalkPressed;
    public event Action? StayPressed;
    public event Action? ExteriorPressed;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _bgPanel;
    private VBoxContainer? _rootVBox;
    private HBoxContainer? _topRow;
    private TextureRect? _coinIcon;
    private Label? _coinsLabel;
    private TextureRect? _gearIcon;
    private Label? _gearsLabel;
    private TextureRect? _fuelIcon;
    private Label? _fuelLabel;
    private Label? _motionLabel;
    private Label? _sep1;
    private Label? _sep2;
    private Label? _sep3;
    private Button? _handleButton;
    private HBoxContainer? _bodyRow;
    private VBoxContainer? _spectrumBox;
    private Control? _spectrumCanvas;
    private HBoxContainer? _zoneLabelsRow;
    private readonly Label?[] _zoneLabels = new Label?[4];
    private VBoxContainer? _buttonCol;
    private Button? _talkButton;
    private Button? _stayButton;
    private Button? _exteriorButton;

    private StyleBoxFlat? _miniNormalStyle;
    private StyleBoxFlat? _miniHoverStyle;
    private StyleBoxFlat? _miniHighlightStyle;
    private StyleBoxFlat? _handleStyle;
    private StyleBoxFlat? _handleHoverStyle;

    private static readonly StringName SnFontColor = new("font_color");
    private static readonly StringName SnNormal = new("normal");

    private Color _lastFuelColor = Colors.Transparent;
    private bool? _lastStayHighlighted;
    private bool? _lastExteriorHighlighted;
    private float _appliedScale = -1f;
    private float _scale = 1f;
    private float[,]? _barDisplay;
    private float[,]? _barPeak;
    private int _barsPerGroup = 5;
    private int _segmentCount = 10;

    public Rect2 StayButtonRect =>
        Visible && _stayButton is { Visible: true }
            ? _stayButton.GetGlobalRect()
            : new Rect2();

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bgPanel = GetNodeOrNull<PanelContainer>("BgPanel");
        _rootVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox");
        _topRow = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/TopRow");
        _coinIcon = GetNodeOrNull<TextureRect>("BgPanel/RootVBox/TopRow/CoinIcon");
        _coinsLabel = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/CoinsLabel");
        _sep1 = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/Sep1");
        _gearIcon = GetNodeOrNull<TextureRect>("BgPanel/RootVBox/TopRow/GearIcon");
        _gearsLabel = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/GearsLabel");
        _sep2 = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/Sep2");
        _fuelIcon = GetNodeOrNull<TextureRect>("BgPanel/RootVBox/TopRow/FuelIcon");
        _fuelLabel = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/FuelLabel");
        _sep3 = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/Sep3");
        _motionLabel = GetNodeOrNull<Label>("BgPanel/RootVBox/TopRow/MotionLabel");
        _handleButton = GetNodeOrNull<Button>("BgPanel/RootVBox/TopRow/HandleButton");
        _bodyRow = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/BodyRow");
        _spectrumBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodyRow/SpectrumBox");
        _spectrumCanvas = GetNodeOrNull<Control>("BgPanel/RootVBox/BodyRow/SpectrumBox/SpectrumCanvas");
        _zoneLabelsRow = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/BodyRow/SpectrumBox/ZoneLabelsRow");
        for (int i = 0; i < 4; i++)
            _zoneLabels[i] = GetNodeOrNull<Label>($"BgPanel/RootVBox/BodyRow/SpectrumBox/ZoneLabelsRow/Zone{i}");
        _buttonCol = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodyRow/ButtonCol");
        _talkButton = GetNodeOrNull<Button>("BgPanel/RootVBox/BodyRow/ButtonCol/TalkButton");
        _stayButton = GetNodeOrNull<Button>("BgPanel/RootVBox/BodyRow/ButtonCol/StayButton");
        _exteriorButton = GetNodeOrNull<Button>("BgPanel/RootVBox/BodyRow/ButtonCol/ExteriorButton");

        if (_coinIcon is not null) _coinIcon.Texture = ArtAssets.LoadIcon("coin");
        if (_gearIcon is not null) _gearIcon.Texture = ArtAssets.LoadIcon("gear");
        if (_fuelIcon is not null) _fuelIcon.Texture = ArtAssets.LoadIcon("fuel");

        if (_bgPanel is not null)
            _bgPanel.GuiInput += OnBgGuiInput;
        if (_spectrumCanvas is not null)
            _spectrumCanvas.Draw += OnSpectrumDraw;

        if (_handleButton is not null)
        {
            _handleButton.FocusMode = FocusModeEnum.None;
            _handleButton.Pressed += OnHandlePressed;
            _handleButton.GuiInput += OnHandleGuiInput;
        }
        if (_talkButton is not null)
        {
            _talkButton.FocusMode = FocusModeEnum.None;
            _talkButton.Pressed += OnTalkPressed;
            _talkButton.GuiInput += OnPassthroughGuiInput;
        }
        if (_stayButton is not null)
        {
            _stayButton.FocusMode = FocusModeEnum.None;
            _stayButton.Pressed += OnStayPressed;
            _stayButton.GuiInput += OnPassthroughGuiInput;
        }
        if (_exteriorButton is not null)
        {
            _exteriorButton.Visible = false;
            _exteriorButton.FocusMode = FocusModeEnum.None;
            _exteriorButton.Pressed += OnExteriorPressed;
            _exteriorButton.GuiInput += OnPassthroughGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_coinIcon is not null) _coinIcon.Texture = null;
        if (_gearIcon is not null) _gearIcon.Texture = null;
        if (_fuelIcon is not null) _fuelIcon.Texture = null;
        if (_bgPanel is not null) _bgPanel.GuiInput -= OnBgGuiInput;
        if (_spectrumCanvas is not null) _spectrumCanvas.Draw -= OnSpectrumDraw;
        if (_handleButton is not null)
        {
            _handleButton.Pressed -= OnHandlePressed;
            _handleButton.GuiInput -= OnHandleGuiInput;
        }
        if (_talkButton is not null)
        {
            _talkButton.Pressed -= OnTalkPressed;
            _talkButton.GuiInput -= OnPassthroughGuiInput;
        }
        if (_stayButton is not null)
        {
            _stayButton.Pressed -= OnStayPressed;
            _stayButton.GuiInput -= OnPassthroughGuiInput;
        }
        if (_exteriorButton is not null)
        {
            _exteriorButton.Pressed -= OnExteriorPressed;
            _exteriorButton.GuiInput -= OnPassthroughGuiInput;
        }
        _miniNormalStyle?.Dispose(); _miniNormalStyle = null;
        _miniHoverStyle?.Dispose(); _miniHoverStyle = null;
        _miniHighlightStyle?.Dispose(); _miniHighlightStyle = null;
        _handleStyle?.Dispose(); _handleStyle = null;
        _handleHoverStyle?.Dispose(); _handleHoverStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;
        _scale = scale;

        int borderW = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int thinW = Math.Max(1, Mathf.RoundToInt(1f * scale));
        int fs = UiStyle.FontPx(10f, scale, 8);

        if (_bgPanel is not null)
        {
            _bgPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.10f, 0.09f, 0.14f, 0.94f),
                BorderColor = UiStyle.Brass,
                BorderWidthLeft = borderW,
                BorderWidthRight = borderW,
                BorderWidthTop = borderW,
                BorderWidthBottom = borderW,
                ContentMarginLeft = 9f * scale,
                ContentMarginRight = 6f * scale,
                ContentMarginTop = 5f * scale,
                ContentMarginBottom = 6f * scale,
            });
        }

        _rootVBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        _topRow?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        _bodyRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _spectrumBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(3f * scale)));
        _zoneLabelsRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _buttonCol?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(2f * scale)));

        Vector2 iconSize = new(Math.Max(12f, 14f * scale), Math.Max(12f, 14f * scale));
        foreach (var ic in new[] { _coinIcon, _gearIcon, _fuelIcon })
        {
            if (ic is not null) ic.CustomMinimumSize = iconSize;
        }

        Color topColor = new(0.95f, 0.90f, 0.76f);
        Color sepColor = new(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.55f);
        void StyleLbl(Label? l, Color c)
        {
            if (l is null) return;
            l.AddThemeFontSizeOverride("font_size", fs);
            l.AddThemeColorOverride("font_color", c);
        }

        StyleLbl(_coinsLabel, UiStyle.BrassBright);
        StyleLbl(_gearsLabel, UiStyle.ZoneAccent(ZoneType.Workshop));
        StyleLbl(_fuelLabel, UiStyle.ZoneAccent(ZoneType.Fuel));
        StyleLbl(_motionLabel, topColor);
        StyleLbl(_sep1, sepColor);
        StyleLbl(_sep2, sepColor);
        StyleLbl(_sep3, sepColor);

        for (int i = 0; i < 4; i++)
            StyleLbl(_zoneLabels[i], Colors.White);

        _handleStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.Brass,
            ContentMarginLeft = 6f * scale,
            ContentMarginRight = 6f * scale,
            ContentMarginTop = 0f,
            ContentMarginBottom = 0f,
        };
        _handleHoverStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.BrassBright,
            ContentMarginLeft = 6f * scale,
            ContentMarginRight = 6f * scale,
            ContentMarginTop = 0f,
            ContentMarginBottom = 0f,
        };
        if (_handleButton is not null)
        {
            float handleH = Mathf.Round(22f * scale);
            float handleW = Mathf.Round(42f * scale);
            _handleButton.CustomMinimumSize = new Vector2(handleW, handleH);
            _handleButton.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _handleButton.AddThemeColorOverride("font_color", new Color(0.10f, 0.09f, 0.14f));
            _handleButton.AddThemeColorOverride("font_hover_color", new Color(0.06f, 0.05f, 0.09f));
            _handleButton.AddThemeStyleboxOverride("normal", _handleStyle);
            _handleButton.AddThemeStyleboxOverride("hover", _handleHoverStyle);
            _handleButton.AddThemeStyleboxOverride("pressed", _handleHoverStyle);
        }

        _miniNormalStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.15f, 0.21f, 0.92f),
            BorderColor = new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.55f),
            BorderWidthLeft = thinW,
            BorderWidthRight = thinW,
            BorderWidthTop = thinW,
            BorderWidthBottom = thinW,
            ContentMarginLeft = 3f * scale,
            ContentMarginRight = 3f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };
        _miniHoverStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.24f, 0.21f, 0.30f, 0.96f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = thinW,
            BorderWidthRight = thinW,
            BorderWidthTop = thinW,
            BorderWidthBottom = thinW,
            ContentMarginLeft = 3f * scale,
            ContentMarginRight = 3f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };
        _miniHighlightStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.36f, 0.27f, 0.14f, 0.95f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = thinW,
            BorderWidthRight = thinW,
            BorderWidthTop = thinW,
            BorderWidthBottom = thinW,
            ContentMarginLeft = 3f * scale,
            ContentMarginRight = 3f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };

        Vector2 btnMin = new(Mathf.Round(62f * scale), Mathf.Round(20f * scale));
        foreach (var btn in new[] { _talkButton, _stayButton, _exteriorButton })
        {
            if (btn is null) continue;
            btn.CustomMinimumSize = btnMin;
            btn.AddThemeFontSizeOverride("font_size", fs);
            btn.AddThemeStyleboxOverride("normal", _miniNormalStyle);
            btn.AddThemeStyleboxOverride("hover", _miniHoverStyle);
            btn.AddThemeStyleboxOverride("pressed", _miniHighlightStyle);
            btn.AddThemeColorOverride(SnFontColor, Colors.White);
        }
    }

    public void UpdateState(
        Rect2 hudRect,
        float scale,
        TrainSimulation sim,
        BuffSet buffs,
        float[,] barDisplay,
        float[,] barPeak,
        int barsPerGroup,
        int segmentCount,
        double now,
        string motionText,
        bool isDocked,
        string stayLabel,
        bool stayHighlighted,
        bool isExteriorView,
        bool canTalk)
    {
        ApplyScale(scale);
        _barDisplay = barDisplay;
        _barPeak = barPeak;
        _barsPerGroup = barsPerGroup;
        _segmentCount = segmentCount;

        Position = hudRect.Position;
        Size = hudRect.Size;
        if (_bgPanel is not null)
        {
            _bgPanel.Position = Vector2.Zero;
            _bgPanel.Size = hudRect.Size;
        }

        if (_coinsLabel is not null) _coinsLabel.Text = $"{sim.Coins:N0}G";
        if (_gearsLabel is not null) _gearsLabel.Text = $"{sim.Gears:N0}";
        if (_fuelLabel is not null)
        {
            _fuelLabel.Text = $"{sim.TankRatio * 100:0}%";
            Color fuelCol = sim.MotionState == TrainMotionState.StalledOutOfFuel
                ? new Color(1f, 0.42f, 0.36f)
                : (sim.TankRatio < 0.20 ? UiStyle.AlertAmber : UiStyle.ZoneAccent(ZoneType.Fuel));
            if (fuelCol != _lastFuelColor)
            {
                _lastFuelColor = fuelCol;
                _fuelLabel.AddThemeColorOverride(SnFontColor, fuelCol);
            }
        }
        if (_motionLabel is not null) _motionLabel.Text = motionText;
        if (_handleButton is not null) _handleButton.Text = "패널";

        for (int g = 0; g < 4; g++)
        {
            if (_zoneLabels[g] is { } lbl)
            {
                var group = (KeyGroup)(g + 1);
                var look = TrainSkin.Active[g];
                lbl.Text = $"{look.ShortName} ×{buffs[group].Multiplier(now):0.00}";
            }
        }

        if (_talkButton is not null)
            _talkButton.Disabled = !canTalk;
        ApplyButtonVisual(_stayButton, stayLabel, stayHighlighted, ref _lastStayHighlighted);
        ApplyButtonVisual(_exteriorButton, isExteriorView ? "일반뷰" : "외부뷰", isExteriorView, ref _lastExteriorHighlighted);

        _spectrumCanvas?.QueueRedraw();
    }

    private void ApplyButtonVisual(Button? btn, string text, bool highlighted, ref bool? lastState)
    {
        if (btn is null) return;
        btn.Text = text;
        if (lastState == highlighted) return;
        lastState = highlighted;
        var normal = highlighted ? _miniHighlightStyle : _miniNormalStyle;
        if (normal is not null) btn.AddThemeStyleboxOverride(SnNormal, normal);
        btn.AddThemeColorOverride(SnFontColor, highlighted ? new Color(1f, 0.95f, 0.80f) : Colors.White);
    }

    private void OnSpectrumDraw()
    {
        if (_spectrumCanvas is null || _barDisplay is null || _barPeak is null) return;
        Vector2 size = _spectrumCanvas.Size;
        if (size.X <= 4f || size.Y <= 4f) return;

        float groupGap = 8f * _scale;
        float colW = (size.X - groupGap * 3f) / 4f;
        float barGap = MathF.Max(1f, 2f * _scale);
        float segGap = MathF.Max(1f, 1.5f * _scale);
        int segs = Math.Max(1, _segmentCount);
        float segH = (size.Y - segGap * (segs - 1)) / segs;

        for (int g = 0; g < 4; g++)
        {
            var look = TrainSkin.Active[g];
            float colX = g * (colW + groupGap);
            float barW = (colW - barGap * (_barsPerGroup - 1)) / _barsPerGroup;
            Color baseCol = look.Accent;
            Color brightCol = baseCol.Lightened(0.45f);
            Color dimCol = new(baseCol.R, baseCol.G, baseCol.B, 0.12f);
            Color peakCol = new(1f, 0.96f, 0.85f, 0.95f);

            for (int b = 0; b < _barsPerGroup; b++)
            {
                float val = _barDisplay[g, b];
                float peak = _barPeak[g, b];
                int litSegs = val > 0.005f ? Mathf.Clamp(Mathf.CeilToInt(val * segs), 1, segs) : 0;
                int peakSeg = peak > 0.01f ? Mathf.Clamp(Mathf.CeilToInt(peak * segs) - 1, 0, segs - 1) : -1;
                float bx = colX + b * (barW + barGap);

                for (int s = 0; s < segs; s++)
                {
                    float sy = size.Y - (s + 1) * segH - s * segGap;
                    var segRect = new Rect2(bx, sy, barW, segH);
                    if (s < litSegs)
                    {
                        float t = segs > 1 ? (float)s / (segs - 1) : 1f;
                        _spectrumCanvas.DrawRect(segRect, baseCol.Lerp(brightCol, t * 0.75f));
                    }
                    else
                    {
                        _spectrumCanvas.DrawRect(segRect, dimCol);
                    }
                }

                if (peakSeg >= 0)
                {
                    float py = size.Y - (peakSeg + 1) * segH - peakSeg * segGap;
                    _spectrumCanvas.DrawRect(new Rect2(bx, py, barW, MathF.Max(1.5f, segH * 0.55f)), peakCol);
                }
            }
        }
    }

    private void OnHandlePressed() => HandleLeftPressed?.Invoke();
    private void OnTalkPressed() => TalkPressed?.Invoke();

    private bool _talkPromptShown;

    /// <summary>선택지 대화 대기 알림 점(COMPANION_V2_TECH 5.4절). 컬러 이모지 대신 글꼴 점과 황동색 글자로 표시한다.</summary>
    public void SetTalkPrompt(bool pending)
    {
        if (_talkButton is null || pending == _talkPromptShown) return;
        _talkPromptShown = pending;
        _talkButton.Text = pending ? "대화 ●" : "대화";
        if (pending)
            _talkButton.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        else
            _talkButton.RemoveThemeColorOverride("font_color");
        _talkButton.TooltipText = pending ? "태엽 소녀가 할 말이 있는 것 같습니다." : "";
    }
    private void OnStayPressed() => StayPressed?.Invoke();
    private void OnExteriorPressed() => ExteriorPressed?.Invoke();

    private void OnHandleGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                AcceptEvent();
                HandleRightPressed?.Invoke();
            }
            else if (mb.ButtonIndex == MouseButton.Middle)
            {
                AcceptEvent();
                MiddleClickRequested?.Invoke();
            }
        }
    }

    private void OnBgGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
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

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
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
}
