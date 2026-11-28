using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 구역 상세 탭 UI Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-09a).
/// - 상단 2D 차량 단면(InteriorView) 위는 투명(MouseFilter=Ignore)으로 통과시키고,
///   안내 라벨·[뷰 리셋] 버튼·피드백 라벨·하단 관리 푸터(4개 액션 버튼 + 구역 헤더 호버 툴팁)만 Control 노드로 전담한다.
/// </summary>
public partial class InteriorPanel : Control
{
    public event Action? ResetViewRequested;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private Label? _hintLabel;
    private Button? _resetBtn;
    private Label? _feedbackLabel;
    private PanelContainer? _footerPanel;
    private VBoxContainer? _footerVBox;
    private Label? _zoneHeaderLabel;
    private HBoxContainer? _actionRow;
    private Button? _upgradeBtn;
    private Button? _addCabinBtn;
    private Button? _buyFuelBtn;
    private Button? _sellGearBtn;

    private StyleBoxFlat? _footerStyle;
    private StyleBoxFlat? _resetStyle;
    private StyleBoxFlat? _btnEnabledStyle;
    private StyleBoxFlat? _btnDisabledStyle;
    private StyleBoxFlat? _btnHoverStyle;

    private float _appliedScale = -1f;
    private TrainSimulation? _lastSim;
    private InteriorView? _lastInterior;
    private double _lastNow;
    private string? _feedbackText;
    private double _feedbackUntil;

    private readonly System.Text.StringBuilder _tooltipSb = new(256);

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _hintLabel = GetNodeOrNull<Label>("ViewportHintLabel");
        _resetBtn = GetNodeOrNull<Button>("ResetViewButton");
        _feedbackLabel = GetNodeOrNull<Label>("FeedbackLabel");
        _footerPanel = GetNodeOrNull<PanelContainer>("FooterPanel");
        _footerVBox = GetNodeOrNull<VBoxContainer>("FooterPanel/FooterVBox");
        _zoneHeaderLabel = GetNodeOrNull<Label>("FooterPanel/FooterVBox/ZoneHeaderLabel");
        _actionRow = GetNodeOrNull<HBoxContainer>("FooterPanel/FooterVBox/ActionRow");
        _upgradeBtn = GetNodeOrNull<Button>("FooterPanel/FooterVBox/ActionRow/UpgradeBtn");
        _addCabinBtn = GetNodeOrNull<Button>("FooterPanel/FooterVBox/ActionRow/AddCabinBtn");
        _buyFuelBtn = GetNodeOrNull<Button>("FooterPanel/FooterVBox/ActionRow/BuyFuelBtn");
        _sellGearBtn = GetNodeOrNull<Button>("FooterPanel/FooterVBox/ActionRow/SellGearBtn");

        if (_footerPanel is not null) _footerPanel.GuiInput += OnPassthroughGuiInput;
        if (_resetBtn is not null) { _resetBtn.FocusMode = FocusModeEnum.None; _resetBtn.Pressed += OnResetPressed; _resetBtn.GuiInput += OnPassthroughGuiInput; }
        if (_upgradeBtn is not null) { _upgradeBtn.FocusMode = FocusModeEnum.None; _upgradeBtn.Pressed += OnUpgradePressed; _upgradeBtn.GuiInput += OnPassthroughGuiInput; }
        if (_addCabinBtn is not null) { _addCabinBtn.FocusMode = FocusModeEnum.None; _addCabinBtn.Pressed += OnAddCabinPressed; _addCabinBtn.GuiInput += OnPassthroughGuiInput; }
        if (_buyFuelBtn is not null) { _buyFuelBtn.FocusMode = FocusModeEnum.None; _buyFuelBtn.Pressed += OnBuyFuelPressed; _buyFuelBtn.GuiInput += OnPassthroughGuiInput; }
        if (_sellGearBtn is not null) { _sellGearBtn.FocusMode = FocusModeEnum.None; _sellGearBtn.GuiInput += OnSellGearGuiInput; }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_footerPanel is not null) _footerPanel.GuiInput -= OnPassthroughGuiInput;
        if (_resetBtn is not null) { _resetBtn.Pressed -= OnResetPressed; _resetBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_upgradeBtn is not null) { _upgradeBtn.Pressed -= OnUpgradePressed; _upgradeBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_addCabinBtn is not null) { _addCabinBtn.Pressed -= OnAddCabinPressed; _addCabinBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_buyFuelBtn is not null) { _buyFuelBtn.Pressed -= OnBuyFuelPressed; _buyFuelBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_sellGearBtn is not null) _sellGearBtn.GuiInput -= OnSellGearGuiInput;

        _footerStyle?.Dispose(); _footerStyle = null;
        _resetStyle?.Dispose(); _resetStyle = null;
        _btnEnabledStyle?.Dispose(); _btnEnabledStyle = null;
        _btnDisabledStyle?.Dispose(); _btnDisabledStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int b1 = Math.Max(1, Mathf.RoundToInt(1.3f * scale));
        StyleBoxFlat Box(Color bg, Color border, float px, float py) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = px * scale,
            ContentMarginRight = px * scale,
            ContentMarginTop = py * scale,
            ContentMarginBottom = py * scale,
        };

        _footerStyle?.Dispose();
        _footerStyle = Box(new Color(0.11f, 0.10f, 0.16f, 0.96f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.45f), 10f, 6f);
        _footerPanel?.AddThemeStyleboxOverride("panel", _footerStyle);

        _resetStyle?.Dispose();
        _resetStyle = Box(new Color(0.20f, 0.18f, 0.26f, 0.92f), UiStyle.Brass, 6f, 2f);
        _btnEnabledStyle?.Dispose();
        _btnEnabledStyle = Box(new Color(0.28f, 0.22f, 0.14f, 0.96f), UiStyle.Brass, 6f, 4f);
        _btnDisabledStyle?.Dispose();
        _btnDisabledStyle = Box(new Color(0.14f, 0.13f, 0.18f, 0.80f), new Color(0.35f, 0.34f, 0.42f, 0.6f), 6f, 4f);
        _btnHoverStyle?.Dispose();
        _btnHoverStyle = Box(new Color(0.38f, 0.29f, 0.18f, 0.98f), UiStyle.BrassBright, 6f, 4f);

        _footerVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _actionRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));

        if (_hintLabel is not null)
        {
            _hintLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _hintLabel.AddThemeColorOverride("font_color", new Color(0.74f, 0.72f, 0.80f));
        }
        if (_resetBtn is not null)
        {
            _resetBtn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _resetBtn.AddThemeColorOverride("font_color", Colors.White);
            _resetBtn.AddThemeStyleboxOverride("normal", _resetStyle);
            _resetBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _resetBtn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
        }
        if (_feedbackLabel is not null)
        {
            _feedbackLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, scale, 8));
            _feedbackLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.55f));
        }
        if (_zoneHeaderLabel is not null)
            _zoneHeaderLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 8));

        int actFs = UiStyle.FontPx(9.2f, scale, 8);
        foreach (var btn in new[] { _upgradeBtn, _addCabinBtn, _buyFuelBtn, _sellGearBtn })
        {
            if (btn is null) continue;
            btn.AddThemeFontSizeOverride("font_size", actFs);
            btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            btn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
        }
    }

    public void UpdateState(Rect2 contentRect, InteriorView interior, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        if (contentRect.Size.X <= 1f)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        _lastSim = sim;
        _lastInterior = interior;
        _lastNow = now;
        Visible = true;
        Position = Vector2.Zero;
        Size = contentRect.End + new Vector2(16f * scale, 16f * scale);

        Rect2 vp = interior.ViewportRect;
        float pad = 12f * scale;
        float footerH = 104f * scale;

        if (_hintLabel is not null && vp.Size.X > 1f)
        {
            _hintLabel.Position = vp.Position + new Vector2(8f * scale, 3f * scale);
            _hintLabel.Size = new Vector2(MathF.Max(60f, vp.Size.X - 84f * scale), 18f * scale);
            _hintLabel.Text = $"드래그: 이동  |  휠: 확대/축소 ({interior.Zoom:0.00}×)  |  칸 클릭: 선택  |  제목 [?] 호버: 구역 설명";
        }
        if (_resetBtn is not null && vp.Size.X > 1f)
        {
            _resetBtn.Position = new Vector2(vp.End.X - 70f * scale, vp.Position.Y + 4f * scale);
            _resetBtn.Size = new Vector2(64f * scale, 20f * scale);
        }

        var footerRect = new Rect2(contentRect.Position.X + pad, vp.End.Y + 6f * scale, contentRect.Size.X - pad * 2f, footerH - 6f * scale);
        if (_footerPanel is not null)
        {
            _footerPanel.Position = footerRect.Position;
            _footerPanel.Size = footerRect.Size;
        }

        if (_feedbackLabel is not null)
        {
            bool showFb = _feedbackText is not null && now <= _feedbackUntil;
            _feedbackLabel.Visible = showFb;
            if (showFb)
            {
                _feedbackLabel.Position = new Vector2(footerRect.Position.X + 8f * scale, footerRect.Position.Y - 20f * scale);
                _feedbackLabel.Size = new Vector2(MathF.Max(80f, footerRect.Size.X - 16f * scale), 18f * scale);
                _feedbackLabel.Text = _feedbackText!;
            }
        }

        ZoneType sel = interior.SelectedZone;
        var zs = sim.ZoneOf(sel);
        int maxLv = EconomyRules.MaxLevel(sel, sim.MaxUnlockedSection);
        int maxCabins = EconomyRules.MaxCabins(sel, sim.MaxUnlockedSection);
        double buff = buffs[EconomyRules.ToKeyGroup(sel)].Multiplier(now);

        string stat = sel switch
        {
            ZoneType.Fuel => $"연료 생산 {sim.FuelProductionPerMin(buff):0.00}/분 (탱크 {sim.FuelTank:0}/{sim.TankCapacity:0})",
            ZoneType.Engine => $"주행 속도 ×{sim.SpeedMultiplier(buff):0.00} (소비 {sim.FuelBurnPerMin(buff):0.00}/분, 하중 ×{sim.LoadMultiplier:0.00})",
            ZoneType.Inn => $"총 좌석 {EconomyRules.BaseSeats * zs.OutputFactor:0.0}석 (구간 버프 ×{buff:0.00})",
            _ => $"톱니 생산 {sim.GearProductionPerMin(buff):0.00}/분 (창고 {sim.Gears:0}/{sim.GearStorageCapacity:0})",
        };
        string? crewNames = FormatAssignedCrewNames(sim.Crew, sel);
        string crewSuffix = crewNames is not null ? $"  |  승무원: {crewNames} (×{zs.CrewMultiplier:0.00})" : "";
        var look = TrainSkin.Active[sel];
        string cabinPart = sel == ZoneType.Engine ? "" : $" · 선실 {zs.Cabins}/{maxCabins}";

        if (_zoneHeaderLabel is not null)
        {
            _zoneHeaderLabel.Text = $"{look.Name}  Lv.{zs.Level}/{maxLv}{cabinPart} [?]   —   {stat}{crewSuffix}";
            _zoneHeaderLabel.AddThemeColorOverride("font_color", look.Accent.Lightened(0.3f));
        }

        // 1) 효율 업그레이드
        var upPrev = interior.GetCachedUpgradePreview(sim, sel);
        string upText;
        if (upPrev.IsAtMaxLevel)
            upText = $"구간 최대 레벨 (Lv.{upPrev.MaxLevel}/{upPrev.MaxLevel})\n다음 감정 해금 시 상한 확장";
        else
        {
            string star = upPrev.IsMilestoneLevel ? " ★" : "";
            string cost = upPrev.GearCost > 0 ? $"{upPrev.CoinCost:0}G, {upPrev.GearCost:0}톱니" : $"{upPrev.CoinCost:0}G";
            string sub = upPrev.IsMilestoneLevel
                ? $"{MetricFormatter.FormatCompactChange(upPrev.Primary)} · ★×{EconomyRules.MilestoneMultiplier:0.#}"
                : MetricFormatter.FormatCompactChange(upPrev.Primary);
            upText = $"효율 Lv.{upPrev.CurrentLevel}→{upPrev.NextLevel}{star} ({cost})\n{sub}";
        }
        StyleActionBtn(_upgradeBtn, upText, upPrev.CanAfford);

        // 2) 선실 증설 (기관실 숨김)
        bool showAddCabin = sel != ZoneType.Engine;
        if (_addCabinBtn is not null)
        {
            _addCabinBtn.Visible = showAddCabin;
            if (showAddCabin)
            {
                var addPrev = interior.GetCachedAddCabinPreview(sim, sel);
                string addText;
                bool addEnabled;
                if (addPrev.IsAtMaxCabins)
                {
                    addText = $"선실 상한 ({addPrev.MaxCabins}개)\n다음 감정 해금 시 증설 상한 확장";
                    addEnabled = false;
                }
                else if (!addPrev.IsDocked)
                {
                    bool queued = sim.IsCabinQueued(sel);
                    addText = queued
                        ? $"★ 증설 예약됨 ✓ ({addPrev.CurrentCabins}→{addPrev.NextCabins})\n다음 역 도착 시 자동 증설 (클릭: 취소)"
                        : $"증설 예약 {addPrev.CurrentCabins}→{addPrev.NextCabins} ({addPrev.CoinCost:0}G, {addPrev.GearCost:0}톱니)\n다음 역 자동 증설 · {MetricFormatter.FormatExpectedDeltaOnly(addPrev.Primary)}";
                    addEnabled = true;
                }
                else if (sim.IsCabinQueued(sel) && !addPrev.CanAfford)
                {
                    addText = $"★ 증설 예약 보류 ({addPrev.CoinCost:0}G, {addPrev.GearCost:0}톱니)\n자원 부족 · 클릭하면 예약을 취소합니다";
                    addEnabled = true;
                }
                else
                {
                    string vBonus = addPrev.NextVisualCars > addPrev.CurrentVisualCars ? " ★칸+1" : "";
                    string loadText = TryFindSecondary(addPrev.SecondaryEffects, MetricId.LoadMultiplier, out var ls)
                        ? $" · 하중 ×{ls.Before:0.00}→×{ls.After:0.00}" : "";
                    addText = $"선실 증설 {addPrev.CurrentCabins}→{addPrev.NextCabins}{vBonus} ({addPrev.CoinCost:0}G, {addPrev.GearCost:0}톱니)\n{MetricFormatter.FormatCompactChange(addPrev.Primary)}{loadText}";
                    addEnabled = addPrev.CanAfford;
                }
                StyleActionBtn(_addCabinBtn, addText, addEnabled);
            }
        }

        // 3) 역 연료 구매
        bool atStation = sim.IsDockedAtStation;
        bool canBuyFuel = atStation && sim.FuelTank < sim.TankCapacity - 0.1 && sim.Coins >= sim.CurrentFuelBuyPrice;
        string fuelText = (atStation ? $"연료 +20 구매 ({sim.CurrentFuelBuyPrice * 20:0}G)" : "연료 구매 (역 정차 시)")
            + $"\n단가 {sim.CurrentFuelBuyPrice:0.0}G/연료 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0}";
        StyleActionBtn(_buyFuelBtn, fuelText, canBuyFuel);

        // 4) 역 톱니 판매
        bool canSellGear = atStation && sim.Gears >= 1.0;
        string gearL1 = !atStation ? "톱니 판매 (역 정차 시)" : canSellGear ? "톱니 판매 (1 / Shift:5 / Ctrl:전량)" : "톱니 판매 (보유 부족)";
        string gearText = $"{gearL1}\n단가 {sim.CurrentGearSellPrice:0.0}G/톱니 · 보유 {sim.Gears:0}/{sim.GearStorageCapacity:0}";
        StyleActionBtn(_sellGearBtn, gearText, canSellGear);
    }

    private void StyleActionBtn(Button? btn, string text, bool enabled)
    {
        if (btn is null) return;
        btn.Text = text;
        btn.AddThemeStyleboxOverride("normal", enabled ? _btnEnabledStyle : _btnDisabledStyle);
        btn.AddThemeColorOverride("font_color", enabled ? new Color(0.98f, 0.94f, 0.84f) : new Color(0.60f, 0.59f, 0.66f));
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
    }

    public bool TryGetHoverTooltip(
        Vector2 localMouse,
        InteriorView interior,
        TrainSimulation sim,
        BuffSet buffs,
        UiGlossary glossary,
        double now,
        out TooltipContent content)
    {
        content = default;
        if (!Visible || interior.IsDragging) return false;
        ZoneType sel = interior.SelectedZone;

        if (_upgradeBtn is { Visible: true } && _upgradeBtn.GetGlobalRect().HasPoint(localMouse))
        {
            var basePrev = interior.GetCachedUpgradePreview(sim, sel);
            double zoneBuff = buffs[EconomyRules.ToKeyGroup(sel)].Multiplier(now);
            _tooltipSb.Clear();
            if (basePrev.IsAtMaxLevel)
            {
                content = new TooltipContent($"up_{sel}_max", $"{TrainSkin.Active[sel].Name} 효율 업그레이드", "상한 도달",
                    $"현재 구간의 최대 레벨(Lv.{basePrev.MaxLevel})에 도달했습니다. 감정을 해금해 다음 구간을 열면 레벨 상한이 확장됩니다.");
                return true;
            }
            _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.Primary));
            for (int i = 0; i < basePrev.SecondaryEffects.Count; i++)
                _tooltipSb.Append('\n').Append(MetricFormatter.FormatDetailLine(basePrev.SecondaryEffects[i]));
            string costMeta = basePrev.GearCost > 0
                ? $"비용: 금화 {basePrev.CoinCost:0}G · 톱니 {basePrev.GearCost:0}개 (기본치 기준)"
                : $"비용: 금화 {basePrev.CoinCost:0}G (기본치 기준)";
            if (basePrev.IsMilestoneLevel)
            {
                string targetRes = sel == ZoneType.Inn ? "운임 금화" : "톱니 생산";
                costMeta += $"  |  ★ 5레벨 보너스({targetRes} ×{EconomyRules.MilestoneMultiplier:0.#}배)";
            }
            string? liveLine = zoneBuff > 1.01
                ? $"현재 버프(×{zoneBuff:0.00}) 반영: {MetricFormatter.FormatValue(sim.GetUpgradePreview(sel, zoneBuff).Primary.Id, sim.GetUpgradePreview(sel, zoneBuff).Primary.Before)} → {MetricFormatter.FormatValue(sim.GetUpgradePreview(sel, zoneBuff).Primary.Id, sim.GetUpgradePreview(sel, zoneBuff).Primary.After)}"
                : null;
            content = new TooltipContent($"up_{sel}_{basePrev.CurrentLevel}", $"{TrainSkin.Active[sel].Name} 효율 Lv.{basePrev.CurrentLevel} → Lv.{basePrev.NextLevel}",
                basePrev.IsMilestoneLevel ? "★ 5레벨 보너스" : "효율 업그레이드", _tooltipSb.ToString(), costMeta, liveLine);
            return true;
        }

        if (_addCabinBtn is { Visible: true } && _addCabinBtn.GetGlobalRect().HasPoint(localMouse))
        {
            var basePrev = interior.GetCachedAddCabinPreview(sim, sel);
            _tooltipSb.Clear();
            _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.Primary));
            for (int i = 0; i < basePrev.SecondaryEffects.Count; i++)
                _tooltipSb.Append('\n').Append(MetricFormatter.FormatDetailLine(basePrev.SecondaryEffects[i]));
            _tooltipSb.Append("\n선실 5개마다 열차 칸 +1 (승무원 자리 +2)");
            string meta = basePrev.IsAtMaxCabins
                ? $"현재 구간 선실 상한({basePrev.MaxCabins}개)에 도달했습니다."
                : !basePrev.IsDocked
                    ? $"정차 중에만 증설 가능  |  비용: 금화 {basePrev.CoinCost:0}G, 톱니 {basePrev.GearCost:0}"
                    : $"비용: 금화 {basePrev.CoinCost:0}G, 톱니 {basePrev.GearCost:0}  |  정차 중 즉시 증설 가능";
            double zoneBuff = buffs[EconomyRules.ToKeyGroup(sel)].Multiplier(now);
            string? liveLine = (!basePrev.IsAtMaxCabins && zoneBuff > 1.01)
                ? $"현재 버프(×{zoneBuff:0.00}) 반영 시(주 지표): {MetricFormatter.FormatValue(sim.GetAddCabinPreview(sel, zoneBuff, 1.0).Primary.Id, sim.GetAddCabinPreview(sel, zoneBuff, 1.0).Primary.Before)} → {MetricFormatter.FormatValue(sim.GetAddCabinPreview(sel, zoneBuff, 1.0).Primary.Id, sim.GetAddCabinPreview(sel, zoneBuff, 1.0).Primary.After)}"
                : null;
            content = new TooltipContent($"add_{sel}_{basePrev.CurrentCabins}_{basePrev.IsDocked}", $"{TrainSkin.Active[sel].Name} 선실 증설 ({basePrev.CurrentCabins} → {basePrev.NextCabins})",
                basePrev.IsDocked ? "선실 증설" : "정차 중 가능", _tooltipSb.ToString(), meta, liveLine);
            return true;
        }

        if (_buyFuelBtn is { Visible: true } && _buyFuelBtn.GetGlobalRect().HasPoint(localMouse))
        {
            string live = $"현재 역 단가 {sim.CurrentFuelBuyPrice:0.0}G/연료 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0} (여유 {Math.Max(0, sim.TankCapacity - sim.FuelTank):0})";
            content = glossary.GetTooltip("res_fuel", live, "연료 (석탄)");
            return true;
        }

        if (_sellGearBtn is { Visible: true } && _sellGearBtn.GetGlobalRect().HasPoint(localMouse))
        {
            string live = $"현재 역 매입가 {sim.CurrentGearSellPrice:0.0}G/톱니 · 보유 {sim.Gears:0}/{sim.GearStorageCapacity:0} · 일반 1개 / Shift 5개 / Ctrl 전량 판매";
            content = glossary.GetTooltip("res_gears", live, "톱니 판매");
            return true;
        }

        if (_zoneHeaderLabel is { Visible: true } && _zoneHeaderLabel.GetGlobalRect().HasPoint(localMouse))
        {
            content = InteriorView.BuildZoneGlossaryTooltip(sel, sim, buffs, glossary, now);
            return true;
        }

        return false;
    }

    private void OnResetPressed() => ResetViewRequested?.Invoke();

    private void OnUpgradePressed()
    {
        if (_lastSim is null || _lastInterior is null) return;
        ZoneType sel = _lastInterior.SelectedZone;
        if (_lastSim.TryUpgrade(sel))
        {
            AudioController.TryPlaySfx("upgrade");
            ShowFeedback($"{TrainSkin.Active[sel].Name} 효율 Lv.{_lastSim.ZoneOf(sel).Level} 업그레이드!", _lastNow);
        }
        else
        {
            AudioController.TryPlaySfx("denied");
            ShowFeedback("금화가 부족하거나 구간 최대 레벨입니다.", _lastNow);
        }
    }

    private void OnAddCabinPressed()
    {
        if (_lastSim is null || _lastInterior is null) return;
        ZoneType sel = _lastInterior.SelectedZone;
        var zs = _lastSim.ZoneOf(sel);
        if (_lastSim.IsDockedAtStation)
        {
            int prevVisual = zs.VisualCarCount;
            if (_lastSim.TryAddCabin(sel))
            {
                AudioController.TryPlaySfx("car_expand");
                string carNote = zs.VisualCarCount > prevVisual ? $" (열차 칸 +1 → 총 {_lastSim.TotalVisualCarCount}칸!)" : "";
                ShowFeedback($"{TrainSkin.Active[sel].Name} 선실 {zs.Cabins}개로 증설 완료!{carNote}", _lastNow);
            }
            else if (_lastSim.IsCabinQueued(sel) && _lastSim.CancelCabinQueue(sel))
            {
                AudioController.TryPlaySfx("ui_click");
                ShowFeedback($"{TrainSkin.Active[sel].Name} 선실 증설 예약을 취소했습니다.", _lastNow);
            }
            else
            {
                AudioController.TryPlaySfx("denied");
                ShowFeedback("금화·톱니가 부족하거나 구간 최대 선실 수입니다.", _lastNow);
            }
        }
        else if (_lastSim.ToggleCabinQueue(sel))
        {
            AudioController.TryPlaySfx("ui_click");
            ShowFeedback(_lastSim.IsCabinQueued(sel)
                ? $"{TrainSkin.Active[sel].Name} 선실 증설 예약됨 — 다음 역 도착 시 자동 증설!"
                : $"{TrainSkin.Active[sel].Name} 선실 증설 예약을 취소했습니다.", _lastNow);
        }
        else
        {
            AudioController.TryPlaySfx("denied");
            ShowFeedback("현재 구간의 최대 선실 수에 도달했습니다.", _lastNow);
        }
    }

    private void OnBuyFuelPressed()
    {
        if (_lastSim is null) return;
        double bought = _lastSim.TryBuyFuel(20.0);
        AudioController.TryPlaySfx(bought > 0.01 ? "coin" : "denied");
        ShowFeedback(bought > 0.01
            ? $"연료 {bought:0.0} 구매 완료 (단가 {_lastSim.CurrentFuelBuyPrice:0.0}G)"
            : "정류장 정차 중이고 탱크 여유·금화가 있어야 구매할 수 있습니다.", _lastNow);
    }

    private void OnSellGearGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Right) { AcceptEvent(); ContextMenuRequested?.Invoke(); return; }
        if (mb.ButtonIndex == MouseButton.Middle) { AcceptEvent(); MiddleClickRequested?.Invoke(); return; }
        if (mb.ButtonIndex != MouseButton.Left || _lastSim is null) return;
        AcceptEvent();
        if (!_lastSim.IsDockedAtStation || _lastSim.Gears < 1.0)
        {
            AudioController.TryPlaySfx("denied");
            ShowFeedback("정류장 정차 중이고 톱니 1개 이상 보유 시 판매할 수 있습니다.", _lastNow);
            return;
        }
        double req = mb.CtrlPressed ? _lastSim.Gears : (mb.ShiftPressed ? 5.0 : 1.0);
        var (sold, earned) = _lastSim.TrySellGears(req);
        AudioController.TryPlaySfx(sold > 0.01 ? "coin" : "denied");
        ShowFeedback(sold > 0.01
            ? $"톱니 {sold:0.0}개 판매 완료 (+{earned:0}G, 단가 {_lastSim.CurrentGearSellPrice:0.0}G)"
            : "정류장 정차 중이고 보유 톱니가 있어야 판매할 수 있습니다.", _lastNow);
    }

    private void ShowFeedback(string text, double now) { _feedbackText = text; _feedbackUntil = now + 3.0; }

    private static string? FormatAssignedCrewNames(IReadOnlyList<CrewMember> crew, ZoneType zone)
    {
        var list = new List<string>();
        for (int i = 0; i < crew.Count; i++)
            if (crew[i].AssignedZone == zone) list.Add(crew[i].Name);
        return list.Count > 0 ? string.Join(", ", list) : null;
    }

    private static bool TryFindSecondary(IReadOnlyList<MetricDelta> list, MetricId id, out MetricDelta found)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].Id == id) { found = list[i]; return true; }
        found = default;
        return false;
    }

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right) { AcceptEvent(); ContextMenuRequested?.Invoke(); }
            else if (mb.ButtonIndex == MouseButton.Middle) { AcceptEvent(); MiddleClickRequested?.Invoke(); }
        }
    }
}
