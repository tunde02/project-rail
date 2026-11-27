using System;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3D 첫 Control 장면: 밤사이(오프라인) 정산 비모달 배지(docs/PHASE3D_TECH.md 4.6절).
/// - AppliedSeconds >= 300(5분) 이상일 때만 표시, [받기] 클릭 시 자동 수령 후 닫힘.
/// - 모든 Control은 FocusMode = None(NOACTIVATE 창에서 키보드 포커스를 빼앗지 않음).
/// - _scale 변경 시 ApplyScale(scale)로 글꼴·여백·테두리를 동적 재계산한다.
/// </summary>
public partial class OfflineReportBadge : PanelContainer
{
    public event Action? ClaimRequested;

    private Label? _titleLabel;
    private Label? _summaryLabel;
    private Button? _claimButton;
    private float _appliedScale = -1f;
    private double _lastSeconds = -1.0;
    private double _lastFuel = -1.0;
    private double _lastGears = -1.0;
    private double _lastCoins = -1.0;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Stop;

        _titleLabel = GetNodeOrNull<Label>("VBox/TitleLabel");
        _summaryLabel = GetNodeOrNull<Label>("VBox/SummaryLabel");
        _claimButton = GetNodeOrNull<Button>("VBox/ClaimButton");

        if (_claimButton is not null)
        {
            _claimButton.FocusMode = FocusModeEnum.None;
            _claimButton.Pressed += OnClaimPressed;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_claimButton is not null)
            _claimButton.Pressed -= OnClaimPressed;
    }

    public void ShowReport(double appliedSeconds, double fuelProduced, double gearsProduced, double coinsProduced = 0.0)
    {
        bool unchanged = Visible
            && Math.Abs(appliedSeconds - _lastSeconds) < 0.5
            && Math.Abs(fuelProduced - _lastFuel) < 0.05
            && Math.Abs(gearsProduced - _lastGears) < 0.05
            && Math.Abs(coinsProduced - _lastCoins) < 0.5;
        if (unchanged) return;

        _lastSeconds = appliedSeconds;
        _lastFuel = fuelProduced;
        _lastGears = gearsProduced;
        _lastCoins = coinsProduced;

        if (_titleLabel is not null)
            _titleLabel.Text = $"🌙 밤사이 정산 ({UiStyle.FormatElapsed(appliedSeconds)})";
        if (_summaryLabel is not null)
            _summaryLabel.Text = coinsProduced > 0.5
                ? $"금화 +{coinsProduced:N0}G  ·  연료 +{fuelProduced:0.0}  ·  톱니 +{gearsProduced:0.0}"
                : $"연료 +{fuelProduced:0.0}  ·  톱니 +{gearsProduced:0.0}";
        Visible = true;
        ResetSize();
    }

    public void HideReport()
    {
        Visible = false;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.11f, 0.15f, 0.96f),
            BorderColor = UiStyle.SuccessMint,
            BorderWidthLeft = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            BorderWidthRight = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            BorderWidthTop = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            BorderWidthBottom = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 7f * scale,
            ContentMarginBottom = 7f * scale,
            CornerRadiusTopLeft = Math.Max(2, Mathf.RoundToInt(3f * scale)),
            CornerRadiusTopRight = Math.Max(2, Mathf.RoundToInt(3f * scale)),
            CornerRadiusBottomLeft = Math.Max(2, Mathf.RoundToInt(3f * scale)),
            CornerRadiusBottomRight = Math.Max(2, Mathf.RoundToInt(3f * scale)),
        };
        AddThemeStyleboxOverride("panel", panelStyle);

        if (_titleLabel is not null)
        {
            _titleLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _titleLabel.AddThemeColorOverride("font_color", UiStyle.SuccessMint);
        }

        if (_summaryLabel is not null)
        {
            _summaryLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.5f, scale, 7));
            _summaryLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }

        if (_claimButton is not null)
        {
            _claimButton.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 7));
            _claimButton.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _claimButton.AddThemeColorOverride("font_hover_color", UiStyle.BrassBright);
            _claimButton.CustomMinimumSize = new Vector2(80f * scale, 22f * scale);

            var normal = new StyleBoxFlat
            {
                BgColor = new Color(0.18f, 0.24f, 0.28f, 0.96f),
                BorderColor = UiStyle.SuccessMint,
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                ContentMarginLeft = 8f * scale,
                ContentMarginRight = 8f * scale,
                ContentMarginTop = 3f * scale,
                ContentMarginBottom = 3f * scale,
            };
            var hover = new StyleBoxFlat
            {
                BgColor = new Color(0.24f, 0.34f, 0.38f, 0.98f),
                BorderColor = UiStyle.BrassBright,
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                ContentMarginLeft = 8f * scale,
                ContentMarginRight = 8f * scale,
                ContentMarginTop = 3f * scale,
                ContentMarginBottom = 3f * scale,
            };
            _claimButton.AddThemeStyleboxOverride("normal", normal);
            _claimButton.AddThemeStyleboxOverride("hover", hover);
            _claimButton.AddThemeStyleboxOverride("pressed", hover);
        }

        ResetSize();
    }

    private void OnClaimPressed()
    {
        ClaimRequested?.Invoke();
    }
}
