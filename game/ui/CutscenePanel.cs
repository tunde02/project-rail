using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

public partial class CutscenePanel : Control
{
    public event Action? AdvanceRequested;
    public event Action? SkipRequested;
    public event Action? LaterRequested;
    public event Action? BackdropClicked;
    public event Action? MiddleClickRequested;

    private sealed partial class StageDrawHost : Control
    {
        private readonly Action<CanvasItem> _onDraw;
        public StageDrawHost(Action<CanvasItem> onDraw)
        {
            _onDraw = onDraw;
            Name = "StageCanvas";
            FocusMode = FocusModeEnum.None;
            MouseFilter = MouseFilterEnum.Ignore;
            TextureFilter = TextureFilterEnum.Nearest;
        }
        public override void _Draw() => _onDraw(this);
    }

    private ColorRect? _backdrop;
    private ColorRect? _dimRect;
    private StageDrawHost? _stageCanvas;
    private Control? _stageLeftBlocker;
    private Control? _stageRightBlocker;
    private CutsceneOverlay? _stageCutscene;
    private Vector2 _stageOverlaySize;
    private float _stageScale = 1f;
    private BiomeTheme? _stageTheme;
    private PanelContainer? _cardPanel;
    private VBoxContainer? _rootVBox;
    private PanelContainer? _headerBar;
    private HBoxContainer? _headerHBox;
    private PanelContainer? _kindBadge;
    private Label? _kindLabel;
    private Label? _titleLabel;
    private Label? _stepLabel;
    private PanelContainer? _bodyArea;
    private HBoxContainer? _bodyHBox;
    private PanelContainer? _portraitFrame;
    private TextureRect? _portraitRect;
    private VBoxContainer? _textVBox;
    private Label? _speakerLabel;
    private Label? _dialogueLabel;
    private PanelContainer? _footerBar;
    private HBoxContainer? _footerRow;
    private Label? _hintLabel;
    private Button? _laterBtn;
    private Button? _skipBtn;
    private Button? _nextBtn;

    private StyleBoxFlat? _kindBadgeStyle;
    private StyleBoxFlat? _portraitStyle;
    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _backdrop = GetNodeOrNull<ColorRect>("Backdrop");
        _dimRect = GetNodeOrNull<ColorRect>("DimRect");
        _stageLeftBlocker = GetNodeOrNull<Control>("StageLeftBlocker");
        _stageRightBlocker = GetNodeOrNull<Control>("StageRightBlocker");
        _stageCanvas = new StageDrawHost(OnStageCanvasDraw);
        AddChild(_stageCanvas);
        if (_dimRect is not null)
            MoveChild(_stageCanvas, _dimRect.GetIndex() + 1);
        _stageCanvas.Visible = false;
        _cardPanel = GetNodeOrNull<PanelContainer>("CardPanel");
        _rootVBox = GetNodeOrNull<VBoxContainer>("CardPanel/RootVBox");
        _headerBar = GetNodeOrNull<PanelContainer>("CardPanel/RootVBox/HeaderBar");
        _headerHBox = GetNodeOrNull<HBoxContainer>("CardPanel/RootVBox/HeaderBar/HeaderHBox");
        _kindBadge = GetNodeOrNull<PanelContainer>("CardPanel/RootVBox/HeaderBar/HeaderHBox/KindBadge");
        _kindLabel = GetNodeOrNull<Label>("CardPanel/RootVBox/HeaderBar/HeaderHBox/KindBadge/KindLabel");
        _titleLabel = GetNodeOrNull<Label>("CardPanel/RootVBox/HeaderBar/HeaderHBox/TitleLabel");
        _stepLabel = GetNodeOrNull<Label>("CardPanel/RootVBox/HeaderBar/HeaderHBox/StepLabel");
        _bodyArea = GetNodeOrNull<PanelContainer>("CardPanel/RootVBox/BodyArea");
        _bodyHBox = GetNodeOrNull<HBoxContainer>("CardPanel/RootVBox/BodyArea/BodyHBox");
        _portraitFrame = GetNodeOrNull<PanelContainer>("CardPanel/RootVBox/BodyArea/BodyHBox/PortraitFrame");
        _portraitRect = GetNodeOrNull<TextureRect>("CardPanel/RootVBox/BodyArea/BodyHBox/PortraitFrame/PortraitRect");
        _textVBox = GetNodeOrNull<VBoxContainer>("CardPanel/RootVBox/BodyArea/BodyHBox/TextVBox");
        _speakerLabel = GetNodeOrNull<Label>("CardPanel/RootVBox/BodyArea/BodyHBox/TextVBox/SpeakerLabel");
        _dialogueLabel = GetNodeOrNull<Label>("CardPanel/RootVBox/BodyArea/BodyHBox/TextVBox/DialogueLabel");
        _footerBar = GetNodeOrNull<PanelContainer>("CardPanel/RootVBox/FooterBar");
        _footerRow = GetNodeOrNull<HBoxContainer>("CardPanel/RootVBox/FooterBar/FooterRow");
        _hintLabel = GetNodeOrNull<Label>("CardPanel/RootVBox/FooterBar/FooterRow/HintLabel");
        _laterBtn = GetNodeOrNull<Button>("CardPanel/RootVBox/FooterBar/FooterRow/LaterButton");
        _skipBtn = GetNodeOrNull<Button>("CardPanel/RootVBox/FooterBar/FooterRow/SkipButton");
        _nextBtn = GetNodeOrNull<Button>("CardPanel/RootVBox/FooterBar/FooterRow/NextButton");

        if (_backdrop is not null) _backdrop.GuiInput += OnBackdropGuiInput;
        if (_stageLeftBlocker is not null) _stageLeftBlocker.GuiInput += OnMiddlePassthrough;
        if (_stageRightBlocker is not null) _stageRightBlocker.GuiInput += OnMiddlePassthrough;
        if (_cardPanel is not null) _cardPanel.GuiInput += OnMiddlePassthrough;
        if (_bodyArea is not null)
            _bodyArea.GuiInput += OnBodyGuiInput;
        if (_laterBtn is not null)
        {
            _laterBtn.FocusMode = FocusModeEnum.None;
            _laterBtn.Pressed += OnLaterPressed;
            _laterBtn.GuiInput += OnMiddlePassthrough;
        }
        if (_skipBtn is not null)
        {
            _skipBtn.FocusMode = FocusModeEnum.None;
            _skipBtn.Pressed += OnSkipPressed;
            _skipBtn.GuiInput += OnMiddlePassthrough;
        }
        if (_nextBtn is not null)
        {
            _nextBtn.FocusMode = FocusModeEnum.None;
            _nextBtn.Pressed += OnNextPressed;
            _nextBtn.GuiInput += OnMiddlePassthrough;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_portraitRect is not null) _portraitRect.Texture = null;
        if (_backdrop is not null) _backdrop.GuiInput -= OnBackdropGuiInput;
        if (_stageLeftBlocker is not null) _stageLeftBlocker.GuiInput -= OnMiddlePassthrough;
        if (_stageRightBlocker is not null) _stageRightBlocker.GuiInput -= OnMiddlePassthrough;
        if (_cardPanel is not null) _cardPanel.GuiInput -= OnMiddlePassthrough;
        if (_bodyArea is not null) _bodyArea.GuiInput -= OnBodyGuiInput;
        if (_laterBtn is not null) { _laterBtn.Pressed -= OnLaterPressed; _laterBtn.GuiInput -= OnMiddlePassthrough; }
        if (_skipBtn is not null) { _skipBtn.Pressed -= OnSkipPressed; _skipBtn.GuiInput -= OnMiddlePassthrough; }
        if (_nextBtn is not null) { _nextBtn.Pressed -= OnNextPressed; _nextBtn.GuiInput -= OnMiddlePassthrough; }
        _kindBadgeStyle?.Dispose(); _kindBadgeStyle = null;
        _portraitStyle?.Dispose(); _portraitStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int b2 = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int b1 = Math.Max(1, Mathf.RoundToInt(1.2f * scale));

        if (_cardPanel is not null)
        {
            _cardPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = UiStyle.PanelBg,
                BorderColor = UiStyle.BrassBright,
                BorderWidthLeft = b2,
                BorderWidthRight = b2,
                BorderWidthTop = b2,
                BorderWidthBottom = b2,
                ShadowColor = new Color(0f, 0f, 0f, 0.45f),
                ShadowSize = Math.Max(3, Mathf.RoundToInt(5f * scale)),
                ContentMarginLeft = 0f,
                ContentMarginRight = 0f,
                ContentMarginTop = 0f,
                ContentMarginBottom = 0f,
            });
        }

        _rootVBox?.AddThemeConstantOverride("separation", 0);

        if (_headerBar is not null)
        {
            _headerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.14f, 0.12f, 0.19f, 0.96f),
                BorderColor = UiStyle.BrassDim,
                BorderWidthBottom = b1,
                ContentMarginLeft = 14f * scale,
                ContentMarginRight = 14f * scale,
                ContentMarginTop = 6f * scale,
                ContentMarginBottom = 6f * scale,
            });
        }
        _headerHBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(10f * scale)));

        _kindBadgeStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.24f, 0.18f, 0.08f, 0.95f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 8f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        _kindBadge?.AddThemeStyleboxOverride("panel", _kindBadgeStyle);
        _kindLabel?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
        if (_titleLabel is not null)
        {
            _titleLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(11.5f, scale, 9));
            _titleLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_stepLabel is not null)
        {
            _stepLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, scale, 8));
            _stepLabel.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
        }

        if (_bodyArea is not null)
        {
            _bodyArea.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0f, 0f, 0f, 0f),
                ContentMarginLeft = 14f * scale,
                ContentMarginRight = 14f * scale,
                ContentMarginTop = 10f * scale,
                ContentMarginBottom = 8f * scale,
            });
        }
        _bodyHBox?.AddThemeConstantOverride("separation", Math.Max(6, Mathf.RoundToInt(14f * scale)));
        _textVBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));

        _portraitStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.96f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = b2,
            BorderWidthRight = b2,
            BorderWidthTop = b2,
            BorderWidthBottom = b2,
            ContentMarginLeft = 2f * scale,
            ContentMarginRight = 2f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        _portraitFrame?.AddThemeStyleboxOverride("panel", _portraitStyle);
        if (_portraitRect is not null)
        {
            float ps = Mathf.Round(84f * scale);
            _portraitRect.CustomMinimumSize = new Vector2(ps, ps);
        }

        _speakerLabel?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(11f, scale, 9));
        if (_dialogueLabel is not null)
        {
            _dialogueLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(12f, scale, 10));
            _dialogueLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }

        if (_footerBar is not null)
        {
            _footerBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0f, 0f, 0f, 0f),
                ContentMarginLeft = 14f * scale,
                ContentMarginRight = 14f * scale,
                ContentMarginTop = 4f * scale,
                ContentMarginBottom = 8f * scale,
            });
        }
        _footerRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));

        if (_hintLabel is not null)
        {
            _hintLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _hintLabel.AddThemeColorOverride("font_color", UiStyle.TextMuted);
        }

        StyleBoxFlat MakeBtnBox(Color bg, Color border) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 4f * scale,
            ContentMarginBottom = 4f * scale,
        };

        var normalBox = MakeBtnBox(new Color(0.16f, 0.15f, 0.22f, 0.94f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.65f));
        var hoverBox = MakeBtnBox(new Color(0.24f, 0.21f, 0.30f, 0.98f), UiStyle.BrassBright);
        var nextBox = MakeBtnBox(new Color(0.36f, 0.27f, 0.14f, 0.98f), UiStyle.BrassBright);
        var nextHoverBox = MakeBtnBox(new Color(0.46f, 0.34f, 0.18f, 1f), Colors.White);

        int btnFs = UiStyle.FontPx(10f, scale, 8);
        float btnH = Mathf.Round(27f * scale);
        void StyleBtn(Button? btn, StyleBoxFlat n, StyleBoxFlat h, Color fg, float minW)
        {
            if (btn is null) return;
            btn.CustomMinimumSize = new Vector2(Mathf.Round(minW * scale), btnH);
            btn.AddThemeFontSizeOverride("font_size", btnFs);
            btn.AddThemeColorOverride("font_color", fg);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeStyleboxOverride("normal", n);
            btn.AddThemeStyleboxOverride("hover", h);
            btn.AddThemeStyleboxOverride("pressed", h);
        }

        StyleBtn(_laterBtn, normalBox, hoverBox, UiStyle.TextPrimary, 72f);
        StyleBtn(_skipBtn, normalBox, hoverBox, UiStyle.TextPrimary, 76f);
        StyleBtn(_nextBtn, nextBox, nextHoverBox, new Color(1f, 0.95f, 0.80f), 94f);
    }

    public void UpdateState(CutsceneOverlay cutscene, Vector2 overlayPos, Vector2 overlaySize, float visibleWorldHeight, float scale, BiomeTheme? theme = null)
    {
        if (!cutscene.IsActive || cutscene.Current is null || cutscene.PanelRect.Size.X <= 1f)
        {
            Visible = false;
            _stageCutscene = null;
            if (_stageCanvas is not null) _stageCanvas.Visible = false;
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

        var cur = cutscene.Current;
        Rect2 panelRect = cutscene.PanelRect;

        if (_cardPanel is not null)
        {
            _cardPanel.Position = panelRect.Position;
            _cardPanel.Size = panelRect.Size;
        }

        bool appliesStage = cutscene.Stage.Applies(cur);
        bool hasStage = appliesStage
            && CelebrationStage.TryGetStageRects(panelRect, scale, out var leftStage, out var rightStage);
        _stageCutscene = appliesStage ? cutscene : null;
        _stageOverlaySize = overlaySize;
        _stageScale = scale;
        _stageTheme = theme;
        if (_stageCanvas is not null)
        {
            _stageCanvas.Visible = appliesStage;
            if (appliesStage)
            {
                _stageCanvas.Position = Vector2.Zero;
                _stageCanvas.Size = overlaySize;
                _stageCanvas.QueueRedraw();
            }
        }
        if (_stageLeftBlocker is not null && _stageRightBlocker is not null)
        {
            _stageLeftBlocker.Visible = hasStage;
            _stageRightBlocker.Visible = hasStage;
            if (hasStage)
            {
                CelebrationStage.TryGetStageRects(panelRect, scale, out leftStage, out rightStage);
                _stageLeftBlocker.Position = leftStage.Position;
                _stageLeftBlocker.Size = leftStage.Size;
                _stageRightBlocker.Position = rightStage.Position;
                _stageRightBlocker.Size = rightStage.Size;
            }
        }

        string badgeText = cutscene.IsReplay
            ? "다시 보기"
            : cur.Kind == NarrativeKind.Tutorial
                ? "안내"
                : cur.DisplayMode == CutsceneDisplayMode.Forced
                    ? "오프닝"
                    : "새 장면";
        Color badgeCol = cur.Kind == NarrativeKind.Tutorial
            ? new Color(0.96f, 0.62f, 0.30f)
            : UiStyle.BrassBright;

        if (_kindLabel is not null)
        {
            _kindLabel.Text = badgeText;
            _kindLabel.AddThemeColorOverride("font_color", badgeCol);
        }
        if (_kindBadgeStyle is not null)
        {
            _kindBadgeStyle.BgColor = new Color(badgeCol.R * 0.25f, badgeCol.G * 0.25f, badgeCol.B * 0.25f, 0.95f);
            _kindBadgeStyle.BorderColor = badgeCol;
        }
        if (_titleLabel is not null)
            _titleLabel.Text = cur.Title;

        int totalLines = Math.Max(1, cur.Lines.Count);
        if (_stepLabel is not null)
            _stepLabel.Text = $"{Math.Min(cutscene.LineIndex + 1, totalLines)} / {totalLines}";

        if (cur.Lines.Count > 0)
        {
            var line = cur.Lines[Math.Clamp(cutscene.LineIndex, 0, cur.Lines.Count - 1)];
            bool isNarrator = string.Equals(line.Speaker, "narrator", StringComparison.OrdinalIgnoreCase);

            Texture2D? portrait = isNarrator ? null : ArtAssets.LoadPortrait(line.Speaker, line.Mood, line.SpeakerName, line.PortraitKey);
            if (_portraitFrame is not null && _portraitRect is not null)
            {
                _portraitFrame.Visible = portrait is not null;
                if (portrait is not null)
                {
                    _portraitRect.Texture = portrait;
                    if (_portraitStyle is not null)
                        _portraitStyle.BorderColor = UiStyle.SpeakerColor(line.Speaker);
                }
            }

            if (_speakerLabel is not null)
            {
                string speakerLabel = UiStyle.FormatSpeakerName(line);
                string? moodTag = UiStyle.FormatMoodTag(line.Mood);
                _speakerLabel.Text = moodTag is not null ? $"{speakerLabel}  ·  {moodTag}" : speakerLabel;
                _speakerLabel.AddThemeColorOverride("font_color", UiStyle.SpeakerColor(line.Speaker));
            }
            if (_dialogueLabel is not null)
                _dialogueLabel.Text = cutscene.GetVisibleText(line.Text);
        }

        if (_laterBtn is not null)
            _laterBtn.Visible = !cutscene.IsForcedActive;

        bool isLastLine = cur.Lines.Count == 0 || cutscene.LineIndex >= cur.Lines.Count - 1;
        if (_nextBtn is not null)
            _nextBtn.Text = isLastLine ? "완료 ✓" : "다음 ▶";
    }

    private void OnBodyGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Left)
        {
            AcceptEvent();
            AudioController.TryPlaySfx("page_turn");
            AdvanceRequested?.Invoke();
        }
        else if (mb.ButtonIndex == MouseButton.Middle)
        {
            AcceptEvent();
            MiddleClickRequested?.Invoke();
        }
    }

    private void OnBackdropGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                BackdropClicked?.Invoke();
            }
            else if (mb.ButtonIndex == MouseButton.Middle)
            {
                AcceptEvent();
                MiddleClickRequested?.Invoke();
            }
        }
    }

    private void OnMiddlePassthrough(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            AcceptEvent();
            MiddleClickRequested?.Invoke();
        }
    }

    private void OnStageCanvasDraw(CanvasItem canvas)
    {
        if (_stageCutscene is null || !_stageCutscene.IsActive) return;
        _stageCutscene.DrawStage(canvas, _stageOverlaySize, new Rect2(), _stageScale, _stageTheme);
    }

    private void OnNextPressed() { AudioController.TryPlaySfx("page_turn"); AdvanceRequested?.Invoke(); }
    private void OnSkipPressed() => SkipRequested?.Invoke();
    private void OnLaterPressed() => LaterRequested?.Invoke();
}
