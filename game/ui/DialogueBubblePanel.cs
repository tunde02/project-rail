using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 스토리 대화 말풍선 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-05).
/// - 화자 초상화 TextureRect 슬롯(0구간 도트 PNG) + 자동 줄바꿈 본문 + 클릭 진행 안내.
/// - Collapsed/Medium 또는 컷신 활성 시 Visible=false로 클릭 차단을 보장한다(V1 검토 #3).
/// </summary>
public partial class DialogueBubblePanel : Control
{
    public event Action? AdvanceRequested;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _bubblePanel;
    private HBoxContainer? _hbox;
    private PanelContainer? _portraitFrame;
    private TextureRect? _portraitRect;
    private VBoxContainer? _textVBox;
    private Label? _headerLabel;
    private Label? _bodyLabel;
    private Label? _hintLabel;

    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _portraitStyle;
    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bubblePanel = GetNodeOrNull<PanelContainer>("BubblePanel");
        _hbox = GetNodeOrNull<HBoxContainer>("BubblePanel/HBox");
        _portraitFrame = GetNodeOrNull<PanelContainer>("BubblePanel/HBox/PortraitFrame");
        _portraitRect = GetNodeOrNull<TextureRect>("BubblePanel/HBox/PortraitFrame/PortraitRect");
        _textVBox = GetNodeOrNull<VBoxContainer>("BubblePanel/HBox/TextVBox");
        _headerLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/HeaderLabel");
        _bodyLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/BodyLabel");
        _hintLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/HintLabel");

        if (_bubblePanel is not null)
        {
            _bubblePanel.FocusMode = FocusModeEnum.None;
            _bubblePanel.GuiInput += OnBubbleGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_portraitRect is not null) _portraitRect.Texture = null;
        if (_bubblePanel is not null)
            _bubblePanel.GuiInput -= OnBubbleGuiInput;
        _panelStyle?.Dispose(); _panelStyle = null;
        _portraitStyle?.Dispose(); _portraitStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int bw = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.08f, 0.14f, 0.93f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 7f * scale,
            ContentMarginBottom = 7f * scale,
            ShadowColor = new Color(0f, 0f, 0f, 0.35f),
            ShadowSize = Math.Max(2, Mathf.RoundToInt(4f * scale)),
        };
        _bubblePanel?.AddThemeStyleboxOverride("panel", _panelStyle);

        _portraitStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.96f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 1f * scale,
            ContentMarginRight = 1f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };
        _portraitFrame?.AddThemeStyleboxOverride("panel", _portraitStyle);
        if (_portraitRect is not null)
        {
            float ps = Mathf.Round(48f * scale);
            _portraitRect.CustomMinimumSize = new Vector2(ps, ps);
        }

        _hbox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(9f * scale)));
        _textVBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(3f * scale)));

        if (_headerLabel is not null)
            _headerLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
        if (_bodyLabel is not null)
        {
            _bodyLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 9));
            _bodyLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_hintLabel is not null)
        {
            _hintLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.5f, scale, 8));
            _hintLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }
    }

    public void UpdateState(
        DialogueBubble bubble,
        Vector2 winSize,
        Rect2 trainBounds,
        Rect2 hudRect,
        bool panelCoversCenter,
        float scale,
        Rect2 expandedRect)
    {
        if (!bubble.IsVisible || bubble.Current is null || bubble.Current.Lines.Count == 0)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = winSize;

        var current = bubble.Current;
        int safeIdx = Math.Clamp(bubble.LineIndex, 0, current.Lines.Count - 1);
        var line = current.Lines[safeIdx];
        float alpha = bubble.FadeAlpha;

        string kindTag = $"[{UiStyle.NarrativeKindLabel(current.Kind)}]";
        string speakerName = UiStyle.FormatSpeakerName(line);
        string stepSuffix = current.Lines.Count > 1 ? $" ({safeIdx + 1}/{current.Lines.Count})" : "";
        string headerText = $"{kindTag} {speakerName}{stepSuffix}";
        bool isLastLine = safeIdx + 1 >= current.Lines.Count;

        if (_headerLabel is not null)
        {
            _headerLabel.Text = headerText;
            _headerLabel.AddThemeColorOverride("font_color", UiStyle.SpeakerColor(line.Speaker));
        }
        if (_bodyLabel is not null)
            _bodyLabel.Text = line.Text;
        if (_hintLabel is not null)
            _hintLabel.Text = isLastLine ? "클릭: 닫기 ✕" : "클릭: 다음 ▶";

        Texture2D? portrait = ArtAssets.LoadPortrait(line.Speaker, line.Mood, line.SpeakerName);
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

        if (_panelStyle is not null)
        {
            Color border = UiStyle.NarrativeKindColor(current.Kind);
            border.A = 0.88f;
            _panelStyle.BorderColor = border;
        }

        bool hudHiddenPanel = panelCoversCenter && hudRect.Size.X <= 1f && expandedRect.Size.X > 1f;
        float panelRightSpace = hudHiddenPanel ? (winSize.X - expandedRect.End.X - 28f * scale) : 0f;
        bool useRightOfPanel = hudHiddenPanel && panelRightSpace >= 200f * scale;

        float maxBubbleW;
        if (hudHiddenPanel)
        {
            maxBubbleW = useRightOfPanel
                ? Mathf.Clamp(panelRightSpace, 210f * scale, 440f * scale)
                : Mathf.Clamp(expandedRect.Size.X - 24f * scale, 190f * scale, 440f * scale);
        }
        else if (panelCoversCenter)
        {
            maxBubbleW = Mathf.Clamp(winSize.X - hudRect.End.X - 36f * scale, 220f * scale, 440f * scale);
        }
        else
        {
            maxBubbleW = Mathf.Min(winSize.X - 32f * scale, 440f * scale);
        }

        if (_bubblePanel is null || maxBubbleW < 140f * scale)
        {
            Visible = false;
            return;
        }

        float portraitExtra = portrait is not null ? 62f * scale : 0f;
        float textW = Mathf.Max(140f * scale, maxBubbleW - portraitExtra - 24f * scale);
        if (_bodyLabel is not null)
            _bodyLabel.CustomMinimumSize = new Vector2(Mathf.Min(textW, 330f * scale), 0f);

        _bubblePanel.ResetSize();
        Vector2 minSz = _bubblePanel.GetCombinedMinimumSize();
        float bubbleW = Mathf.Clamp(minSz.X, Mathf.Min(230f * scale, maxBubbleW), maxBubbleW);
        _bubblePanel.Size = new Vector2(bubbleW, 0f);
        float bubbleH = Mathf.Max(minSz.Y, _bubblePanel.GetCombinedMinimumSize().Y);

        float bx;
        float by;
        if (hudHiddenPanel)
        {
            if (useRightOfPanel)
            {
                float minX = expandedRect.End.X + 12f * scale;
                float maxX = Mathf.Max(minX, winSize.X - bubbleW - 16f * scale);
                bx = Mathf.Clamp(minX, minX, maxX);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 40f * scale, 8f * scale, winSize.Y - bubbleH - 8f * scale);
            }
            else
            {
                bx = Mathf.Clamp(expandedRect.GetCenter().X - bubbleW * 0.5f, expandedRect.Position.X + 12f * scale, expandedRect.End.X - bubbleW - 12f * scale);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 12f * scale, expandedRect.Position.Y + 44f * scale, winSize.Y - bubbleH - 8f * scale);
            }
        }
        else if (panelCoversCenter)
        {
            bx = Mathf.Clamp(winSize.X - bubbleW - 18f * scale, hudRect.End.X + 12f * scale, winSize.X - bubbleW - 10f * scale);
            by = Mathf.Clamp(hudRect.Position.Y, 8f * scale, winSize.Y - bubbleH - 8f * scale);
        }
        else
        {
            float anchorX = trainBounds.Size.X > 1f ? trainBounds.GetCenter().X : winSize.X * 0.5f;
            float anchorTopY = trainBounds.Size.Y > 1f ? trainBounds.Position.Y : winSize.Y * 0.55f;

            bx = Mathf.Clamp(anchorX - bubbleW * 0.5f, 12f * scale, winSize.X - bubbleW - 12f * scale);
            by = Mathf.Clamp(anchorTopY - bubbleH - 12f * scale, 6f * scale, winSize.Y - bubbleH - 10f * scale);

            var tentative = new Rect2(bx, by, bubbleW, bubbleH);
            if (hudRect.Size.X > 1f && tentative.Intersects(hudRect.Grow(4f * scale)))
            {
                float shiftedX = hudRect.End.X + 12f * scale;
                if (shiftedX + bubbleW <= winSize.X - 8f * scale)
                    bx = shiftedX;
            }
        }

        _bubblePanel.Position = new Vector2(Mathf.Round(bx), Mathf.Round(by));
        _bubblePanel.Size = new Vector2(Mathf.Round(bubbleW), Mathf.Round(bubbleH));
        _bubblePanel.Modulate = new Color(1f, 1f, 1f, alpha);
    }

    private void OnBubbleGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Left)
        {
            AcceptEvent();
            AdvanceRequested?.Invoke();
        }
        else if (mb.ButtonIndex == MouseButton.Right)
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
