using System;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// V1 중간 뷰(480×160dp) 전용 Control 장면(UI-02 완료 + 2026-11-28 오너 피드백: 거리·버프·자원 현황 HUD).
/// - 배경 ExteriorView(2D) 위에 하단 고가선 띠(y ≈ 132..158dp)로 거리·버프·자원 현황 바를 표시해 열차·증기·역명판을 가리지 않는다.
/// - 기차 앞쪽 여백 말풍선 알림 버튼과 우상단 정적 알림 점(밤사이 정산·미확인 대사)을 Control 노드로 제공한다.
/// - 모든 Control은 FocusMode = None(NOACTIVATE 유지), 배경 영역은 MouseFilter = Ignore로 드래그·우클릭·휠클릭을 Main에 통과시킨다.
/// </summary>
public partial class MediumOverlay : Control
{
    public event Action? AlertBubblePressed;
    /// <summary>우상단 [의뢰 N] 배지 클릭(Main이 일반 뷰로 돌린 뒤 의뢰 팝업을 연다).</summary>
    public event Action? QuestBadgePressed;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _bottomHud;
    private HBoxContainer? _hbox;
    private HBoxContainer? _buffRow;
    private readonly ProgressBar?[] _buffBars = new ProgressBar?[4];
    private Label? _buffLabel;
    private ColorRect? _sep1;
    private ProgressBar? _legBar;
    private Label? _legLabel;
    private ColorRect? _sep2;
    private TextureRect? _coinIcon;
    private Label? _coinsLabel;
    private TextureRect? _gearIcon;
    private Label? _gearsLabel;
    private TextureRect? _fuelIcon;
    private Label? _fuelLabel;
    private Button? _alertButton;
    private PanelContainer? _passiveDot;
    private Label? _passiveLabel;

    private StyleBoxFlat? _legFillStyle;
    private StyleBoxFlat? _alertNormalStyle;
    private StyleBoxFlat? _alertHoverStyle;
    private Button? _questBadge;
    private StyleBoxFlat? _questBadgeStyle;
    private StyleBoxFlat? _questBadgeHoverStyle;
    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bottomHud = GetNodeOrNull<PanelContainer>("BottomHud");
        _hbox = GetNodeOrNull<HBoxContainer>("BottomHud/HBox");
        _buffRow = GetNodeOrNull<HBoxContainer>("BottomHud/HBox/BuffRow");
        for (int i = 0; i < 4; i++)
            _buffBars[i] = GetNodeOrNull<ProgressBar>($"BottomHud/HBox/BuffRow/Buff{i}");
        _buffLabel = GetNodeOrNull<Label>("BottomHud/HBox/BuffLabel");
        _sep1 = GetNodeOrNull<ColorRect>("BottomHud/HBox/Sep1");
        _legBar = GetNodeOrNull<ProgressBar>("BottomHud/HBox/LegProgressBar");
        _legLabel = GetNodeOrNull<Label>("BottomHud/HBox/LegProgressLabel");
        _sep2 = GetNodeOrNull<ColorRect>("BottomHud/HBox/Sep2");
        _coinIcon = GetNodeOrNull<TextureRect>("BottomHud/HBox/CoinIcon");
        _coinsLabel = GetNodeOrNull<Label>("BottomHud/HBox/CoinsLabel");
        _gearIcon = GetNodeOrNull<TextureRect>("BottomHud/HBox/GearIcon");
        _gearsLabel = GetNodeOrNull<Label>("BottomHud/HBox/GearsLabel");
        _fuelIcon = GetNodeOrNull<TextureRect>("BottomHud/HBox/FuelIcon");
        _fuelLabel = GetNodeOrNull<Label>("BottomHud/HBox/FuelLabel");
        _alertButton = GetNodeOrNull<Button>("AlertBubbleButton");
        _passiveDot = GetNodeOrNull<PanelContainer>("PassiveDot");
        _passiveLabel = GetNodeOrNull<Label>("PassiveDot/PassiveLabel");
        _questBadge = GetNodeOrNull<Button>("QuestBadgeButton");

        if (_coinIcon is not null) _coinIcon.Texture = ArtAssets.LoadIcon("coin");
        if (_gearIcon is not null) _gearIcon.Texture = ArtAssets.LoadIcon("gear");
        if (_fuelIcon is not null) _fuelIcon.Texture = ArtAssets.LoadIcon("fuel");

        if (_alertButton is not null)
        {
            _alertButton.FocusMode = FocusModeEnum.None;
            _alertButton.Pressed += OnAlertPressed;
            _alertButton.GuiInput += OnAlertGuiInput;
        }
        if (_questBadge is not null)
        {
            _questBadge.FocusMode = FocusModeEnum.None;
            _questBadge.Pressed += OnQuestBadgePressed;
            _questBadge.GuiInput += OnAlertGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_alertButton is not null)
        {
            _alertButton.Pressed -= OnAlertPressed;
            _alertButton.GuiInput -= OnAlertGuiInput;
        }
        if (_questBadge is not null)
        {
            _questBadge.Pressed -= OnQuestBadgePressed;
            _questBadge.GuiInput -= OnAlertGuiInput;
        }
        _questBadgeStyle?.Dispose();
        _questBadgeStyle = null;
        _questBadgeHoverStyle?.Dispose();
        _questBadgeHoverStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int fs = UiStyle.FontPx(8.5f, scale, 7);
        int borderW = Math.Max(1, Mathf.RoundToInt(1.2f * scale));

        if (_bottomHud is not null)
        {
            var barStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.08f, 0.07f, 0.12f, 0.88f),
                BorderColor = new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.72f),
                BorderWidthTop = borderW,
                ContentMarginLeft = 8f * scale,
                ContentMarginRight = 8f * scale,
                ContentMarginTop = 3f * scale,
                ContentMarginBottom = 3f * scale,
            };
            _bottomHud.AddThemeStyleboxOverride("panel", barStyle);
        }

        _hbox?.AddThemeConstantOverride("separation", Mathf.RoundToInt(7f * scale));
        _buffRow?.AddThemeConstantOverride("separation", Math.Max(1, Mathf.RoundToInt(2f * scale)));

        for (int i = 0; i < 4; i++)
        {
            var bar = _buffBars[i];
            if (bar is null) continue;
            bar.CustomMinimumSize = new Vector2(Math.Max(4f, 6f * scale), Math.Max(10f, 14f * scale));
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat
            {
                BgColor = new Color(0.18f, 0.16f, 0.24f, 0.95f),
            });
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
            {
                BgColor = UiStyle.ZoneAccent((ZoneType)i),
            });
        }

        Color sepCol = new(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.40f);
        foreach (var sep in new[] { _sep1, _sep2 })
        {
            if (sep is null) continue;
            sep.Color = sepCol;
            sep.CustomMinimumSize = new Vector2(Math.Max(1f, 1f * scale), Math.Max(10f, 14f * scale));
        }

        if (_legBar is not null)
        {
            _legBar.CustomMinimumSize = new Vector2(84f * scale, Math.Max(6f, 8f * scale));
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

        void StyleLabel(Label? lbl, Color col)
        {
            if (lbl is null) return;
            lbl.AddThemeFontSizeOverride("font_size", fs);
            lbl.AddThemeColorOverride("font_color", col);
        }

        StyleLabel(_buffLabel, UiStyle.TextSecondary);
        StyleLabel(_legLabel, UiStyle.TextPrimary);
        StyleLabel(_coinsLabel, UiStyle.BrassBright);
        StyleLabel(_gearsLabel, UiStyle.ZoneAccent(ZoneType.Workshop));
        StyleLabel(_fuelLabel, UiStyle.ZoneAccent(ZoneType.Fuel));

        Vector2 iconSize = new(Math.Max(13f, 15f * scale), Math.Max(13f, 15f * scale));
        foreach (var icon in new[] { _coinIcon, _gearIcon, _fuelIcon })
        {
            if (icon is not null)
                icon.CustomMinimumSize = iconSize;
        }

        if (_alertButton is not null)
        {
            _alertButton.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _alertButton.AddThemeColorOverride("font_color", UiStyle.BrassBright);
            _alertButton.AddThemeColorOverride("font_hover_color", Colors.White);
            _alertButton.CustomMinimumSize = new Vector2(54f * scale, 26f * scale);

            _alertNormalStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.10f, 0.09f, 0.14f, 0.95f),
                BorderColor = UiStyle.BrassBright,
                BorderWidthLeft = borderW,
                BorderWidthRight = borderW,
                BorderWidthTop = borderW,
                BorderWidthBottom = borderW,
                CornerRadiusTopLeft = Math.Max(3, Mathf.RoundToInt(6f * scale)),
                CornerRadiusTopRight = Math.Max(3, Mathf.RoundToInt(6f * scale)),
                CornerRadiusBottomLeft = Math.Max(1, Mathf.RoundToInt(2f * scale)),
                CornerRadiusBottomRight = Math.Max(3, Mathf.RoundToInt(6f * scale)),
                ContentMarginLeft = 6f * scale,
                ContentMarginRight = 6f * scale,
                ContentMarginTop = 2f * scale,
                ContentMarginBottom = 2f * scale,
            };
            _alertHoverStyle = (StyleBoxFlat)_alertNormalStyle.Duplicate();
            _alertHoverStyle.BgColor = new Color(0.20f, 0.16f, 0.24f, 0.98f);
            _alertHoverStyle.BorderColor = Colors.White;
            _alertButton.AddThemeStyleboxOverride("normal", _alertNormalStyle);
            _alertButton.AddThemeStyleboxOverride("hover", _alertHoverStyle);
            _alertButton.AddThemeStyleboxOverride("pressed", _alertHoverStyle);
        }

        if (_passiveDot is not null)
        {
            int r = Math.Max(6, Mathf.RoundToInt(8f * scale));
            _passiveDot.CustomMinimumSize = new Vector2(r * 2f, r * 2f);
            _passiveDot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = UiStyle.AlertAmber,
                CornerRadiusTopLeft = r,
                CornerRadiusTopRight = r,
                CornerRadiusBottomLeft = r,
                CornerRadiusBottomRight = r,
                ContentMarginLeft = 2f * scale,
                ContentMarginRight = 2f * scale,
                ContentMarginTop = 0f,
                ContentMarginBottom = 0f,
            });
        }
        if (_questBadge is not null)
        {
            _questBadgeStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.10f, 0.09f, 0.14f, 0.92f),
                BorderColor = UiStyle.Brass,
                BorderWidthLeft = borderW,
                BorderWidthRight = borderW,
                BorderWidthTop = borderW,
                BorderWidthBottom = borderW,
                ContentMarginLeft = 5f * scale,
                ContentMarginRight = 5f * scale,
                ContentMarginTop = 1f * scale,
                ContentMarginBottom = 1f * scale,
            };
            _questBadgeHoverStyle = (StyleBoxFlat)_questBadgeStyle.Duplicate();
            _questBadgeHoverStyle.BgColor = new Color(0.20f, 0.16f, 0.24f, 0.98f);
            _questBadgeHoverStyle.BorderColor = UiStyle.BrassBright;
            _questBadge.AddThemeStyleboxOverride("normal", _questBadgeStyle);
            _questBadge.AddThemeStyleboxOverride("hover", _questBadgeHoverStyle);
            _questBadge.AddThemeStyleboxOverride("pressed", _questBadgeHoverStyle);
            _questBadge.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.5f, scale, 7));
            _questBadge.AddThemeColorOverride("font_color", UiStyle.AlertAmber);
            _questBadge.AddThemeColorOverride("font_hover_color", Colors.White);
        }
        if (_passiveLabel is not null)
        {
            _passiveLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(7.5f, scale, 6));
            _passiveLabel.AddThemeColorOverride("font_color", new Color(0.08f, 0.06f, 0.10f));
        }
    }

    public void UpdateState(
        Vector2 winSize,
        float scale,
        TrainSimulation sim,
        BuffSet buffs,
        double now,
        Rect2 trainBounds,
        int pendingDialogue,
        int urgentCount,
        int passiveCount,
        int questAlertCount = 0)
    {
        ApplyScale(scale);
        Position = Vector2.Zero;
        Size = winSize;

        // 1. 하단 거리·버프·자원 바 (고가선 아치 영역 y = winSize.Y - barH - 2dp)
        if (_bottomHud is not null)
        {
            float pad = Mathf.Max(2f, 2f * scale);
            float barH = Mathf.Max(22f, 26f * scale);
            _bottomHud.Position = new Vector2(pad, winSize.Y - barH - pad);
            _bottomHud.Size = new Vector2(Mathf.Max(60f, winSize.X - pad * 2f), barH);
        }

        double multSum = 0.0;
        for (int i = 0; i < 4; i++)
        {
            var g = buffs[(KeyGroup)(i + 1)];
            double lvl = g.Level(now);
            multSum += g.Multiplier(now);
            if (_buffBars[i] is { } bar)
                bar.Value = lvl;
        }
        double avgMult = multSum / 4.0;
        if (_buffLabel is not null)
        {
            _buffLabel.Text = $"×{avgMult:0.00}";
            _buffLabel.AddThemeColorOverride("font_color", avgMult > 1.02 ? UiStyle.BrassBright : UiStyle.TextSecondary);
        }

        // 다음 역 거리 진행 막대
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

        // 자원 현황 3종 (도트 아이콘 PNG + 압축 숫자)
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

        // 2. 기차 앞쪽 여백 말풍선 알림 버튼 (UI-02)
        bool showAlert = urgentCount > 0 && trainBounds.Size.X > 1f;
        if (_alertButton is not null)
        {
            _alertButton.Visible = showAlert;
            if (showAlert)
            {
                // 실기 피드백 B-5: 중간 뷰 기차 앞 알림은 `! 1` 대신 깔끔한 `...`으로 통일한다.
                _alertButton.Text = "...";
                Vector2 sz = _alertButton.GetCombinedMinimumSize();
                float bx = Mathf.Clamp(trainBounds.End.X + 8f * scale, 8f * scale, winSize.X - sz.X - 6f * scale);
                float maxBottom = winSize.Y - 34f * scale;
                float by = Mathf.Clamp(trainBounds.Position.Y + 4f * scale, 8f * scale, Mathf.Max(8f * scale, maxBottom - sz.Y));
                _alertButton.Position = new Vector2(bx, by);
                _alertButton.Size = sz;

                if (_alertNormalStyle is not null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
                    _alertNormalStyle.BorderColor = UiStyle.Brass.Lerp(UiStyle.BrassBright, 0.35f + 0.65f * pulse);
                }
            }
        }

        // 3. 우상단 정적 알림 점 (밤사이 정산·일반 미확인 대사)
        bool showPassive = !showAlert && passiveCount > 0;
        if (_passiveDot is not null)
        {
            _passiveDot.Visible = showPassive;
            if (showPassive)
            {
                if (_passiveLabel is not null)
                    _passiveLabel.Text = passiveCount > 9 ? "9+" : passiveCount.ToString();
                Vector2 sz = _passiveDot.GetCombinedMinimumSize();
                _passiveDot.Position = new Vector2(winSize.X - sz.X - 6f * scale, 6f * scale);
                _passiveDot.Size = sz;
            }
        }

        // 4. 우상단 [의뢰 N] 배지(해금 후 제안·완료 가능 의뢰가 있을 때). 알림 점이 있으면 그 왼쪽에 붙인다.
        if (_questBadge is not null)
        {
            bool showQuest = questAlertCount > 0;
            _questBadge.Visible = showQuest;
            if (showQuest)
            {
                _questBadge.Text = $"의뢰 {questAlertCount}";
                Vector2 sz = _questBadge.GetCombinedMinimumSize();
                float right = showPassive && _passiveDot is not null
                    ? _passiveDot.Position.X - 4f * scale
                    : winSize.X - 6f * scale;
                _questBadge.Position = new Vector2(Mathf.Round(right - sz.X), Mathf.Round(5f * scale));
                _questBadge.Size = sz;
            }
        }
    }

    private void OnAlertPressed() => AlertBubblePressed?.Invoke();
    private void OnQuestBadgePressed() => QuestBadgePressed?.Invoke();

    private void OnAlertGuiInput(InputEvent e)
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
