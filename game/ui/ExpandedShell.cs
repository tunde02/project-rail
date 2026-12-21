using System;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 통합 중앙 팝업(개편 1안: 4탭 슬림 허브 [열차 | 자원 | 승무원 | 기록] + [✕]) 공통 크롬 Control 장면(UI-08).
/// - 중복 글로벌 액션(대화·의뢰·메모·머무르기·외부 뷰)은 하단 메인 바 전용으로 분리.
/// - [기록] 탭 활성 시 하위 칩 바([일지 | 도감 | 스탬프])를 표시한다.
/// - 바깥 클릭 수신용 투명 Backdrop + 실제 보이는 게임 영역만 덮는 DimRect를 포함한다.
/// </summary>
public partial class ExpandedShell : Control
{
    public event Action<int>? TabSelected; // 0:열차(Interior), 1:자원(Resource), 2:승무원(Crew), 3:기록(Journal/Codex/Stamp)
    public event Action<int>? RecordSubTabSelected; // 0:일지, 1:도감, 2:스탬프
    public event Action? CloseLeftPressed;
    public event Action? CloseRightPressed;
    public event Action? BackdropClicked;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private ColorRect? _backdrop;
    private ColorRect? _dimRect;
    private PanelContainer? _framePanel;
    private PanelContainer? _headerBar;
    private HBoxContainer? _headerHBox;
    private readonly Button?[] _tabBtns = new Button?[4];
    private readonly Action[] _tabHandlers = new Action[4];
    private Label? _summaryLabel;
    private Control? _devSpacer;
    private Button? _closeBtn;
    private PanelContainer? _subTabBar;
    private HBoxContainer? _subTabHBox;
    private readonly Button?[] _subBtns = new Button?[3];
    private readonly Action[] _subHandlers = new Action[3];
    private PanelContainer? _errorStrip;
    private Label? _errorLabel;

    private StyleBoxFlat? _frameStyle;
    private StyleBoxFlat? _headerStyle;
    private StyleBoxFlat? _subBarStyle;
    private StyleBoxFlat? _tabNormalStyle;
    private StyleBoxFlat? _tabActiveStyle;
    private StyleBoxFlat? _tabHoverStyle;
    private StyleBoxFlat? _closeStyle;
    private StyleBoxFlat? _closeHoverStyle;
    private StyleBoxFlat? _errorStyle;

    private float _appliedScale = -1f;

    public Rect2 DevSpacerRect =>
        Visible && _devSpacer is { Visible: true }
            ? _devSpacer.GetGlobalRect()
            : new Rect2();

    public bool HeaderToastDrawn { get; private set; }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _backdrop = GetNodeOrNull<ColorRect>("Backdrop");
        _dimRect = GetNodeOrNull<ColorRect>("DimRect");
        _framePanel = GetNodeOrNull<PanelContainer>("FramePanel");
        _headerBar = GetNodeOrNull<PanelContainer>("HeaderBar");
        _headerHBox = GetNodeOrNull<HBoxContainer>("HeaderBar/HeaderHBox");
        _tabBtns[0] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabTrain");
        _tabBtns[1] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabResource");
        _tabBtns[2] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabCrew");
        _tabBtns[3] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabRecords");
        _summaryLabel = GetNodeOrNull<Label>("HeaderBar/HeaderHBox/SummaryLabel");
        _devSpacer = GetNodeOrNull<Control>("HeaderBar/HeaderHBox/DevSpacer");
        _closeBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/CloseButton");
        _subTabBar = GetNodeOrNull<PanelContainer>("SubTabBar");
        _subTabHBox = GetNodeOrNull<HBoxContainer>("SubTabBar/SubTabHBox");
        _subBtns[0] = GetNodeOrNull<Button>("SubTabBar/SubTabHBox/SubJournal");
        _subBtns[1] = GetNodeOrNull<Button>("SubTabBar/SubTabHBox/SubCodex");
        _subBtns[2] = GetNodeOrNull<Button>("SubTabBar/SubTabHBox/SubStamp");
        _errorStrip = GetNodeOrNull<PanelContainer>("ErrorStrip");
        _errorLabel = GetNodeOrNull<Label>("ErrorStrip/ErrorLabel");

        if (_backdrop is not null) _backdrop.GuiInput += OnBackdropGuiInput;
        if (_headerBar is not null) _headerBar.GuiInput += OnPassthroughGuiInput;
        if (_subTabBar is not null) _subTabBar.GuiInput += OnPassthroughGuiInput;

        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            if (_tabBtns[i] is { } btn)
            {
                btn.FocusMode = FocusModeEnum.None;
                btn.MouseDefaultCursorShape = CursorShape.PointingHand;
                Action h = () => TabSelected?.Invoke(idx);
                _tabHandlers[i] = h;
                btn.Pressed += h;
                btn.GuiInput += OnPassthroughGuiInput;
            }
        }

        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            if (_subBtns[i] is { } btn)
            {
                btn.FocusMode = FocusModeEnum.None;
                btn.MouseDefaultCursorShape = CursorShape.PointingHand;
                Action h = () => RecordSubTabSelected?.Invoke(idx);
                _subHandlers[i] = h;
                btn.Pressed += h;
                btn.GuiInput += OnPassthroughGuiInput;
            }
        }

        if (_closeBtn is not null)
        {
            _closeBtn.FocusMode = FocusModeEnum.None;
            _closeBtn.MouseDefaultCursorShape = CursorShape.PointingHand;
            _closeBtn.Pressed += OnClosePressed;
            _closeBtn.GuiInput += OnCloseGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_backdrop is not null) _backdrop.GuiInput -= OnBackdropGuiInput;
        if (_headerBar is not null) _headerBar.GuiInput -= OnPassthroughGuiInput;
        if (_subTabBar is not null) _subTabBar.GuiInput -= OnPassthroughGuiInput;
        for (int i = 0; i < 4; i++)
        {
            if (_tabBtns[i] is { } btn)
            {
                if (_tabHandlers[i] is not null) btn.Pressed -= _tabHandlers[i];
                btn.GuiInput -= OnPassthroughGuiInput;
            }
        }
        for (int i = 0; i < 3; i++)
        {
            if (_subBtns[i] is { } btn)
            {
                if (_subHandlers[i] is not null) btn.Pressed -= _subHandlers[i];
                btn.GuiInput -= OnPassthroughGuiInput;
            }
        }
        if (_closeBtn is not null) { _closeBtn.Pressed -= OnClosePressed; _closeBtn.GuiInput -= OnCloseGuiInput; }

        _frameStyle?.Dispose(); _frameStyle = null;
        _headerStyle?.Dispose(); _headerStyle = null;
        _subBarStyle?.Dispose(); _subBarStyle = null;
        _tabNormalStyle?.Dispose(); _tabNormalStyle = null;
        _tabActiveStyle?.Dispose(); _tabActiveStyle = null;
        _tabHoverStyle?.Dispose(); _tabHoverStyle = null;
        _closeStyle?.Dispose(); _closeStyle = null;
        _closeHoverStyle?.Dispose(); _closeHoverStyle = null;
        _errorStyle?.Dispose(); _errorStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int b2 = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int b1 = Math.Max(1, Mathf.RoundToInt(1.2f * scale));
        int tabFs = UiStyle.FontPx(10.5f, scale, 8);
        int subFs = UiStyle.FontPx(9.5f, scale, 8);
        int btnFs = UiStyle.FontPx(10f, scale, 8);

        _frameStyle?.Dispose();
        _frameStyle = new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0f), // 본문 2D InteriorView가 비치도록 투명(배경은 Main.Draw/각 탭 BgPanel이 담당)
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = b2,
            BorderWidthRight = b2,
            BorderWidthTop = b2,
            BorderWidthBottom = b2,
        };
        _framePanel?.AddThemeStyleboxOverride("panel", _frameStyle);

        _headerStyle?.Dispose();
        _headerStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.98f),
            BorderColor = UiStyle.BrassDim,
            BorderWidthBottom = b1,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 6f * scale,
            ContentMarginBottom = 6f * scale,
        };
        _headerBar?.AddThemeStyleboxOverride("panel", _headerStyle);
        _headerHBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));

        _subBarStyle?.Dispose();
        _subBarStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.08f, 0.14f, 0.98f),
            BorderColor = UiStyle.BrassDim,
            BorderWidthBottom = b1,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 4f * scale,
            ContentMarginBottom = 4f * scale,
        };
        _subTabBar?.AddThemeStyleboxOverride("panel", _subBarStyle);
        _subTabHBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));

        StyleBoxFlat MakeBox(Color bg, Color border, int bw, float px = 8f, float py = 2f) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = px * scale,
            ContentMarginRight = px * scale,
            ContentMarginTop = py * scale,
            ContentMarginBottom = py * scale,
        };

        _tabNormalStyle?.Dispose();
        _tabNormalStyle = MakeBox(new Color(0.14f, 0.13f, 0.19f, 0.88f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.45f), b1);
        _tabActiveStyle?.Dispose();
        _tabActiveStyle = MakeBox(new Color(0.32f, 0.24f, 0.14f, 0.96f), UiStyle.BrassBright, b1);
        _tabHoverStyle?.Dispose();
        _tabHoverStyle = MakeBox(new Color(0.24f, 0.20f, 0.28f, 0.94f), UiStyle.BrassBright, b1);

        _closeStyle?.Dispose();
        _closeStyle = MakeBox(new Color(0.20f, 0.16f, 0.24f, 0.96f), UiStyle.Brass, b1, 7f, 2f);
        _closeHoverStyle?.Dispose();
        _closeHoverStyle = MakeBox(UiStyle.Brass, UiStyle.BrassBright, b1, 7f, 2f);

        float hdrH = Mathf.Round(26f * scale);
        for (int i = 0; i < 4; i++)
        {
            if (_tabBtns[i] is { } btn)
            {
                btn.CustomMinimumSize = new Vector2(Mathf.Round(60f * scale), hdrH);
                btn.AddThemeFontSizeOverride("font_size", tabFs);
                btn.AddThemeStyleboxOverride("hover", _tabHoverStyle);
                btn.AddThemeStyleboxOverride("pressed", _tabActiveStyle);
            }
        }

        float subH = Mathf.Round(22f * scale);
        for (int i = 0; i < 3; i++)
        {
            if (_subBtns[i] is { } btn)
            {
                btn.CustomMinimumSize = new Vector2(Mathf.Round(56f * scale), subH);
                btn.AddThemeFontSizeOverride("font_size", subFs);
                btn.AddThemeStyleboxOverride("hover", _tabHoverStyle);
                btn.AddThemeStyleboxOverride("pressed", _tabActiveStyle);
            }
        }

        if (_summaryLabel is not null)
        {
            _summaryLabel.AddThemeFontSizeOverride("font_size", btnFs);
            _summaryLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.86f, 0.75f));
        }
        if (_devSpacer is not null)
            _devSpacer.CustomMinimumSize = new Vector2(Mathf.Round(70f * scale), 1f);

        if (_closeBtn is not null)
        {
            _closeBtn.CustomMinimumSize = new Vector2(Mathf.Round(26f * scale), hdrH);
            _closeBtn.AddThemeFontSizeOverride("font_size", tabFs);
            _closeBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _closeBtn.AddThemeColorOverride("font_hover_color", new Color(0.08f, 0.07f, 0.12f));
            _closeBtn.AddThemeStyleboxOverride("normal", _closeStyle);
            _closeBtn.AddThemeStyleboxOverride("hover", _closeHoverStyle);
            _closeBtn.AddThemeStyleboxOverride("pressed", _closeHoverStyle);
        }

        _errorStyle?.Dispose();
        _errorStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.18f, 0.08f, 0.08f, 0.92f),
            BorderColor = new Color(1f, 0.55f, 0.32f, 0.55f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 8f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        _errorStrip?.AddThemeStyleboxOverride("panel", _errorStyle);
        _errorLabel?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, scale, 8));
    }

    public void UpdateState(
        Rect2 expandedRect,
        Vector2 overlayPos,
        Vector2 overlaySize,
        float visibleWorldHeight,
        float scale,
        int activeTabIndex,
        int activeRecordSubIndex,
        string[] tabLabels,
        bool[] tabDots,
        string[] subLabels,
        bool[] subDots,
        string summaryText,
        string? activeToastText,
        bool devButtonInHeader,
        string? persistentErrorText,
        Color persistentErrorColor)
    {
        if (expandedRect.Size.X <= 1f)
        {
            Visible = false;
            HeaderToastDrawn = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = overlaySize;

        if (_backdrop is not null)
        {
            _backdrop.Position = overlayPos;
            _backdrop.Size = overlaySize;
        }
        if (_dimRect is not null)
        {
            float clampedH = Mathf.Clamp(visibleWorldHeight, 0f, overlaySize.Y);
            _dimRect.Position = new Vector2(overlayPos.X, overlayPos.Y + (overlaySize.Y - clampedH));
            _dimRect.Size = new Vector2(overlaySize.X, clampedH);
            _dimRect.Visible = clampedH > 1f;
        }

        if (_framePanel is not null)
        {
            _framePanel.Position = expandedRect.Position;
            _framePanel.Size = expandedRect.Size;
        }
        float hdrBarH = Mathf.Round(38f * scale);
        if (_headerBar is not null)
        {
            _headerBar.Position = new Vector2(expandedRect.Position.X + 2f * scale, expandedRect.Position.Y + 2f * scale);
            _headerBar.Size = new Vector2(expandedRect.Size.X - 4f * scale, hdrBarH);
        }

        for (int i = 0; i < 4; i++)
        {
            if (_tabBtns[i] is { } btn)
            {
                bool active = i == activeTabIndex;
                string dot = (!active && i < tabDots.Length && tabDots[i]) ? " ●" : "";
                btn.Text = (i < tabLabels.Length ? tabLabels[i] : "") + dot;
                btn.AddThemeStyleboxOverride("normal", active ? _tabActiveStyle : _tabNormalStyle);
                btn.AddThemeColorOverride("font_color", active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
            }
        }

        bool showSubBar = activeTabIndex == 3;
        if (_subTabBar is not null)
        {
            _subTabBar.Visible = showSubBar;
            if (showSubBar)
            {
                _subTabBar.Position = new Vector2(expandedRect.Position.X + 2f * scale, expandedRect.Position.Y + 2f * scale + hdrBarH);
                _subTabBar.Size = new Vector2(expandedRect.Size.X - 4f * scale, Mathf.Round(30f * scale));
                for (int i = 0; i < 3; i++)
                {
                    if (_subBtns[i] is { } btn)
                    {
                        bool active = i == activeRecordSubIndex;
                        string dot = (!active && i < subDots.Length && subDots[i]) ? " ●" : "";
                        btn.Text = (i < subLabels.Length ? subLabels[i] : "") + dot;
                        btn.AddThemeStyleboxOverride("normal", active ? _tabActiveStyle : _tabNormalStyle);
                        btn.AddThemeColorOverride("font_color", active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
                    }
                }
            }
        }

        if (_devSpacer is not null)
            _devSpacer.Visible = devButtonInHeader;

        HeaderToastDrawn = false;
        if (_summaryLabel is not null)
        {
            bool showSummary = expandedRect.Size.X >= 560f * scale;
            _summaryLabel.Visible = showSummary;
            if (showSummary)
            {
                if (!string.IsNullOrEmpty(activeToastText))
                {
                    _summaryLabel.Text = activeToastText!;
                    _summaryLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
                    HeaderToastDrawn = true;
                }
                else
                {
                    _summaryLabel.Text = summaryText;
                    _summaryLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.86f, 0.75f));
                }
            }
        }

        if (_errorStrip is not null && _errorLabel is not null)
        {
            bool hasErr = !string.IsNullOrEmpty(persistentErrorText);
            _errorStrip.Visible = hasErr;
            if (hasErr)
            {
                float errY = expandedRect.Position.Y + 42f * scale + (showSubBar ? 30f * scale : 0f);
                _errorStrip.Position = new Vector2(expandedRect.Position.X + 6f * scale, errY);
                _errorStrip.Size = new Vector2(expandedRect.Size.X - 12f * scale, 21f * scale);
                _errorLabel.Text = persistentErrorText!;
                _errorLabel.AddThemeColorOverride("font_color", persistentErrorColor);
                if (_errorStyle is not null)
                    _errorStyle.BorderColor = new Color(persistentErrorColor.R, persistentErrorColor.G, persistentErrorColor.B, 0.55f);
            }
        }
    }

    private void OnClosePressed() => CloseLeftPressed?.Invoke();

    private void OnBackdropGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            BackdropClicked?.Invoke();
        }
    }

    private void OnCloseGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                AcceptEvent();
                CloseRightPressed?.Invoke();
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
