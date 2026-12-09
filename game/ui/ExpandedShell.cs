using System;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 확장 5탭 공통 크롬(헤더 5탭 + 중앙 자원/토스트 요약 + 우측 3버튼 + 지속 오류 스트립) Control 장면(UI-08).
/// 본문 영역은 투명(MouseFilter=Ignore)으로 유지해 2D InteriorView와 각 탭 Control 장면이 자연스럽게 올라온다.
/// </summary>
public partial class ExpandedShell : Control
{
    public event Action<int>? TabSelected; // 0:Interior, 1:Journal, 2:Crew, 3:Resource, 4:Codex
    public event Action? TalkPressed;
    public event Action? MemoPressed;
    public event Action? QuestPressed;
    public event Action? StayPressed;
    public event Action? ExteriorPressed;
    public event Action? CloseLeftPressed;
    public event Action? CloseRightPressed;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _framePanel;
    private PanelContainer? _headerBar;
    private HBoxContainer? _headerHBox;
    private readonly Button?[] _tabBtns = new Button?[5];
    private Label? _summaryLabel;
    private Control? _devSpacer;
    private Button? _talkBtn;
    private Button? _memoBtn;
    private Button? _questBtn;
    private bool _talkPromptPending;
    private Texture2D? _talkIcon;
    private Button? _stayBtn;
    private Button? _exteriorBtn;
    private Button? _closeBtn;
    private PanelContainer? _errorStrip;
    private Label? _errorLabel;

    private StyleBoxFlat? _frameStyle;
    private StyleBoxFlat? _headerStyle;
    private StyleBoxFlat? _tabNormalStyle;
    private StyleBoxFlat? _tabActiveStyle;
    private StyleBoxFlat? _tabHoverStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnHighlightStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private StyleBoxFlat? _closeStyle;
    private StyleBoxFlat? _closeHoverStyle;
    private StyleBoxFlat? _errorStyle;

    private float _appliedScale = -1f;

    public Rect2 StayButtonRect =>
        Visible && _stayBtn is { Visible: true }
            ? _stayBtn.GetGlobalRect()
            : new Rect2();

    public Rect2 DevSpacerRect =>
        Visible && _devSpacer is { Visible: true }
            ? _devSpacer.GetGlobalRect()
            : new Rect2();

    public bool HeaderToastDrawn { get; private set; }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _framePanel = GetNodeOrNull<PanelContainer>("FramePanel");
        _headerBar = GetNodeOrNull<PanelContainer>("HeaderBar");
        _headerHBox = GetNodeOrNull<HBoxContainer>("HeaderBar/HeaderHBox");
        _tabBtns[0] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabInterior");
        _tabBtns[1] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabJournal");
        _tabBtns[2] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabCrew");
        _tabBtns[3] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabResource");
        _tabBtns[4] = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TabCodex");
        _summaryLabel = GetNodeOrNull<Label>("HeaderBar/HeaderHBox/SummaryLabel");
        _devSpacer = GetNodeOrNull<Control>("HeaderBar/HeaderHBox/DevSpacer");
        _talkBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/TalkButton");
        _memoBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/MemoButton");
        _questBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/QuestButton");
        _talkIcon = ArtAssets.LoadIcon("art_girl_clockwork");
        _stayBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/StayButton");
        _exteriorBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/ExteriorButton");
        _closeBtn = GetNodeOrNull<Button>("HeaderBar/HeaderHBox/CloseButton");
        _errorStrip = GetNodeOrNull<PanelContainer>("ErrorStrip");
        _errorLabel = GetNodeOrNull<Label>("ErrorStrip/ErrorLabel");

        if (_headerBar is not null)
            _headerBar.GuiInput += OnPassthroughGuiInput;

        for (int i = 0; i < 5; i++)
        {
            int idx = i;
            if (_tabBtns[i] is { } btn)
            {
                btn.FocusMode = FocusModeEnum.None;
                btn.Pressed += () => TabSelected?.Invoke(idx);
                btn.GuiInput += OnPassthroughGuiInput;
            }
        }

        if (_talkBtn is not null)
        {
            _talkBtn.FocusMode = FocusModeEnum.None;
            _talkBtn.Pressed += OnTalkPressed;
            _talkBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_memoBtn is not null)
        {
            _memoBtn.FocusMode = FocusModeEnum.None;
            _memoBtn.Pressed += OnMemoPressed;
            _memoBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_questBtn is not null)
        {
            _questBtn.FocusMode = FocusModeEnum.None;
            _questBtn.Pressed += OnQuestPressed;
            _questBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_stayBtn is not null)
        {
            _stayBtn.FocusMode = FocusModeEnum.None;
            _stayBtn.Pressed += OnStayPressed;
            _stayBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_exteriorBtn is not null)
        {
            _exteriorBtn.FocusMode = FocusModeEnum.None;
            _exteriorBtn.Pressed += OnExteriorPressed;
            _exteriorBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_closeBtn is not null)
        {
            _closeBtn.FocusMode = FocusModeEnum.None;
            _closeBtn.Pressed += OnClosePressed;
            _closeBtn.GuiInput += OnCloseGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_headerBar is not null) _headerBar.GuiInput -= OnPassthroughGuiInput;
        if (_talkBtn is not null) { _talkBtn.Pressed -= OnTalkPressed; _talkBtn.GuiInput -= OnPassthroughGuiInput; _talkBtn.Icon = null; }
        if (_memoBtn is not null) { _memoBtn.Pressed -= OnMemoPressed; _memoBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_questBtn is not null) { _questBtn.Pressed -= OnQuestPressed; _questBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_stayBtn is not null) { _stayBtn.Pressed -= OnStayPressed; _stayBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_exteriorBtn is not null) { _exteriorBtn.Pressed -= OnExteriorPressed; _exteriorBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_closeBtn is not null) { _closeBtn.Pressed -= OnClosePressed; _closeBtn.GuiInput -= OnCloseGuiInput; }

        _frameStyle?.Dispose(); _frameStyle = null;
        _headerStyle?.Dispose(); _headerStyle = null;
        _tabNormalStyle?.Dispose(); _tabNormalStyle = null;
        _tabActiveStyle?.Dispose(); _tabActiveStyle = null;
        _tabHoverStyle?.Dispose(); _tabHoverStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnHighlightStyle?.Dispose(); _btnHighlightStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
        _closeStyle?.Dispose(); _closeStyle = null;
        _closeHoverStyle?.Dispose(); _closeHoverStyle = null;
        _errorStyle?.Dispose(); _errorStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int b2 = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int b1 = Math.Max(1, Mathf.RoundToInt(1.3f * scale));
        int tabFs = UiStyle.FontPx(10.5f, scale, 8);
        int btnFs = UiStyle.FontPx(10f, scale, 8);

        _frameStyle?.Dispose();
        _frameStyle = new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0f), // 본문 2D InteriorView가 비치도록 투명(외곽 황동 테두리만)
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = b2,
            BorderWidthRight = b2,
            BorderWidthTop = b2,
            BorderWidthBottom = b2,
        };
        _framePanel?.AddThemeStyleboxOverride("panel", _frameStyle);

        _headerStyle?.Dispose();
        _headerStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.96f),
            BorderColor = UiStyle.BrassDim,
            BorderWidthBottom = b1,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 6f * scale,
            ContentMarginBottom = 6f * scale,
        };
        _headerBar?.AddThemeStyleboxOverride("panel", _headerStyle);
        _headerHBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));

        StyleBoxFlat MakeBox(Color bg, Color border, int bw) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 6f * scale,
            ContentMarginRight = 6f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };

        _tabNormalStyle?.Dispose();
        _tabNormalStyle = MakeBox(new Color(0.14f, 0.13f, 0.19f, 0.88f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.45f), b1);
        _tabActiveStyle?.Dispose();
        _tabActiveStyle = MakeBox(new Color(0.32f, 0.24f, 0.14f, 0.96f), UiStyle.Brass, b1);
        _tabHoverStyle?.Dispose();
        _tabHoverStyle = MakeBox(new Color(0.24f, 0.20f, 0.28f, 0.94f), UiStyle.BrassBright, b1);

        _btnNormalStyle?.Dispose();
        _btnNormalStyle = MakeBox(new Color(0.16f, 0.15f, 0.22f, 0.92f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.55f), b1);
        _btnHighlightStyle?.Dispose();
        _btnHighlightStyle = MakeBox(new Color(0.36f, 0.27f, 0.14f, 0.96f), UiStyle.Brass, b1);
        _btnHoverStyle?.Dispose();
        _btnHoverStyle = MakeBox(new Color(0.26f, 0.22f, 0.30f, 0.96f), UiStyle.BrassBright, b1);

        _closeStyle?.Dispose();
        _closeStyle = MakeBox(UiStyle.Brass, UiStyle.Brass, 0);
        _closeHoverStyle?.Dispose();
        _closeHoverStyle = MakeBox(UiStyle.BrassBright, UiStyle.BrassBright, 0);

        float hdrH = Mathf.Round(26f * scale);
        for (int i = 0; i < 5; i++)
        {
            if (_tabBtns[i] is { } btn)
            {
                btn.CustomMinimumSize = new Vector2(Mathf.Round(54f * scale), hdrH);
                btn.AddThemeFontSizeOverride("font_size", tabFs);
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

        if (_talkBtn is not null)
        {
            _talkBtn.CustomMinimumSize = new Vector2(Mathf.Round(52f * scale), hdrH);
            _talkBtn.AddThemeFontSizeOverride("font_size", btnFs);
            _talkBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _talkBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            _talkBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _talkBtn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        if (_memoBtn is not null)
        {
            _memoBtn.CustomMinimumSize = new Vector2(Mathf.Round(44f * scale), hdrH);
            _memoBtn.AddThemeFontSizeOverride("font_size", btnFs);
            _memoBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _memoBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            _memoBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _memoBtn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        if (_questBtn is not null)
        {
            _questBtn.CustomMinimumSize = new Vector2(Mathf.Round(44f * scale), hdrH);
            _questBtn.AddThemeFontSizeOverride("font_size", btnFs);
            _questBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            _questBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _questBtn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        if (_talkBtn is not null)
            _talkBtn.AddThemeConstantOverride("icon_max_width", Mathf.RoundToInt(MathF.Max(12f, 16f * scale)));
        if (_stayBtn is not null)
        {
            _stayBtn.CustomMinimumSize = new Vector2(Mathf.Round(80f * scale), hdrH);
            _stayBtn.AddThemeFontSizeOverride("font_size", btnFs);
            _stayBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _stayBtn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        if (_exteriorBtn is not null)
        {
            _exteriorBtn.CustomMinimumSize = new Vector2(Mathf.Round(68f * scale), hdrH);
            _exteriorBtn.AddThemeFontSizeOverride("font_size", btnFs);
            _exteriorBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _exteriorBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            _exteriorBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _exteriorBtn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        if (_closeBtn is not null)
        {
            float cw = Mathf.Round(24f * scale);
            _closeBtn.CustomMinimumSize = new Vector2(cw, hdrH);
            _closeBtn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _closeBtn.AddThemeColorOverride("font_color", new Color(0.10f, 0.09f, 0.14f));
            _closeBtn.AddThemeColorOverride("font_hover_color", new Color(0.06f, 0.05f, 0.09f));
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
        float scale,
        int activeTabIndex,
        string[] tabLabels,
        bool[] tabDots,
        string summaryText,
        string? activeToastText,
        string stayLabel,
        bool stayHighlighted,
        bool canTalk,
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
        Size = expandedRect.End + new Vector2(20f * scale, 20f * scale);

        if (_framePanel is not null)
        {
            _framePanel.Position = expandedRect.Position;
            _framePanel.Size = expandedRect.Size;
        }
        if (_headerBar is not null)
        {
            _headerBar.Position = new Vector2(expandedRect.Position.X + 2f * scale, expandedRect.Position.Y + 2f * scale);
            _headerBar.Size = new Vector2(expandedRect.Size.X - 4f * scale, Mathf.Round(38f * scale));
        }

        for (int i = 0; i < 5; i++)
        {
            if (_tabBtns[i] is not { } btn) continue;
            bool active = i == activeTabIndex;
            string dot = (!active && i < tabDots.Length && tabDots[i]) ? " ●" : "";
            btn.Text = (i < tabLabels.Length ? tabLabels[i] : "") + dot;
            btn.AddThemeStyleboxOverride("normal", active ? _tabActiveStyle : _tabNormalStyle);
            btn.AddThemeColorOverride("font_color", active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
        }

        if (_devSpacer is not null)
            _devSpacer.Visible = devButtonInHeader;

        HeaderToastDrawn = false;
        if (_summaryLabel is not null)
        {
            bool showSummary = expandedRect.Size.X >= 680f * scale;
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

        if (_talkBtn is not null)
        {
            bool narrow = expandedRect.Size.X < 640f * scale;
            // 5.4절: 좁은 헤더에서도 컬러 이모지 대신 도트 아이콘, 선택지 대화 대기 시 알림 점(●)
            _talkBtn.Icon = narrow ? _talkIcon : null;
            _talkBtn.Text = narrow ? (_talkPromptPending ? "●" : "") : (_talkPromptPending ? "대화 ●" : "대화");
            if (_talkPromptPending)
                _talkBtn.AddThemeColorOverride("font_color", UiStyle.BrassBright);
            else
                _talkBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _talkBtn.CustomMinimumSize = new Vector2(Mathf.Round((narrow ? 28f : 52f) * scale), Mathf.Round(26f * scale));
            _talkBtn.Disabled = !canTalk;
        }

        if (_stayBtn is not null)
        {
            _stayBtn.Text = stayLabel;
            _stayBtn.AddThemeStyleboxOverride("normal", stayHighlighted ? _btnHighlightStyle : _btnNormalStyle);
            _stayBtn.AddThemeColorOverride("font_color", stayHighlighted ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);
        }

        if (_errorStrip is not null && _errorLabel is not null)
        {
            bool hasErr = !string.IsNullOrEmpty(persistentErrorText);
            _errorStrip.Visible = hasErr;
            if (hasErr)
            {
                _errorStrip.Position = new Vector2(expandedRect.Position.X + 6f * scale, expandedRect.Position.Y + 42f * scale);
                _errorStrip.Size = new Vector2(expandedRect.Size.X - 12f * scale, 21f * scale);
                _errorLabel.Text = persistentErrorText!;
                _errorLabel.AddThemeColorOverride("font_color", persistentErrorColor);
                if (_errorStyle is not null)
                    _errorStyle.BorderColor = new Color(persistentErrorColor.R, persistentErrorColor.G, persistentErrorColor.B, 0.55f);
            }
        }
    }

    private void OnTalkPressed() => TalkPressed?.Invoke();
    private void OnMemoPressed() => MemoPressed?.Invoke();
    private void OnQuestPressed() => QuestPressed?.Invoke();

    /// <summary>[의뢰] 헤더 버튼(메모 왼쪽). 해금 전에는 숨긴다. 알림이 있으면 "의뢰 (N)"을 밝게 표시한다.</summary>
    public void SetQuestState(bool available, int alertCount)
    {
        if (_questBtn is null) return;
        _questBtn.Visible = available;
        if (!available) return;
        string text = alertCount > 0 ? $"의뢰 ({alertCount})" : "의뢰";
        if (_questBtn.Text != text) _questBtn.Text = text;
        _questBtn.AddThemeColorOverride("font_color", alertCount > 0 ? UiStyle.BrassBright : UiStyle.TextPrimary);
    }

    /// <summary>선택지 대화 대기 알림 점(COMPANION_V2_TECH 5.4절). 다음 UpdateState에서 [대화] 버튼에 반영한다.</summary>
    public void SetTalkPrompt(bool pending) => _talkPromptPending = pending;
    private void OnStayPressed() => StayPressed?.Invoke();
    private void OnExteriorPressed() => ExteriorPressed?.Invoke();
    private void OnClosePressed() => CloseLeftPressed?.Invoke();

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
