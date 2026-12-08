using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 스토리 대화 전용 대형 패널 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-05 + 2026-11-28 오너 결정 A안).
/// - 창 리사이즈(확대 뷰 강제) 없이 현재 창 우측 하단(또는 여유 공간)에 가로형 대형 대화 카드를 도킹해
///   화자 초상화(최대 100×100dp, 낮은 창에서는 높이에 맞춰 72~96dp 자동 조절)를 선명하게 보여 준다.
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

    public Rect2 BubbleRect =>
        Visible && _bubblePanel is { Visible: true }
            ? new Rect2(_bubblePanel.Position, _bubblePanel.Size)
            : new Rect2();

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

        int bw = Math.Max(1, Mathf.RoundToInt(2f * scale));
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.08f, 0.14f, 0.95f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 12f * scale,
            ContentMarginRight = 12f * scale,
            ContentMarginTop = 9f * scale,
            ContentMarginBottom = 9f * scale,
            ShadowColor = new Color(0f, 0f, 0f, 0.42f),
            ShadowSize = Math.Max(3, Mathf.RoundToInt(5f * scale)),
        };
        _bubblePanel?.AddThemeStyleboxOverride("panel", _panelStyle);

        _portraitStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.98f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 2f * scale,
            ContentMarginRight = 2f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        _portraitFrame?.AddThemeStyleboxOverride("panel", _portraitStyle);

        _hbox?.AddThemeConstantOverride("separation", Math.Max(6, Mathf.RoundToInt(12f * scale)));
        _textVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));

        if (_headerLabel is not null)
            _headerLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 9));
        if (_bodyLabel is not null)
        {
            _bodyLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(11.5f, scale, 10));
            _bodyLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_hintLabel is not null)
        {
            _hintLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8));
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

        bool isCasualChat = current.Presentation == DialoguePresentation.Ambient && current.Kind == NarrativeKind.Bubble;
        string kindTag = isCasualChat ? "[일상 대화]" : $"[{UiStyle.NarrativeKindLabel(current.Kind)}]";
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

        // A안: 창 높이에 맞춰 초상화 크기를 최대한 크게(일반 1080p 100dp, 720p·125% 76~88dp) 확보
        float margin = 12f * scale;
        float maxPanelH = Mathf.Max(92f * scale, winSize.Y - margin * 2f);
        float portraitPx = Mathf.Round(Mathf.Clamp(maxPanelH - 28f * scale, 68f * scale, 104f * scale));

        Texture2D? portrait = ArtAssets.LoadPortrait(line.Speaker, line.Mood, line.SpeakerName, line.PortraitKey);
        if (_portraitFrame is not null && _portraitRect is not null)
        {
            _portraitFrame.Visible = portrait is not null;
            if (portrait is not null)
            {
                _portraitRect.Texture = portrait;
                _portraitRect.CustomMinimumSize = new Vector2(portraitPx, portraitPx);
                if (_portraitStyle is not null)
                    _portraitStyle.BorderColor = UiStyle.SpeakerColor(line.Speaker);
            }
        }

        if (_panelStyle is not null)
        {
            Color border = UiStyle.NarrativeKindColor(current.Kind);
            border.A = 0.90f;
            _panelStyle.BorderColor = border;
        }

        if (_bubblePanel is null)
        {
            Visible = false;
            return;
        }

        bool hudHiddenPanel = panelCoversCenter && hudRect.Size.X <= 1f && expandedRect.Size.X > 1f;
        float panelRightSpace = hudHiddenPanel ? (winSize.X - expandedRect.End.X - 24f * scale) : 0f;
        bool useRightOfPanel = hudHiddenPanel && panelRightSpace >= 320f * scale;

        float maxBubbleW;
        if (hudHiddenPanel)
        {
            maxBubbleW = useRightOfPanel
                ? Mathf.Clamp(panelRightSpace, 320f * scale, 560f * scale)
                : Mathf.Clamp(expandedRect.Size.X - 24f * scale, 280f * scale, 560f * scale);
        }
        else if (hudRect.Size.X > 1f)
        {
            // 일반 뷰(18% 바): 좌측 CompactHud와 겹치지 않는 우측 공간에 가로형 대형 대화 패널 배치
            float rightAvail = winSize.X - hudRect.End.X - 28f * scale;
            maxBubbleW = rightAvail >= 320f * scale
                ? Mathf.Clamp(rightAvail, 320f * scale, 560f * scale)
                : Mathf.Min(winSize.X - 24f * scale, 520f * scale);
        }
        else
        {
            maxBubbleW = Mathf.Min(winSize.X - 32f * scale, 560f * scale);
        }

        float bubbleW = Mathf.Clamp(540f * scale, Mathf.Min(320f * scale, maxBubbleW), maxBubbleW);
        // 폭 확정 후 autowrap 3줄 이상 긴 대사가 아래로 넘치지 않도록 최소 높이를 반영한다(교차 검토 3-3).
        _bubblePanel.Size = new Vector2(Mathf.Round(bubbleW), 0f);
        float minNeededH = _bubblePanel.GetCombinedMinimumSize().Y;
        float bubbleH = Mathf.Clamp(MathF.Max(portraitPx + 26f * scale, minNeededH), 104f * scale, maxPanelH);

        float bx;
        float by;
        if (hudHiddenPanel)
        {
            if (useRightOfPanel)
            {
                bx = Mathf.Clamp(winSize.X - bubbleW - 14f * scale, expandedRect.End.X + 12f * scale, winSize.X - bubbleW - 10f * scale);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 40f * scale, 8f * scale, winSize.Y - bubbleH - 8f * scale);
            }
            else
            {
                bx = Mathf.Clamp(expandedRect.GetCenter().X - bubbleW * 0.5f, expandedRect.Position.X + 12f * scale, expandedRect.End.X - bubbleW - 12f * scale);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 12f * scale, expandedRect.Position.Y + 44f * scale, winSize.Y - bubbleH - 8f * scale);
            }
        }
        else
        {
            // 일반 뷰·순수 외부 뷰: 창 우측 하단에 안정적으로 도킹 (창 리사이즈 0, 초상화 100dp 선명 표시)
            bx = Mathf.Clamp(winSize.X - bubbleW - 16f * scale, 12f * scale, winSize.X - bubbleW - 10f * scale);
            by = Mathf.Clamp(winSize.Y - bubbleH - 12f * scale, 8f * scale, winSize.Y - bubbleH - 8f * scale);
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
            AudioController.TryPlaySfx("page_turn");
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
