using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 공방 감정 조율 장치 카드 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-09b).
/// - MouseFilter=Stop으로 카드 위 클릭·휠 이벤트를 모두 소비해 뒤 2D 단면 드래그/줌을 차단한다(교차 검토 L6).
/// - 도트 아이콘(emotion_joy.png) + 진행 ProgressBar + [감정 조율 실행]/[장면 보기 ▶] 버튼.
/// - 동반자 v2 단위 ②: 「기쁨」 해금 후 [감정 조율 | 기상 조율] 탭(EmotionTunerCard.Weather.cs).
/// </summary>
public partial class EmotionTunerCard : Control
{
    public event Action? TuneRequested;
    public event Action? ViewSceneRequested;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _cardPanel;
    private VBoxContainer? _vbox;
    private HBoxContainer? _headerRow;
    private TextureRect? _emotionIcon;
    private Label? _titleLabel;
    private VBoxContainer? _rowsVBox;
    private Label? _completedL1;
    private Label? _completedL2;
    private Label? _noteLabel;
    private Button? _actionBtn;

    private readonly HBoxContainer[] _progRows = new HBoxContainer[4];
    private readonly Label[] _progNames = new Label[4];
    private readonly ProgressBar[] _progBars = new ProgressBar[4];
    private readonly StyleBoxFlat[] _progFills = new StyleBoxFlat[4];
    private readonly Label[] _progCounts = new Label[4];

    private StyleBoxFlat? _cardStyle;
    private StyleBoxFlat? _barBgStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnHighlightStyle;
    private StyleBoxFlat? _btnDisabledStyle;

    private EmotionTunerPhase _lastPhase;
    private double _flashUntil;
    private float _appliedScale = -1f;

    public Rect2 CardRect =>
        Visible && _cardPanel is { Visible: true }
            ? _cardPanel.GetGlobalRect()
            : new Rect2();

    public void Flash(double now) => _flashUntil = now + 1.6;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _cardPanel = GetNodeOrNull<PanelContainer>("CardPanel");
        _vbox = GetNodeOrNull<VBoxContainer>("CardPanel/VBox");
        _headerRow = GetNodeOrNull<HBoxContainer>("CardPanel/VBox/HeaderRow");
        _emotionIcon = GetNodeOrNull<TextureRect>("CardPanel/VBox/HeaderRow/EmotionIcon");
        _titleLabel = GetNodeOrNull<Label>("CardPanel/VBox/HeaderRow/TitleLabel");
        _rowsVBox = GetNodeOrNull<VBoxContainer>("CardPanel/VBox/RowsVBox");
        _completedL1 = GetNodeOrNull<Label>("CardPanel/VBox/CompletedL1");
        _completedL2 = GetNodeOrNull<Label>("CardPanel/VBox/CompletedL2");
        _noteLabel = GetNodeOrNull<Label>("CardPanel/VBox/NoteLabel");
        _actionBtn = GetNodeOrNull<Button>("CardPanel/VBox/ActionButton");

        if (_emotionIcon is not null) _emotionIcon.Texture = ArtAssets.LoadIcon("emotion_joy");
        if (_cardPanel is not null) _cardPanel.GuiInput += OnCardGuiInput;
        if (_actionBtn is not null) { _actionBtn.FocusMode = FocusModeEnum.None; _actionBtn.Pressed += OnActionPressed; _actionBtn.GuiInput += OnPassthroughGuiInput; }

        BuildProgressRows();
        ReadyWeatherTab();

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_emotionIcon is not null) _emotionIcon.Texture = null;
        if (_cardPanel is not null) _cardPanel.GuiInput -= OnCardGuiInput;
        if (_actionBtn is not null) { _actionBtn.Pressed -= OnActionPressed; _actionBtn.GuiInput -= OnPassthroughGuiInput; }
        ExitWeatherTab();

        _cardStyle?.Dispose(); _cardStyle = null;
        _barBgStyle?.Dispose(); _barBgStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnHighlightStyle?.Dispose(); _btnHighlightStyle = null;
        _btnDisabledStyle?.Dispose(); _btnDisabledStyle = null;
        for (int i = 0; i < 4; i++) _progFills[i]?.Dispose();
    }

    private void BuildProgressRows()
    {
        if (_rowsVBox is null) return;
        string[] names = { "핵심 사연", "감정 재료", "구간 정차", "톱니" };
        for (int i = 0; i < 4; i++)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var nameLbl = new Label { Text = names[i], MouseFilter = MouseFilterEnum.Ignore };
            var bar = new ProgressBar
            {
                MaxValue = 1.0,
                ShowPercentage = false,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            var countLbl = new Label { Text = "0/0", HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Ignore };

            row.AddChild(nameLbl);
            row.AddChild(bar);
            row.AddChild(countLbl);
            _rowsVBox.AddChild(row);

            _progRows[i] = row;
            _progNames[i] = nameLbl;
            _progBars[i] = bar;
            _progCounts[i] = countLbl;
        }
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int b1 = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        _cardStyle?.Dispose();
        _cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.10f, 0.14f, 0.96f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 7f * scale,
            ContentMarginBottom = 8f * scale,
            ShadowColor = new Color(0f, 0f, 0f, 0.42f),
            ShadowSize = Math.Max(2, Mathf.RoundToInt(4f * scale)),
        };
        _cardPanel?.AddThemeStyleboxOverride("panel", _cardStyle);

        _vbox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _headerRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _rowsVBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));

        if (_emotionIcon is not null)
            _emotionIcon.CustomMinimumSize = new Vector2(Mathf.Round(22f * scale), Mathf.Round(22f * scale));
        _titleLabel?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 8));
        if (_completedL1 is not null) { _completedL1.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, scale, 8)); _completedL1.AddThemeColorOverride("font_color", UiStyle.TextPrimary); }
        if (_completedL2 is not null) { _completedL2.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8)); _completedL2.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }
        _noteLabel?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8));

        _barBgStyle?.Dispose();
        _barBgStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.16f, 0.22f),
            BorderColor = UiStyle.BrassDim,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
        };
        int rowFs = UiStyle.FontPx(9.2f, scale, 8);
        for (int i = 0; i < 4; i++)
        {
            _progRows[i].AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
            _progNames[i].CustomMinimumSize = new Vector2(Mathf.Round(56f * scale), 0f);
            _progNames[i].AddThemeFontSizeOverride("font_size", rowFs);
            _progNames[i].AddThemeColorOverride("font_color", UiStyle.TextSecondary);
            _progBars[i].CustomMinimumSize = new Vector2(40f * scale, MathF.Max(7f, 8f * scale));
            _progBars[i].AddThemeStyleboxOverride("background", _barBgStyle);
            _progFills[i]?.Dispose();
            _progFills[i] = new StyleBoxFlat { BgColor = UiStyle.Brass };
            _progBars[i].AddThemeStyleboxOverride("fill", _progFills[i]);
            _progCounts[i].CustomMinimumSize = new Vector2(Mathf.Round(50f * scale), 0f);
            _progCounts[i].AddThemeFontSizeOverride("font_size", rowFs);
        }

        StyleBoxFlat BtnBox(Color bg, Color border) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 8f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 4f * scale,
            ContentMarginBottom = 4f * scale,
        };
        _btnNormalStyle?.Dispose(); _btnNormalStyle = BtnBox(new Color(0.24f, 0.20f, 0.14f, 0.96f), UiStyle.Brass);
        _btnHighlightStyle?.Dispose(); _btnHighlightStyle = BtnBox(new Color(0.42f, 0.30f, 0.14f, 0.98f), UiStyle.BrassBright);
        _btnDisabledStyle?.Dispose(); _btnDisabledStyle = BtnBox(new Color(0.14f, 0.13f, 0.18f, 0.80f), new Color(0.35f, 0.34f, 0.42f, 0.6f));
        if (_actionBtn is not null)
        {
            _actionBtn.CustomMinimumSize = new Vector2(0f, Mathf.Round(26f * scale));
            _actionBtn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, scale, 8));
            _actionBtn.AddThemeStyleboxOverride("hover", _btnHighlightStyle);
            _actionBtn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        ApplyWeatherScale(scale);
    }

    public void UpdateState(Rect2 viewport, EmotionTunerPanelState state, double now, float scale)
    {
        _lastPhase = state.Phase;
        bool weatherAvailable = _weatherState?.Available ?? false;
        if ((state.Phase == EmotionTunerPhase.None && !weatherAvailable) || viewport.Size.X <= 1f || _cardPanel is null)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = viewport.End + new Vector2(12f * scale, 12f * scale);

        if (UpdateTabs(state.Phase))
        {
            if (_cardStyle is not null)
            {
                _cardStyle.BorderColor = UiStyle.Brass;
                _cardStyle.BgColor = new Color(0.09f, 0.10f, 0.14f, 0.96f);
            }
            UpdateWeatherContent(now);
            LayoutCard(viewport, scale);
            return;
        }

        bool unlocked = state.Phase is EmotionTunerPhase.AwaitingScene or EmotionTunerPhase.Completed;
        bool flashing = now < _flashUntil;
        float flash = flashing ? (float)((_flashUntil - now) / 1.6) : 0f;
        float pulse = state.Phase == EmotionTunerPhase.Ready ? 0.5f + 0.5f * MathF.Sin((float)now * 4f) : 0f;
        Color glow = new(1.0f, 0.74f, 0.36f);

        if (_cardStyle is not null)
        {
            _cardStyle.BorderColor = (unlocked || state.Phase == EmotionTunerPhase.Ready) ? UiStyle.BrassBright : UiStyle.Brass;
            _cardStyle.BgColor = (unlocked || flashing)
                ? new Color(0.09f, 0.10f, 0.14f, 0.96f).Lerp(glow, 0.06f + flash * 0.20f)
                : new Color(0.09f, 0.10f, 0.14f, 0.96f);
        }

        if (_emotionIcon is not null)
            _emotionIcon.Modulate = unlocked ? Colors.White : new Color(0.55f, 0.80f, 0.85f, 0.55f + pulse * 0.45f);
        if (_titleLabel is not null)
        {
            _titleLabel.Text = $"감정 조율 장치 — 「{state.EmotionName}」";
            _titleLabel.AddThemeColorOverride("font_color", unlocked ? glow : UiStyle.TextPrimary);
        }

        bool gatheringOrReady = state.Status is not null && state.Phase is EmotionTunerPhase.Gathering or EmotionTunerPhase.Ready;
        if (_rowsVBox is not null) _rowsVBox.Visible = gatheringOrReady;
        if (_completedL1 is not null) _completedL1.Visible = !gatheringOrReady;
        if (_completedL2 is not null) _completedL2.Visible = !gatheringOrReady;

        string btnLabel;
        bool btnEnabled;
        string? note;
        Color noteCol;

        if (gatheringOrReady && state.Status is { } st)
        {
            bool showStops = st.RequiredSectionStops > 0;
            UpdateRow(0, st.CompletedStories, st.RequiredStories, true);
            UpdateRow(1, st.CollectedMaterials, st.RequiredMaterials, true);
            UpdateRow(2, st.CurrentSectionStops, st.RequiredSectionStops, showStops);
            UpdateRow(3, EmotionTunerPanel.DisplayedGears(st), (int)Math.Round(st.RequiredGears), true);

            btnLabel = "감정 조율 실행";
            btnEnabled = state.Phase == EmotionTunerPhase.Ready;
            note = st.BlockReason ?? "조건 충족 — 조율할 수 있습니다";
            noteCol = st.BlockReason is null ? UiStyle.SuccessMint : UiStyle.TextSecondary;
        }
        else
        {
            if (_completedL1 is not null)
                _completedL1.Text = state.OpenedNextSection ? $"조율 완료 · {state.MaxUnlockedSection}구간 선로 개통" : "조율 완료 · 마지막 구간";
            if (_completedL2 is not null)
                _completedL2.Text = state.OpenedNextSection ? "시설 레벨·칸 증설 상한이 늘어났습니다" : "더 열릴 선로는 없습니다";

            bool awaiting = state.Phase == EmotionTunerPhase.AwaitingScene;
            btnLabel = awaiting ? "장면 보기 ▶" : "장면은 일지에서 다시 보기";
            btnEnabled = awaiting;
            note = awaiting ? "새 장면이 도착했습니다" : null;
            noteCol = glow;
        }

        if (_noteLabel is not null)
        {
            bool showNote = note is not null && viewport.Size.Y >= 145f * scale;
            _noteLabel.Visible = showNote;
            if (showNote)
            {
                _noteLabel.Text = note!;
                _noteLabel.AddThemeColorOverride("font_color", noteCol);
            }
        }

        if (_actionBtn is not null)
        {
            _actionBtn.Text = btnLabel;
            _actionBtn.Disabled = !btnEnabled;
            bool hi = btnEnabled && (state.Phase == EmotionTunerPhase.AwaitingScene || pulse > 0.5f);
            _actionBtn.AddThemeStyleboxOverride("normal", !btnEnabled ? _btnDisabledStyle : (hi ? _btnHighlightStyle : _btnNormalStyle));
            _actionBtn.AddThemeColorOverride("font_color", !btnEnabled ? UiStyle.TextMuted : (hi ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary));
        }

        LayoutCard(viewport, scale);
    }

    private void LayoutCard(Rect2 viewport, float scale)
    {
        if (_cardPanel is null) return;
        float cardW = MathF.Min(264f * scale, viewport.Size.X - 16f * scale);
        // 상단 [뷰 리셋] 버튼(약 26dp) 아래 공간을 넘지 않도록 높이를 제한하고, 모자라면 스크롤·안내 줄 숨김으로 맞춘다(교차 검토 3-2·11회차).
        float topLimitY = viewport.Position.Y + 28f * scale;
        float maxCardH = MathF.Max(80f * scale, viewport.End.Y - 6f * scale - topLimitY);
        if (_weatherScroll is { Visible: true } && _weatherBox is not null)
        {
            _weatherScroll.CustomMinimumSize = Vector2.Zero;
            _cardPanel.ResetSize();
            float chromeH = _cardPanel.GetCombinedMinimumSize().Y;
            float availScrollH = MathF.Max(28f * scale, maxCardH - chromeH);
            float contentH = _weatherBox.GetCombinedMinimumSize().Y;
            if (contentH > availScrollH && _weatherHint is { Visible: true })
            {
                _weatherHint.Visible = false;
                contentH = _weatherBox.GetCombinedMinimumSize().Y;
            }
            _weatherScroll.CustomMinimumSize = new Vector2(0f, MathF.Min(contentH, availScrollH));
        }
        _cardPanel.ResetSize();
        Vector2 minSz = _cardPanel.GetCombinedMinimumSize();
        if (minSz.Y > maxCardH && _noteLabel is { Visible: true })
        {
            _noteLabel.Visible = false;
            _cardPanel.ResetSize();
            minSz = _cardPanel.GetCombinedMinimumSize();
        }
        float cardH = MathF.Min(maxCardH, MathF.Max(minSz.Y, MathF.Min(120f * scale, maxCardH)));
        float cardY = MathF.Max(topLimitY, viewport.End.Y - cardH - 6f * scale);
        _cardPanel.Position = new Vector2(Mathf.Round(viewport.End.X - cardW - 8f * scale), Mathf.Round(cardY));
        _cardPanel.Size = new Vector2(Mathf.Round(cardW), MathF.Round(cardH));
    }

    private void UpdateRow(int idx, int value, int required, bool visible)
    {
        _progRows[idx].Visible = visible;
        if (!visible) return;
        bool done = required <= 0 || value >= required;
        _progBars[idx].Value = required <= 0 ? 1.0 : Mathf.Clamp((float)value / required, 0f, 1f);
        _progFills[idx].BgColor = done ? UiStyle.SuccessMint : UiStyle.Brass;
        _progCounts[idx].Text = $"{value}/{required}";
        _progCounts[idx].AddThemeColorOverride("font_color", done ? UiStyle.SuccessMint : UiStyle.TextPrimary);
    }

    private void OnActionPressed()
    {
        if (_lastPhase == EmotionTunerPhase.Ready) TuneRequested?.Invoke();
        else if (_lastPhase == EmotionTunerPhase.AwaitingScene) ViewSceneRequested?.Invoke();
    }

    private void OnCardGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton mb) return;
        // 좌클릭·휠 업/다운만 소비해 뒤 2D 단면 드래그/줌을 차단하고, 우클릭·휠클릭은 상위 뷰 메뉴·4단계 순환으로 넘긴다(교차 검토 1-1).
        if (mb.ButtonIndex is MouseButton.Left or MouseButton.WheelUp or MouseButton.WheelDown)
        {
            AcceptEvent();
            return;
        }
        OnPassthroughGuiInput(e);
    }

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Right) { AcceptEvent(); ContextMenuRequested?.Invoke(); }
        else if (mb.ButtonIndex == MouseButton.Middle) { AcceptEvent(); MiddleClickRequested?.Invoke(); }
    }
}
