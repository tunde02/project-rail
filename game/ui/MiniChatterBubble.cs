using System;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 승무원·태엽 소녀 자율 미니 잡담 말풍선 Control 장면(COMPANION_CONTENT_TECH.md 2.3절).
/// - 완전 클릭 투과(MouseFilter=Ignore, FocusMode=None)로 작업 및 뒤쪽 앱을 방해하지 않는다.
/// - fixed-canvas 일반 뷰(18% 높이) 잘림 방지: 열차 위 여백이 부족하면 열차 옆 여유 공간에 배치하고
///   항상 현재 노출 영역(0..winSize) 안으로 클램프한다(교차 검토 #9).
/// </summary>
public partial class MiniChatterBubble : Control
{
    private PanelContainer? _panel;
    private HBoxContainer? _hbox;
    private PanelContainer? _portraitFrame;
    private TextureRect? _portraitRect;
    private VBoxContainer? _textVBox;
    private Label? _speakerLabel;
    private Label? _bodyLabel;

    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _portraitStyle;
    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _panel = GetNodeOrNull<PanelContainer>("BubblePanel");
        _hbox = GetNodeOrNull<HBoxContainer>("BubblePanel/HBox");
        _portraitFrame = GetNodeOrNull<PanelContainer>("BubblePanel/HBox/PortraitFrame");
        _portraitRect = GetNodeOrNull<TextureRect>("BubblePanel/HBox/PortraitFrame/PortraitRect");
        _textVBox = GetNodeOrNull<VBoxContainer>("BubblePanel/HBox/TextVBox");
        _speakerLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/SpeakerLabel");
        _bodyLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/BodyLabel");

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_portraitRect is not null) _portraitRect.Texture = null;
        _panelStyle?.Dispose(); _panelStyle = null;
        _portraitStyle?.Dispose(); _portraitStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int bw = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        _panelStyle?.Dispose();
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.08f, 0.14f, 0.88f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 8f * scale,
            ContentMarginRight = 9f * scale,
            ContentMarginTop = 5f * scale,
            ContentMarginBottom = 5f * scale,
            ShadowColor = new Color(0f, 0f, 0f, 0.30f),
            ShadowSize = Math.Max(2, Mathf.RoundToInt(3f * scale)),
        };
        _panel?.AddThemeStyleboxOverride("panel", _panelStyle);

        _portraitStyle?.Dispose();
        _portraitStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.96f),
            BorderColor = UiStyle.BrassDim,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 1f * scale,
            ContentMarginRight = 1f * scale,
            ContentMarginTop = 1f * scale,
            ContentMarginBottom = 1f * scale,
        };
        _portraitFrame?.AddThemeStyleboxOverride("panel", _portraitStyle);

        _hbox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(7f * scale)));
        _textVBox?.AddThemeConstantOverride("separation", Math.Max(1, Mathf.RoundToInt(2f * scale)));

        if (_speakerLabel is not null)
            _speakerLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.5f, scale, 8));
        if (_bodyLabel is not null)
        {
            _bodyLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _bodyLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
    }

    public void UpdateState(
        AmbientChatterScheduler scheduler,
        Vector2 winSize,
        Rect2 trainBounds,
        Rect2 hudRect,
        Rect2 focusChipRect,
        float scale)
    {
        if (!scheduler.IsActive || scheduler.ActiveLine is not { } line || _panel is null)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = winSize;

        float alpha = scheduler.FadeAlpha;
        Modulate = new Color(1f, 1f, 1f, alpha);

        Color speakerCol = UiStyle.SpeakerColor(line.Speaker);
        if (_speakerLabel is not null)
        {
            _speakerLabel.Text = UiStyle.FormatSpeakerName(line);
            _speakerLabel.AddThemeColorOverride("font_color", speakerCol);
        }
        if (_bodyLabel is not null)
            _bodyLabel.Text = line.Text;

        float portraitPx = Mathf.Round(Mathf.Clamp(30f * scale, 24f, 44f));
        Texture2D? portrait = ArtAssets.LoadPortrait(line.Speaker, line.Mood, line.SpeakerName, line.PortraitKey);
        if (_portraitFrame is not null && _portraitRect is not null)
        {
            _portraitFrame.Visible = portrait is not null;
            if (portrait is not null)
            {
                _portraitRect.Texture = portrait;
                _portraitRect.CustomMinimumSize = new Vector2(portraitPx, portraitPx);
                if (_portraitStyle is not null)
                    _portraitStyle.BorderColor = speakerCol;
            }
        }
        if (_panelStyle is not null)
        {
            Color border = speakerCol;
            border.A = 0.85f;
            _panelStyle.BorderColor = border;
        }

        float margin = 8f * scale;
        float maxW = Mathf.Clamp(winSize.X * 0.36f, 220f * scale, 360f * scale);
        maxW = Mathf.Min(maxW, MathF.Max(160f * scale, winSize.X - margin * 2f));

        _panel.Size = new Vector2(Mathf.Round(maxW), 0f);
        Vector2 minSz = _panel.GetCombinedMinimumSize();
        float bubbleW = Mathf.Min(maxW, MathF.Max(170f * scale, minSz.X));
        float bubbleH = Mathf.Min(MathF.Max(44f * scale, minSz.Y), MathF.Max(44f * scale, winSize.Y - margin * 2f));

        // 1차 목표: 열차 앞~중앙 위쪽
        float bx;
        float by;
        if (trainBounds.Size.X > 1f)
        {
            bx = trainBounds.Position.X + trainBounds.Size.X * 0.58f - bubbleW * 0.5f;
            by = trainBounds.Position.Y - bubbleH - 8f * scale;

            // 일반 뷰(18% 높이) 등에서 열차 위 여백이 부족하면 열차 오른쪽 앞 여백에 배치
            if (by < margin)
            {
                float rightCandidateX = trainBounds.End.X + 12f * scale;
                if (rightCandidateX + bubbleW + margin <= winSize.X)
                {
                    bx = rightCandidateX;
                    by = Mathf.Clamp(trainBounds.Position.Y - 4f * scale, margin, MathF.Max(margin, winSize.Y - bubbleH - margin));
                }
                else
                {
                    // 오른쪽 공간도 좁으면 상단 여백에 붙이되 노출 영역 안으로 클램프
                    by = margin;
                }
            }
        }
        else
        {
            bx = winSize.X - bubbleW - 14f * scale;
            by = margin;
        }

        // HUD·집중 칩과 겹치면 살짝 회피
        var candidate = new Rect2(bx, by, bubbleW, bubbleH);
        if (hudRect.Size.X > 1f && candidate.Intersects(hudRect))
        {
            float afterHudX = hudRect.End.X + 10f * scale;
            if (afterHudX + bubbleW + margin <= winSize.X)
                bx = afterHudX;
        }
        candidate = new Rect2(bx, by, bubbleW, bubbleH);
        if (focusChipRect.Size.X > 1f && candidate.Intersects(focusChipRect))
        {
            float belowChipY = focusChipRect.End.Y + 6f * scale;
            if (belowChipY + bubbleH + margin <= winSize.Y)
                by = belowChipY;
            else if (focusChipRect.Position.X - bubbleW - 8f * scale >= margin)
                bx = focusChipRect.Position.X - bubbleW - 8f * scale;
        }

        // 최종 노출 영역 클램프(교차 검토 #9)
        float maxX = MathF.Max(margin, winSize.X - bubbleW - margin);
        float maxY = MathF.Max(margin, winSize.Y - bubbleH - margin);
        bx = Mathf.Clamp(bx, margin, maxX);
        by = Mathf.Clamp(by, margin, maxY);

        _panel.Position = new Vector2(Mathf.Round(bx), Mathf.Round(by));
        _panel.Size = new Vector2(Mathf.Round(bubbleW), Mathf.Round(bubbleH));
    }
}
