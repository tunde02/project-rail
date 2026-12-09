using System;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// V2 최소화 뷰(208×64dp) Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-01 완료).
/// - 좌측: 4구역 버프 세로 막대 + 긴급 알림 시 "새 대화"/"새 장면" 라벨.
/// - 우측: 다음 역 진행 막대 + 상태/퍼센트 + 도트 아이콘(coin/gear/fuel PNG) 기반 자원 현황.
/// - 모든 노드는 FocusMode=None, MouseFilter=Ignore로 두어 드래그·좌클릭·우클릭·휠클릭과 Win32 클릭 투과가 Main에서 그대로 동작한다.
/// </summary>
public partial class MiniTabPanel : Control
{
    private PanelContainer? _bgPanel;
    private HBoxContainer? _hbox;
    private VBoxContainer? _leftBox;
    private HBoxContainer? _buffRow;
    private readonly ProgressBar?[] _buffBars = new ProgressBar?[4];
    private Label? _alertLabel;
    private ColorRect? _sep;
    private VBoxContainer? _rightBox;
    private HBoxContainer? _topRow;
    private ProgressBar? _legBar;
    private Label? _legLabel;
    private Control? _badgeSpacer;
    private HBoxContainer? _resRow;
    private TextureRect? _coinIcon;
    private Label? _coinsLabel;
    private TextureRect? _gearIcon;
    private Label? _gearsLabel;
    private TextureRect? _fuelIcon;
    private Label? _fuelLabel;
    private PanelContainer? _badgeDot;
    private Label? _badgeLabel;

    private StyleBoxFlat? _bgStyle;
    private StyleBoxFlat? _legFillStyle;
    private StyleBoxFlat? _badgeUrgentStyle;
    private StyleBoxFlat? _badgePassiveStyle;
    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bgPanel = GetNodeOrNull<PanelContainer>("BgPanel");
        _hbox = GetNodeOrNull<HBoxContainer>("BgPanel/HBox");
        _leftBox = GetNodeOrNull<VBoxContainer>("BgPanel/HBox/LeftBox");
        _buffRow = GetNodeOrNull<HBoxContainer>("BgPanel/HBox/LeftBox/BuffRow");
        for (int i = 0; i < 4; i++)
            _buffBars[i] = GetNodeOrNull<ProgressBar>($"BgPanel/HBox/LeftBox/BuffRow/Buff{i}");
        _alertLabel = GetNodeOrNull<Label>("BgPanel/HBox/LeftBox/AlertLabel");
        _sep = GetNodeOrNull<ColorRect>("BgPanel/HBox/Sep");
        _rightBox = GetNodeOrNull<VBoxContainer>("BgPanel/HBox/RightBox");
        _topRow = GetNodeOrNull<HBoxContainer>("BgPanel/HBox/RightBox/TopRow");
        _legBar = GetNodeOrNull<ProgressBar>("BgPanel/HBox/RightBox/TopRow/LegBar");
        _legLabel = GetNodeOrNull<Label>("BgPanel/HBox/RightBox/TopRow/LegLabel");
        _badgeSpacer = GetNodeOrNull<Control>("BgPanel/HBox/RightBox/TopRow/BadgeSpacer");
        _resRow = GetNodeOrNull<HBoxContainer>("BgPanel/HBox/RightBox/ResRow");
        _coinIcon = GetNodeOrNull<TextureRect>("BgPanel/HBox/RightBox/ResRow/CoinIcon");
        _coinsLabel = GetNodeOrNull<Label>("BgPanel/HBox/RightBox/ResRow/CoinsLabel");
        _gearIcon = GetNodeOrNull<TextureRect>("BgPanel/HBox/RightBox/ResRow/GearIcon");
        _gearsLabel = GetNodeOrNull<Label>("BgPanel/HBox/RightBox/ResRow/GearsLabel");
        _fuelIcon = GetNodeOrNull<TextureRect>("BgPanel/HBox/RightBox/ResRow/FuelIcon");
        _fuelLabel = GetNodeOrNull<Label>("BgPanel/HBox/RightBox/ResRow/FuelLabel");
        _badgeDot = GetNodeOrNull<PanelContainer>("BadgeDot");
        _badgeLabel = GetNodeOrNull<Label>("BadgeDot/BadgeLabel");

        if (_coinIcon is not null) _coinIcon.Texture = ArtAssets.LoadIcon("coin");
        if (_gearIcon is not null) _gearIcon.Texture = ArtAssets.LoadIcon("gear");
        if (_fuelIcon is not null) _fuelIcon.Texture = ArtAssets.LoadIcon("fuel");

        Visible = false;
        ApplyScale(1f);
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int borderW = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int fs = UiStyle.FontPx(8.5f, scale, 7);

        if (_bgPanel is not null)
        {
            _bgStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.10f, 0.09f, 0.14f, 0.94f),
                BorderColor = UiStyle.Brass,
                BorderWidthLeft = borderW,
                BorderWidthRight = borderW,
                BorderWidthTop = borderW,
                BorderWidthBottom = borderW,
                ContentMarginLeft = 6f * scale,
                ContentMarginRight = 6f * scale,
                ContentMarginTop = 5f * scale,
                ContentMarginBottom = 5f * scale,
            };
            _bgPanel.AddThemeStyleboxOverride("panel", _bgStyle);
        }

        _hbox?.AddThemeConstantOverride("separation", Mathf.RoundToInt(6f * scale));
        _leftBox?.AddThemeConstantOverride("separation", Math.Max(1, Mathf.RoundToInt(2f * scale)));
        if (_leftBox is not null)
            _leftBox.CustomMinimumSize = new Vector2(46f * scale, 0f);
        _buffRow?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(3f * scale)));

        for (int i = 0; i < 4; i++)
        {
            var bar = _buffBars[i];
            if (bar is null) continue;
            bar.CustomMinimumSize = new Vector2(Math.Max(5f, 8f * scale), Math.Max(14f, 20f * scale));
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat
            {
                BgColor = new Color(0.18f, 0.16f, 0.24f, 0.95f),
            });
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
            {
                BgColor = UiStyle.ZoneAccent((ZoneType)i),
            });
        }

        if (_alertLabel is not null)
        {
            _alertLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(7.5f, scale, 6));
            _alertLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }

        if (_sep is not null)
        {
            _sep.Color = new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.35f);
            _sep.CustomMinimumSize = new Vector2(Math.Max(1f, 1f * scale), 0f);
        }

        _rightBox?.AddThemeConstantOverride("separation", Mathf.RoundToInt(4f * scale));
        _topRow?.AddThemeConstantOverride("separation", Mathf.RoundToInt(4f * scale));
        _resRow?.AddThemeConstantOverride("separation", Mathf.RoundToInt(3f * scale));

        if (_legBar is not null)
        {
            _legBar.CustomMinimumSize = new Vector2(40f * scale, Math.Max(6f, 7f * scale));
            _legBar.AddThemeStyleboxOverride("background", new StyleBoxFlat
            {
                BgColor = new Color(0.18f, 0.16f, 0.24f, 0.95f),
                BorderColor = new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.65f),
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
            });
            _legFillStyle = new StyleBoxFlat { BgColor = UiStyle.Brass };
            _legBar.AddThemeStyleboxOverride("fill", _legFillStyle);
        }

        if (_badgeSpacer is not null)
            _badgeSpacer.CustomMinimumSize = new Vector2(14f * scale, 1f);

        Vector2 iconSize = new(Math.Max(12f, 14f * scale), Math.Max(12f, 14f * scale));
        foreach (var icon in new[] { _coinIcon, _gearIcon, _fuelIcon })
        {
            if (icon is not null)
                icon.CustomMinimumSize = iconSize;
        }

        void StyleLabel(Label? lbl, Color col)
        {
            if (lbl is null) return;
            lbl.AddThemeFontSizeOverride("font_size", fs);
            lbl.AddThemeColorOverride("font_color", col);
        }

        StyleLabel(_legLabel, UiStyle.TextPrimary);
        StyleLabel(_coinsLabel, UiStyle.BrassBright);
        StyleLabel(_gearsLabel, UiStyle.ZoneAccent(ZoneType.Workshop));
        StyleLabel(_fuelLabel, UiStyle.ZoneAccent(ZoneType.Fuel));

        int r = Math.Max(7, Mathf.RoundToInt(8.5f * scale));
        _badgeUrgentStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.UnreadDot,
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = r,
            CornerRadiusTopRight = r,
            CornerRadiusBottomLeft = r,
            CornerRadiusBottomRight = r,
            ContentMarginLeft = 3f * scale,
            ContentMarginRight = 3f * scale,
        };
        _badgePassiveStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.AlertAmber,
            CornerRadiusTopLeft = r,
            CornerRadiusTopRight = r,
            CornerRadiusBottomLeft = r,
            CornerRadiusBottomRight = r,
            ContentMarginLeft = 2f * scale,
            ContentMarginRight = 2f * scale,
        };
        if (_badgeDot is not null)
            _badgeDot.CustomMinimumSize = new Vector2(r * 2f, r * 2f);
        if (_badgeLabel is not null)
        {
            _badgeLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(7.5f, scale, 6));
            _badgeLabel.AddThemeColorOverride("font_color", new Color(0.08f, 0.06f, 0.10f));
        }
    }

    public void UpdateState(
        Vector2 winSize,
        float scale,
        TrainSimulation sim,
        BuffSet buffs,
        double now,
        bool hovered,
        int pendingDialogue,
        int pendingCutscenes,
        int passiveCount,
        int questAlertCount = 0)
    {
        ApplyScale(scale);
        Position = Vector2.Zero;
        Size = winSize;
        if (_bgPanel is not null)
        {
            _bgPanel.Position = Vector2.Zero;
            _bgPanel.Size = winSize;
        }

        bool urgentAlert = pendingDialogue > 0 || pendingCutscenes > 0;
        bool hasAnyBadge = urgentAlert || passiveCount > 0;

        if (_bgStyle is not null)
        {
            if (urgentAlert)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
                Color c = UiStyle.Brass.Lerp(UiStyle.BrassBright, hovered ? 1f : pulse);
                c.A = hovered ? 1f : (0.65f + 0.35f * pulse);
                _bgStyle.BorderColor = c;
            }
            else
            {
                _bgStyle.BorderColor = hovered ? UiStyle.BrassBright : UiStyle.Brass;
            }
        }

        for (int i = 0; i < 4; i++)
        {
            if (_buffBars[i] is { } bar)
                bar.Value = buffs[(KeyGroup)(i + 1)].Level(now);
        }

        if (_alertLabel is not null)
        {
            // 긴급 알림이 없을 때만 승객 의뢰 수를 보인다(passiveCount에는 Main이 이미 합산해 넘긴다).
            bool questAlert = !urgentAlert && questAlertCount > 0;
            _alertLabel.Visible = urgentAlert || questAlert;
            if (urgentAlert)
                _alertLabel.Text = pendingDialogue > 0 ? "새 대화" : "새 장면";
            else if (questAlert)
                _alertLabel.Text = $"의뢰 {questAlertCount}";
        }

        if (_badgeSpacer is not null)
            _badgeSpacer.Visible = hasAnyBadge;

        // 상단 행: 다음 역 진행 막대
        if (_legBar is not null && _legLabel is not null)
        {
            Color fillCol;
            Color txtCol = UiStyle.TextPrimary;
            switch (sim.MotionState)
            {
                case TrainMotionState.DockedAtStation:
                    _legBar.Value = 1.0;
                    _legLabel.Text = "정차";
                    fillCol = UiStyle.BrassBright;
                    break;
                case TrainMotionState.StayingAtStation:
                    _legBar.Value = 1.0;
                    _legLabel.Text = "머무름";
                    fillCol = UiStyle.BrassBright;
                    break;
                case TrainMotionState.StalledOutOfFuel:
                    _legBar.Value = sim.LegProgressRatio;
                    _legLabel.Text = "연료 부족";
                    fillCol = new Color(0.95f, 0.36f, 0.30f);
                    txtCol = new Color(1f, 0.45f, 0.38f);
                    break;
                default:
                    int pct = Mathf.Clamp(Mathf.RoundToInt((float)(sim.LegProgressRatio * 100.0)), 0, 100);
                    _legBar.Value = sim.LegProgressRatio;
                    _legLabel.Text = $"{pct}%";
                    fillCol = UiStyle.Brass;
                    break;
            }
            if (_legFillStyle is not null)
                _legFillStyle.BgColor = fillCol;
            _legLabel.AddThemeColorOverride("font_color", txtCol);
        }

        // 하단 행: 도트 아이콘 + 압축 자원 숫자
        if (_coinsLabel is not null)
            _coinsLabel.Text = ViewCycle.FormatCompactNumber(sim.Coins);
        if (_gearsLabel is not null)
            _gearsLabel.Text = ViewCycle.FormatCompactNumber(sim.Gears);
        if (_fuelLabel is not null)
        {
            int fuelPct = Mathf.Clamp(Mathf.RoundToInt((float)(sim.TankRatio * 100.0)), 0, 100);
            _fuelLabel.Text = $"{fuelPct}%";
            Color fuelCol = sim.MotionState == TrainMotionState.StalledOutOfFuel
                ? new Color(1f, 0.42f, 0.36f)
                : (sim.TankRatio < 0.20 ? UiStyle.AlertAmber : UiStyle.ZoneAccent(ZoneType.Fuel));
            _fuelLabel.AddThemeColorOverride("font_color", fuelCol);
        }

        // 우상단 알림 배지
        if (_badgeDot is not null)
        {
            _badgeDot.Visible = hasAnyBadge;
            if (hasAnyBadge)
            {
                int count = urgentAlert ? Math.Max(1, pendingDialogue + pendingCutscenes) : passiveCount;
                if (_badgeLabel is not null)
                    _badgeLabel.Text = count > 9 ? "9+" : count.ToString();
                var style = urgentAlert ? _badgeUrgentStyle : _badgePassiveStyle;
                if (style is not null)
                    _badgeDot.AddThemeStyleboxOverride("panel", style);
                Vector2 sz = _badgeDot.GetCombinedMinimumSize();
                _badgeDot.Position = new Vector2(winSize.X - sz.X - 3f * scale, 3f * scale);
                _badgeDot.Size = sz;
            }
        }
    }
}
