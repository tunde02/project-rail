using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 확장 5탭 '자원 효율' 탭 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-12).
/// 상단 4그룹 키보드 리듬 버프 카드(스펙트럼 비주얼라이저) + 하단 4×2 자원/운행 효율 카드 + 호버 툴팁 지원.
/// </summary>
public partial class ResourceTab : Control
{
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private const int BarsPerGroup = 5;
    private const int SegmentCount = 10;

    private static readonly string[] GroupSubtitles =
    {
        "무작위 · 연료 생산", "무작위 · 주행 속도", "무작위 · 역 운임", "무작위 · 톱니 제작",
    };

    private static readonly string[] GroupGlossaryKeys =
    {
        "key_group_1", "key_group_2", "key_group_3", "key_group_4",
    };

    private static readonly string[] ResourceGlossaryKeys =
    {
        "res_fuel", "res_steam", "res_distance", "res_coins",
        "res_gears", "res_memory", "res_material",
    };

    private PanelContainer? _bgPanel;
    private VBoxContainer? _rootVBox;
    private Label? _buffHeader;
    private HBoxContainer? _buffRow;
    private Label? _resHeader;
    private GridContainer? _resGrid;
    private PanelContainer? _dailyPanel;
    private VBoxContainer? _dailyVBox;
    private Label? _dailyLabel;
    private Label? _lifetimeLabel;
    private GridContainer? _statsGrid;
    private readonly PanelContainer[] _statCells = new PanelContainer[10];
    private readonly Label[] _statKeyLbls = new Label[10];
    private readonly Label[] _statValLbls = new Label[10];
    private StyleBoxFlat? _dailyStyle;
    private StyleBoxFlat? _statCellStyle;
    private StyleBoxFlat? _statHeaderCellStyle;

    private int _hoveredBuffIdx = -1;
    private int _hoveredResIdx = -1;

    private readonly PanelContainer[] _buffCards = new PanelContainer[4];
    private readonly StyleBoxFlat[] _buffCardStyles = new StyleBoxFlat[4];
    private readonly Label[] _buffTitleLbls = new Label[4];
    private readonly Label[] _buffMultLbls = new Label[4];
    private readonly Label[] _buffSubLbls = new Label[4];
    private readonly Label[] _buffChargeLbls = new Label[4];
    private readonly Control[] _buffSpecs = new Control[4];
    private readonly Label[] _buffFooterLbls = new Label[4];

    private readonly PanelContainer[] _resCards = new PanelContainer[8];
    private readonly StyleBoxFlat[] _resCardStyles = new StyleBoxFlat[8];
    private readonly Label[] _resTitleLbls = new Label[8];
    private readonly Label[] _resValLbls = new Label[8];
    private readonly Label[] _resSubLbls = new Label[8];

    private StyleBoxFlat? _bgStyle;
    private float _appliedScale = -1f;
    private float _scale = 1f;
    private float[,]? _barDisplay;
    private float[,]? _barPeak;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bgPanel = GetNodeOrNull<PanelContainer>("BgPanel");
        _rootVBox = GetNodeOrNull<VBoxContainer>("BgPanel/BodyScroll/RootVBox");
        _buffHeader = GetNodeOrNull<Label>("BgPanel/BodyScroll/RootVBox/BuffHeader");
        _buffRow = GetNodeOrNull<HBoxContainer>("BgPanel/BodyScroll/RootVBox/BuffRow");
        _resHeader = GetNodeOrNull<Label>("BgPanel/BodyScroll/RootVBox/ResHeader");
        _resGrid = GetNodeOrNull<GridContainer>("BgPanel/BodyScroll/RootVBox/ResGrid");
        _dailyPanel = GetNodeOrNull<PanelContainer>("BgPanel/BodyScroll/RootVBox/DailyReportPanel");
        _dailyVBox = GetNodeOrNull<VBoxContainer>("BgPanel/BodyScroll/RootVBox/DailyReportPanel/DailyVBox");
        _dailyLabel = GetNodeOrNull<Label>("BgPanel/BodyScroll/RootVBox/DailyReportPanel/DailyVBox/DailyReportLabel");
        _lifetimeLabel = GetNodeOrNull<Label>("BgPanel/BodyScroll/RootVBox/DailyReportPanel/DailyVBox/LifetimeLabel");

        if (_bgPanel is not null) _bgPanel.GuiInput += OnPassthroughGuiInput;

        BuildBuffCards();
        BuildResourceCards();
        BuildStatsTable();

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_bgPanel is not null) _bgPanel.GuiInput -= OnPassthroughGuiInput;
        _bgStyle?.Dispose(); _bgStyle = null;
        _dailyStyle?.Dispose(); _dailyStyle = null;
        _statCellStyle?.Dispose(); _statCellStyle = null;
        _statHeaderCellStyle?.Dispose(); _statHeaderCellStyle = null;
        for (int i = 0; i < 4; i++) { _buffCardStyles[i]?.Dispose(); }
        for (int i = 0; i < 8; i++) { _resCardStyles[i]?.Dispose(); }
    }

    private void BuildBuffCards()
    {
        if (_buffRow is null) return;
        for (int g = 0; g < 4; g++)
        {
            int idx = g;
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };

            var r1 = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var title = new Label { Text = TrainSkin.Active[g].Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            var mult = new Label { Text = "×1.00", HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Ignore };
            r1.AddChild(title); r1.AddChild(mult);

            var r2 = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var sub = new Label { Text = GroupSubtitles[g], SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            var chg = new Label { Text = "충전 0%", HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Ignore };
            r2.AddChild(sub); r2.AddChild(chg);

            var spec = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            spec.Draw += () => DrawSpectrum(spec, idx);

            var footer = new Label { Text = "", ClipText = true, MouseFilter = MouseFilterEnum.Ignore };

            vbox.AddChild(r1); vbox.AddChild(r2); vbox.AddChild(spec); vbox.AddChild(footer);
            card.AddChild(vbox);
            _buffRow.AddChild(card);

            _buffCards[g] = card;
            _buffTitleLbls[g] = title;
            _buffMultLbls[g] = mult;
            _buffSubLbls[g] = sub;
            _buffChargeLbls[g] = chg;
            _buffSpecs[g] = spec;
            _buffFooterLbls[g] = footer;
        }
    }

    private void BuildResourceCards()
    {
        if (_resGrid is null) return;
        string[] titles = { "연료 (석탄)", "증기압", "주행 거리", "금화", "톱니", "기억 조각", "감정 재료", "운행 효율 요약" };
        for (int i = 0; i < 8; i++)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };

            var tLbl = new Label { Text = titles[i], ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            var vLbl = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
            var sLbl = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };

            vbox.AddChild(tLbl); vbox.AddChild(vLbl); vbox.AddChild(sLbl);
            card.AddChild(vbox);
            _resGrid.AddChild(card);

            _resCards[i] = card;
            _resTitleLbls[i] = tLbl;
            _resValLbls[i] = vLbl;
            _resSubLbls[i] = sLbl;
        }
    }

    private void BuildStatsTable()
    {
        if (_dailyVBox is null) return;
        if (_dailyLabel is not null) _dailyLabel.Visible = false;
        if (_lifetimeLabel is not null) _lifetimeLabel.Visible = false;

        _statsGrid = new GridContainer { Columns = 5, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        string[] keys = { "오늘", "타자", "집중", "정차", "구간", "누적", "타자", "집중", "정차", "메모 완료" };
        for (int i = 0; i < 10; i++)
        {
            bool isRowHeader = i == 0 || i == 5;
            var cell = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = isRowHeader ? 0.72f : 1.0f,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            vb.AddThemeConstantOverride("separation", 1);

            var kLbl = new Label { Text = keys[i], MouseFilter = MouseFilterEnum.Ignore };
            var vLbl = new Label { Text = "-", ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            vb.AddChild(kLbl);
            vb.AddChild(vLbl);
            cell.AddChild(vb);
            _statsGrid.AddChild(cell);

            _statCells[i] = cell;
            _statKeyLbls[i] = kLbl;
            _statValLbls[i] = vLbl;
        }
        _dailyVBox.AddChild(_statsGrid);
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;
        _scale = scale;

        int b1 = Math.Max(1, Mathf.RoundToInt(1f * scale));
        int bLeft = Math.Max(2, Mathf.RoundToInt(3f * scale));

        _bgStyle?.Dispose();
        _bgStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.PanelBg,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 4f * scale,
            ContentMarginBottom = 10f * scale,
        };
        _bgPanel?.AddThemeStyleboxOverride("panel", _bgStyle);

        _rootVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(6f * scale)));
        _buffRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _resGrid?.AddThemeConstantOverride("h_separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _resGrid?.AddThemeConstantOverride("v_separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));

        int hdrFs = UiStyle.FontPx(9.5f, scale, 8);
        if (_buffHeader is not null) { _buffHeader.AddThemeFontSizeOverride("font_size", hdrFs); _buffHeader.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }
        if (_resHeader is not null) { _resHeader.AddThemeFontSizeOverride("font_size", hdrFs); _resHeader.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }

        int titleFs = UiStyle.FontPx(10.2f, scale, 8);
        int valFs = UiStyle.FontPx(11f, scale, 9);
        int smallFs = UiStyle.FontPx(8.6f, scale, 7);

        for (int g = 0; g < 4; g++)
        {
            _buffCardStyles[g]?.Dispose();
            _buffCardStyles[g] = new StyleBoxFlat
            {
                BgColor = UiStyle.CardBg,
                BorderColor = UiStyle.BrassDim,
                BorderWidthLeft = b1,
                BorderWidthRight = b1,
                BorderWidthTop = b1,
                BorderWidthBottom = b1,
                ContentMarginLeft = 8f * scale,
                ContentMarginRight = 8f * scale,
                ContentMarginTop = 5f * scale,
                ContentMarginBottom = 5f * scale,
            };
            _buffCards[g].AddThemeStyleboxOverride("panel", _buffCardStyles[g]);
            _buffTitleLbls[g].AddThemeFontSizeOverride("font_size", titleFs);
            _buffTitleLbls[g].AddThemeColorOverride("font_color", TrainSkin.Active[g].Accent.Lightened(0.25f));
            _buffMultLbls[g].AddThemeFontSizeOverride("font_size", titleFs);
        if (_buffSubLbls[g] is not null)
            _buffSubLbls[g].Visible = false;
        if (_buffChargeLbls[g] is not null)
            _buffChargeLbls[g].Visible = false;
            _buffFooterLbls[g].AddThemeFontSizeOverride("font_size", smallFs);
            _buffFooterLbls[g].AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }

        Color[] accents =
        {
            TrainSkin.Active[ZoneType.Fuel].Accent,
            TrainSkin.Active[ZoneType.Engine].Accent,
            new Color(0.62f, 0.80f, 0.92f),
            UiStyle.BrassBright,
            TrainSkin.Active[ZoneType.Workshop].Accent,
            new Color(0.76f, 0.68f, 0.96f),
            UiStyle.SuccessMint,
            UiStyle.SuccessMint,
        };
        for (int i = 0; i < 8; i++)
        {
            Color acc = accents[i];
            _resCardStyles[i]?.Dispose();
            _resCardStyles[i] = new StyleBoxFlat
            {
                BgColor = UiStyle.CardBg,
                BorderColor = new Color(acc.R, acc.G, acc.B, 0.65f),
                BorderWidthLeft = bLeft,
                BorderWidthRight = b1,
                BorderWidthTop = b1,
                BorderWidthBottom = b1,
                ContentMarginLeft = 9f * scale,
                ContentMarginRight = 7f * scale,
                ContentMarginTop = 6f * scale,
                ContentMarginBottom = 6f * scale,
            };
            _resCards[i].AddThemeStyleboxOverride("panel", _resCardStyles[i]);
            _resCards[i].CustomMinimumSize = new Vector2(0f, Mathf.Round(66f * scale));
            _resTitleLbls[i].AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _resTitleLbls[i].AddThemeColorOverride("font_color", acc.Lightened(0.28f));
            _resValLbls[i].AddThemeFontSizeOverride("font_size", valFs);
            _resValLbls[i].AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _resSubLbls[i].AddThemeFontSizeOverride("font_size", smallFs);
            _resSubLbls[i].AddThemeColorOverride("font_color", UiStyle.TextSecondary);
        }

        _dailyStyle?.Dispose();
        _dailyStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.SubPanelBg,
            BorderColor = UiStyle.BrassDim,
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 6f * scale,
            ContentMarginRight = 6f * scale,
            ContentMarginTop = 5f * scale,
            ContentMarginBottom = 5f * scale,
        };
        _dailyPanel?.AddThemeStyleboxOverride("panel", _dailyStyle);

        _statCellStyle?.Dispose();
        _statCellStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.CardBg,
            BorderColor = new Color(UiStyle.BrassDim.R, UiStyle.BrassDim.G, UiStyle.BrassDim.B, 0.55f),
            BorderWidthLeft = b1,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 7f * scale,
            ContentMarginRight = 7f * scale,
            ContentMarginTop = 3f * scale,
            ContentMarginBottom = 3f * scale,
        };
        _statHeaderCellStyle?.Dispose();
        _statHeaderCellStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.18f, 0.15f, 0.24f, 0.96f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = bLeft,
            BorderWidthRight = b1,
            BorderWidthTop = b1,
            BorderWidthBottom = b1,
            ContentMarginLeft = 7f * scale,
            ContentMarginRight = 7f * scale,
            ContentMarginTop = 3f * scale,
            ContentMarginBottom = 3f * scale,
        };
        _statsGrid?.AddThemeConstantOverride("h_separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _statsGrid?.AddThemeConstantOverride("v_separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        for (int i = 0; i < 10; i++)
        {
            if (_statCells[i] is null) continue;
            bool isRowHeader = i == 0 || i == 5;
            _statCells[i].AddThemeStyleboxOverride("panel", isRowHeader ? _statHeaderCellStyle : _statCellStyle);
            _statKeyLbls[i].AddThemeFontSizeOverride("font_size", smallFs);
            _statKeyLbls[i].AddThemeColorOverride("font_color", isRowHeader ? UiStyle.BrassBright : UiStyle.TextMuted);
            _statValLbls[i].AddThemeFontSizeOverride("font_size", smallFs);
            _statValLbls[i].AddThemeColorOverride("font_color", i >= 5 ? UiStyle.BrassBright : UiStyle.TextPrimary);
        }
    }

    public void UpdateState(
        Rect2 contentRect,
        GameSession session,
        BuffSet buffs,
        float[,] barDisplay,
        float[,] barPeak,
        double now,
        float scale)
    {
        if (contentRect.Size.X <= 1f)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        _barDisplay = barDisplay;
        _barPeak = barPeak;

        Visible = true;
        Position = contentRect.Position;
        Size = contentRect.Size;
        if (_bgPanel is not null)
        {
            _bgPanel.Position = Vector2.Zero;
            _bgPanel.Size = contentRect.Size;
        }

        var sim = session.Simulation;
        var story = session.Story;

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            double level = buffs[group].Level(now);
            double mult = buffs[group].Multiplier(now);
            Color accent = TrainSkin.Active[g].Accent;

            bool hovered = _hoveredBuffIdx == g;
            _buffCardStyles[g].BgColor = hovered ? UiStyle.CardSelectedBg : UiStyle.CardBg;
            _buffCardStyles[g].BorderColor = hovered
                ? UiStyle.BrassBright
                : (level > 0.05 ? new Color(accent.R, accent.G, accent.B, 0.85f) : UiStyle.BrassDim);
            _buffMultLbls[g].Text = $"×{mult:0.00}";
            _buffMultLbls[g].AddThemeColorOverride("font_color", level > 0.01 ? UiStyle.BrassBright : UiStyle.TextSecondary);
            _buffChargeLbls[g].Text = $"충전 {level * 100:0}%";
            _buffFooterLbls[g].Text = g switch
            {
                0 => $"연료 {sim.FuelProductionPerMin(mult):0.00}/분",
                1 => $"속도 ×{sim.SpeedMultiplier(mult):0.00}",
                2 => $"운임 배율 ×{mult:0.00}",
                _ => $"톱니 {sim.GearProductionPerMin(mult):0.00}/분",
            };
            _buffSpecs[g].QueueRedraw();
        }

        double fuelBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Fuel)].Multiplier(now);
        double engBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Engine)].Multiplier(now);
        double workBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Workshop)].Multiplier(now);

        double fuelProd = sim.FuelProductionPerMin(fuelBuff);

        var daily = session.DailyStats;
        var life = session.LifetimeSnapshot;
        if (_statValLbls[0] is not null)
        {
            string shortDate = daily.DateKey.Length >= 5 ? daily.DateKey[^5..] : daily.DateKey;
            _statValLbls[0].Text = shortDate;
            _statValLbls[1].Text = $"{daily.KeystrokesToday:N0}";
            _statValLbls[2].Text = $"{daily.FocusSessionsCompleted}회 ({daily.FocusMinutesToday}분)";
            _statValLbls[3].Text = $"{daily.StopsToday}회";
            _statValLbls[4].Text = $"{sim.Section}구간";
            _statValLbls[5].Text = "전체";
            _statValLbls[6].Text = $"{life.TotalKeystrokes:N0}";
            _statValLbls[7].Text = $"{life.TotalFocusSessions:N0}회 ({life.TotalFocusMinutes:N0}분)";
            _statValLbls[8].Text = $"{sim.TotalStops:N0}회";
            _statValLbls[9].Text = $"{life.TotalTodosCompleted:N0}개";
        }
        double fuelBurn = sim.FuelBurnPerMin(engBuff);
        double fuelNet = fuelProd - fuelBurn;
        double speed = sim.SpeedMultiplier(engBuff);
        double gearProd = sim.GearProductionPerMin(workBuff);

        int reqMatCount = story.GetChapterForSection(sim.Section)?.Emotion?.RequiredMaterials?.Count ?? 2;
        int collectedMatCount = CountCollectedMaterialsForSection(session);

        _resValLbls[0].Text = $"{sim.FuelTank:0}/{sim.TankCapacity:0} ({sim.TankRatio * 100:0}%)";
        _resSubLbls[0].Text = $"수지 {(fuelNet >= 0 ? "+" : "")}{fuelNet:0.00}/분 · 초과 {sim.SurplusFuel:0}";

        _resValLbls[1].Text = $"속도 ×{speed:0.00}";
        _resSubLbls[1].Text = $"하중 ×{sim.LoadMultiplier:0.0} · 소비 {fuelBurn:0.00}/분";

        string remainText;
        if (sim.IsDockedAtStation)
            remainText = "정차 중";
        else if (speed > 0.01)
        {
            double remainMin = Math.Max(0.0, sim.CurrentLegDistance - sim.DistanceProgress) * EconomyRules.BaseStopMinutes / speed;
            remainText = remainMin >= 1.0 ? $"약 {remainMin:0.0}분" : $"약 {remainMin * 60.0:0}초";
        }
        else
            remainText = "정지";
        _resValLbls[2].Text = $"{sim.LegProgressRatio * 100:0}% ({remainText})";
        _resSubLbls[2].Text = $"다음 역: {sim.NextStationName}";

        _resValLbls[3].Text = $"{sim.Coins:N0} G";
        _resSubLbls[3].Text = sim.LastArrival is { } arr ? $"직전 정산 +{arr.TotalCoins:0}G" : "첫 역 도착 대기 중";

        _resValLbls[4].Text = $"{sim.Gears:0}/{sim.GearStorageCapacity:0}";
        _resSubLbls[4].Text = $"생산 {gearProd:0.00}/분";

        _resValLbls[5].Text = $"{story.MemoryFragments}개";
        _resSubLbls[5].Visible = false;

        _resValLbls[6].Text = $"{collectedMatCount} / {reqMatCount}종";
        _resSubLbls[6].Visible = false;

        double avgMinPerStop = speed > 0.01 ? sim.CurrentLegDistance * EconomyRules.BaseStopMinutes / speed : 0.0;
        string balanceTag = fuelNet >= -0.005 ? "연료 흑자" : "연료 적자";
        Color effColor = fuelNet >= -0.005 ? UiStyle.SuccessMint : UiStyle.AlertAmber;
        _resTitleLbls[7].AddThemeColorOverride("font_color", effColor.Lightened(0.25f));
        _resValLbls[7].Text = $"{balanceTag} ({(fuelNet >= 0 ? "+" : "")}{fuelNet:0.00}/분)";
        _resSubLbls[7].Text = $"역 간격 약 {avgMinPerStop:0.0}분 · 선실 {sim.TotalCabinCount}";

        Color[] resAccents =
        {
            TrainSkin.Active[ZoneType.Fuel].Accent,
            TrainSkin.Active[ZoneType.Engine].Accent,
            new Color(0.62f, 0.80f, 0.92f),
            UiStyle.BrassBright,
            TrainSkin.Active[ZoneType.Workshop].Accent,
            new Color(0.76f, 0.68f, 0.96f),
            UiStyle.SuccessMint,
            effColor,
        };
        for (int i = 0; i < 8; i++)
        {
            bool hov = _hoveredResIdx == i;
            Color acc = resAccents[i];
            _resCardStyles[i].BgColor = hov ? UiStyle.CardSelectedBg : UiStyle.CardBg;
            _resCardStyles[i].BorderColor = hov ? UiStyle.BrassBright : new Color(acc.R, acc.G, acc.B, i == 7 ? 0.72f : 0.65f);
        }
    }

    private void DrawSpectrum(Control canvas, int groupIndex)
    {
        if (_barDisplay is null || _barPeak is null) return;
        Vector2 sz = canvas.Size;
        if (sz.X < 8f || sz.Y < 8f) return;

        canvas.DrawRect(new Rect2(Vector2.Zero, sz), new Color(0.05f, 0.04f, 0.08f, 0.90f));
        Color accent = TrainSkin.Active[groupIndex].Accent;
        float pad = 3f * _scale;
        float w = MathF.Max(8f, sz.X - pad * 2f);
        float h = MathF.Max(8f, sz.Y - pad * 2f);
        float barGap = MathF.Max(2f, 3f * _scale);
        float barW = MathF.Max(2f, (w - barGap * (BarsPerGroup - 1)) / BarsPerGroup);
        float segGap = MathF.Max(1f, 1.5f * _scale);
        float segH = MathF.Max(1.5f, (h - segGap * (SegmentCount - 1)) / SegmentCount);

        Color inactiveCol = new(accent.R * 0.22f, accent.G * 0.22f, accent.B * 0.22f, 0.45f);
        Color peakCol = accent.Lightened(0.45f);

        for (int b = 0; b < BarsPerGroup; b++)
        {
            float bx = pad + b * (barW + barGap);
            float val = Mathf.Clamp(_barDisplay[groupIndex, b], 0f, 1f);
            float peak = Mathf.Clamp(_barPeak[groupIndex, b], 0f, 1f);
            int lit = Mathf.RoundToInt(val * SegmentCount);
            int peakSeg = peak > 0.02f ? Mathf.Clamp(Mathf.CeilToInt(peak * SegmentCount) - 1, 0, SegmentCount - 1) : -1;

            for (int s = 0; s < SegmentCount; s++)
            {
                float sy = sz.Y - pad - (s + 1) * segH - s * segGap;
                Color col = s < lit
                    ? accent.Lerp(UiStyle.BrassBright, ((float)s / Math.Max(1, SegmentCount - 1)) * 0.35f)
                    : (s == peakSeg ? peakCol : inactiveCol);
                canvas.DrawRect(new Rect2(bx, sy, barW, segH), col);
            }
        }
    }

    public void ClearHoverHighlight()
    {
        _hoveredBuffIdx = -1;
        _hoveredResIdx = -1;
    }

    public bool TryGetHoverTooltip(
        Vector2 localMouse,
        GameSession session,
        BuffSet buffs,
        UiGlossary glossary,
        double now,
        out TooltipContent content)
    {
        content = default;
        _hoveredBuffIdx = -1;
        _hoveredResIdx = -1;
        if (!Visible) return false;

        var sim = session.Simulation;
        var story = session.Story;

        for (int g = 0; g < 4; g++)
        {
            if (!_buffCards[g].GetGlobalRect().HasPoint(localMouse)) continue;
            _hoveredBuffIdx = g;
            var group = (KeyGroup)(g + 1);
            double lvl = buffs[group].Level(now);
            double mult = buffs[group].Multiplier(now);
            string live = g switch
            {
                0 => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 연료 {sim.FuelProductionPerMin(mult):0.00}/분",
                1 => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 속도 ×{sim.SpeedMultiplier(mult):0.00}",
                2 => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 역 도착 운임 반영",
                _ => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 톱니 {sim.GearProductionPerMin(mult):0.00}/분",
            };
            content = glossary.GetTooltip(GroupGlossaryKeys[g], live, TrainSkin.Active[g].Name);
            return true;
        }

        double fuelBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Fuel)].Multiplier(now);
        double engBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Engine)].Multiplier(now);
        double workBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Workshop)].Multiplier(now);
        double fuelProd = sim.FuelProductionPerMin(fuelBuff);
        double fuelBurn = sim.FuelBurnPerMin(engBuff);

        for (int i = 0; i < 7; i++)
        {
            if (!_resCards[i].GetGlobalRect().HasPoint(localMouse)) continue;
            _hoveredResIdx = i;
            string live = i switch
            {
                0 => $"생산 {fuelProd:0.00}/분 · 소비 {fuelBurn:0.00}/분 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0} (재출발 기준 {sim.RestartFuelThreshold:0})",
                1 => $"현재 속도 ×{sim.SpeedMultiplier(engBuff):0.00} · 하중 ×{sim.LoadMultiplier:0.0} · 소비 {fuelBurn:0.00}/분",
                2 => $"진행 {sim.DistanceProgress:0.0}/{sim.CurrentLegDistance:0.0} ({sim.LegProgressRatio * 100:0}%) · 다음 역: {sim.NextStationName}",
                3 => sim.LastArrival is { } arr
                    ? $"보유 {sim.Coins:N0}G · 직전 역 +{arr.TotalCoins:0}G (운임 {arr.FareEarned:0} + 연료 {arr.FuelSoldCoins:0} + 톱니 {arr.GearSoldCoins:0})"
                    : $"보유 {sim.Coins:N0}G · 첫 역 도착 정산 대기 중",
                4 => $"보유 {sim.Gears:0}/{sim.GearStorageCapacity:0} · 현재 생산 {sim.GearProductionPerMin(workBuff):0.00}/분",
                5 => $"보유 {story.MemoryFragments}개 · 완료 사연 {story.CompletedStoryIds.Count}건",
                _ => $"현재 구간 수집 {CountCollectedMaterialsForSection(session)} / {story.GetChapterForSection(sim.Section)?.Emotion?.RequiredMaterials?.Count ?? 2}종",
            };
            content = glossary.GetTooltip(ResourceGlossaryKeys[i], live);
            return true;
        }

        if (_resCards[7].GetGlobalRect().HasPoint(localMouse))
        {
            _hoveredResIdx = 7;
            double net = fuelProd - fuelBurn;
            double speed = sim.SpeedMultiplier(engBuff);
            double avgMin = speed > 0.01 ? sim.CurrentLegDistance * EconomyRules.BaseStopMinutes / speed : 0.0;
            string statusDesc = net >= -0.005
                ? "현재 연료 생산이 소비를 감당해 장시간 방치해도 선로 위 정지 없이 달립니다."
                : "현재 연료 소비가 생산보다 많습니다. 탱크가 바닥나기 전에 연료실 강화나 역 연료 구매를 권장합니다.";
            content = new TooltipContent(
                "ops_efficiency",
                "운행 효율 요약",
                "실시간 진단",
                statusDesc,
                $"하중 배율 ×{sim.LoadMultiplier:0.00} (선실 {sim.TotalCabinCount}개 · {sim.TotalVisualCarCount}칸)  |  구간 {sim.Section} 정차 {sim.SectionStops}회",
                $"연료 수지 {(net >= 0 ? "+" : "")}{net:0.00}/분 · 현재 속도 기준 역 간격 약 {avgMin:0.0}분");
            return true;
        }

        return false;
    }

    private static int CountCollectedMaterialsForSection(GameSession session)
    {
        var req = session.Story.GetChapterForSection(session.Simulation.Section)?.Emotion?.RequiredMaterials;
        if (req is null || req.Count == 0) return session.Story.CollectedMaterials.Count;
        int count = 0;
        for (int i = 0; i < req.Count; i++)
            if (session.Story.CollectedMaterials.Contains(req[i])) count++;
        return count;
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
