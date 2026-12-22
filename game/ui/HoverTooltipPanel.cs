using System;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 공통 호버 툴팁 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-07).
/// PanelContainer 자동 크기 + 창 경계 반전/클램핑 + MouseFilter=Ignore(클릭 방해 0).
/// </summary>
public partial class HoverTooltipPanel : Control
{
    private const float MaxWidthDp = 320f;

    private PanelContainer? _box;
    private VBoxContainer? _vbox;
    private HBoxContainer? _headerRow;
    private Label? _titleLabel;
    private Label? _tagLabel;
    private ColorRect? _sep1;
    private Label? _bodyLabel;
    private Label? _metaLabel;
    private ColorRect? _sep2;
    private Label? _liveLabel;

    private StyleBoxFlat? _boxStyle;
    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _box = GetNodeOrNull<PanelContainer>("Box");
        _vbox = GetNodeOrNull<VBoxContainer>("Box/VBox");
        _headerRow = GetNodeOrNull<HBoxContainer>("Box/VBox/HeaderRow");
        _titleLabel = GetNodeOrNull<Label>("Box/VBox/HeaderRow/TitleLabel");
        _tagLabel = GetNodeOrNull<Label>("Box/VBox/HeaderRow/TagLabel");
        _sep1 = GetNodeOrNull<ColorRect>("Box/VBox/Sep1");
        _bodyLabel = GetNodeOrNull<Label>("Box/VBox/BodyLabel");
        _metaLabel = GetNodeOrNull<Label>("Box/VBox/MetaLabel");
        _sep2 = GetNodeOrNull<ColorRect>("Box/VBox/Sep2");
        _liveLabel = GetNodeOrNull<Label>("Box/VBox/LiveLabel");

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        _boxStyle?.Dispose();
        _boxStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int bw = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        _boxStyle?.Dispose();
        _boxStyle = new StyleBoxFlat
        {
            BgColor = new Color(UiStyle.PanelBg.R, UiStyle.PanelBg.G, UiStyle.PanelBg.B, 1.0f),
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
            ShadowSize = Math.Max(2, Mathf.RoundToInt(3f * scale)),
        };
        _box?.AddThemeStyleboxOverride("panel", _boxStyle);

        _vbox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _headerRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(10f * scale)));

        int titleFs = UiStyle.FontPx(11f, scale);
        int tagFs = UiStyle.FontPx(9.5f, scale);
        int bodyFs = UiStyle.FontPx(9.5f, scale);
        int metaFs = UiStyle.FontPx(9.5f, scale);

        if (_titleLabel is not null)
        {
            _titleLabel.AddThemeFontSizeOverride("font_size", titleFs);
            _titleLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }
        if (_tagLabel is not null)
        {
            _tagLabel.AddThemeFontSizeOverride("font_size", tagFs);
            _tagLabel.AddThemeColorOverride("font_color", UiStyle.TextMuted);
        }
        if (_sep1 is not null)
        {
            _sep1.Color = UiStyle.BrassDim;
            _sep1.CustomMinimumSize = new Vector2(0f, MathF.Max(1f, 1f * scale));
        }
        if (_bodyLabel is not null)
        {
            _bodyLabel.AddThemeFontSizeOverride("font_size", bodyFs);
            _bodyLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_metaLabel is not null)
        {
            _metaLabel.AddThemeFontSizeOverride("font_size", metaFs);
            _metaLabel.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
        }
        if (_sep2 is not null)
        {
            _sep2.Color = new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.30f);
            _sep2.CustomMinimumSize = new Vector2(0f, MathF.Max(1f, 1f * scale));
        }
        if (_liveLabel is not null)
        {
            _liveLabel.AddThemeFontSizeOverride("font_size", metaFs);
            _liveLabel.AddThemeColorOverride("font_color", UiStyle.SuccessMint);
        }
    }

    public void UpdateState(HoverTooltip tooltip, Vector2 overlayPos, Vector2 overlaySize, float scale)
    {
        if (!tooltip.IsVisible || _box is null || overlaySize.X < 40f || overlaySize.Y < 40f)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = overlayPos;
        Size = overlaySize;
        Vector2 winSize = overlaySize;

        var c = tooltip.Content;
        if (_titleLabel is not null) _titleLabel.Text = c.Title;
        if (_tagLabel is not null)
        {
            _tagLabel.Visible = !string.IsNullOrEmpty(c.Tag);
            _tagLabel.Text = c.Tag;
        }
        bool hasBody = !string.IsNullOrWhiteSpace(c.Body);
        if (_bodyLabel is not null)
        {
            _bodyLabel.Visible = hasBody;
            _bodyLabel.Text = c.Body ?? string.Empty;
        }
        if (_sep1 is not null) _sep1.Visible = hasBody || !string.IsNullOrWhiteSpace(c.LiveLine);
        if (_metaLabel is not null)
        {
            _metaLabel.Visible = false;
        }
        bool hasLive = !string.IsNullOrWhiteSpace(c.LiveLine);
        if (_sep2 is not null) _sep2.Visible = hasLive;
        if (_liveLabel is not null)
        {
            _liveLabel.Visible = hasLive;
            _liveLabel.Text = c.LiveLine ?? string.Empty;
        }

        float maxBoxW = MathF.Min(MaxWidthDp * scale, winSize.X - 16f * scale);
        float innerW = MathF.Max(140f * scale, maxBoxW - 24f * scale);
        if (_titleLabel is not null) _titleLabel.ClipText = true;
        if (_tagLabel is not null) _tagLabel.ClipText = true;
        if (_bodyLabel is not null) _bodyLabel.CustomMinimumSize = new Vector2(innerW, 0f);
        if (_metaLabel is not null) _metaLabel.CustomMinimumSize = new Vector2(innerW, 0f);
        if (_liveLabel is not null) _liveLabel.CustomMinimumSize = new Vector2(innerW, 0f);

        float margin = 6f * scale;
        float maxBoxH = MathF.Max(64f * scale, winSize.Y - margin * 2f);

        _box.ResetSize();
        Vector2 sz = _box.GetCombinedMinimumSize();
        float boxW = MathF.Min(maxBoxW, MathF.Max(180f * scale, sz.X));
        _box.Size = new Vector2(boxW, 0f);
        float boxH = MathF.Max(sz.Y, _box.GetCombinedMinimumSize().Y);

        // 창 높이가 좁아 툴팁이 밖으로 잘리면 Meta → Live 순으로 축약해 창 안에 맞춘다(교차 검토 3-1).
        if (boxH > maxBoxH && _metaLabel is { Visible: true })
        {
            _metaLabel.Visible = false;
            _box.ResetSize();
            _box.Size = new Vector2(boxW, 0f);
            boxH = _box.GetCombinedMinimumSize().Y;
        }
        if (boxH > maxBoxH && _liveLabel is { Visible: true })
        {
            _liveLabel.Visible = false;
            if (_sep2 is not null) _sep2.Visible = false;
            _box.ResetSize();
            _box.Size = new Vector2(boxW, 0f);
            boxH = _box.GetCombinedMinimumSize().Y;
        }

        float offX = 14f * scale;
        float offY = 16f * scale;
        Vector2 cursor = tooltip.CursorPos - overlayPos;

        float x = cursor.X + offX;
        if (x + boxW > winSize.X - margin)
            x = cursor.X - offX - boxW;
        x = Mathf.Clamp(x, margin, MathF.Max(margin, winSize.X - boxW - margin));

        float y = cursor.Y + offY;
        if (y + boxH > winSize.Y - margin)
            y = cursor.Y - offY - boxH;
        y = Mathf.Clamp(y, margin, MathF.Max(margin, winSize.Y - boxH - margin));

        _box.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
        _box.Size = new Vector2(Mathf.Round(boxW), Mathf.Round(boxH));
    }
}
