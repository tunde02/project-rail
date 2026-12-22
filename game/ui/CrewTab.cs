using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 확장 5탭 '승무원 관리' 탭 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-11).
/// 0구간 도트 초상화 TextureRect 적용 + 좌측 승무원 목록 + 우측 상세·4구역 배치 보드.
/// </summary>
public partial class CrewTab : Control
{
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _bgPanel;
    private VBoxContainer? _rootVBox;
    private PanelContainer? _summaryBar;
    private Label? _leftSummary;
    private Label? _rightHint;
    private HBoxContainer? _bodySplit;
    private PanelContainer? _listPanel;
    private VBoxContainer? _listVBox;
    private VBoxContainer? _rightCol;
    private PanelContainer? _detailCard;
    private HBoxContainer? _detailHBox;
    private TextureRect? _portraitRect;
    private Label? _detailTitle;
    private Label? _detailSub;
    private Label? _detailSummary;
    private Button? _autoAssignBtn;
    private Button? _unassignBtn;
    private PanelContainer? _zonesPanel;
    private VBoxContainer? _zonesVBox;
    private Label? _feedbackLabel;

    private StyleBoxFlat? _bgStyle;
    private StyleBoxFlat? _cardStyle;
    private StyleBoxFlat? _subPanelStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnActiveStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private StyleBoxFlat? _itemSelectedStyle;

    private string? _selectedCrewId;
    private string? _feedbackText;
    private double _feedbackUntil;
    private GameSession? _lastSession;
    private double _lastNow;
    private float _appliedScale = -1f;
    private float _scale = 1f;
    private string _lastStateSignature = "";

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bgPanel = GetNodeOrNull<PanelContainer>("BgPanel");
        _rootVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox");
        _summaryBar = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/SummaryBar");
        _leftSummary = GetNodeOrNull<Label>("BgPanel/RootVBox/SummaryBar/SummaryHBox/LeftSummary");
        _rightHint = GetNodeOrNull<Label>("BgPanel/RootVBox/SummaryBar/SummaryHBox/RightHint");
        _bodySplit = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/BodySplit");
        _listPanel = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/ListPanel");
        _listVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/ListPanel/ListScroll/ListVBox");
        _rightCol = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/RightCol");
        _detailCard = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard");
        _detailHBox = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox");
        _portraitRect = GetNodeOrNull<TextureRect>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox/PortraitRect");
        _detailTitle = GetNodeOrNull<Label>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox/DetailInfo/DetailTitle");
        _detailSub = GetNodeOrNull<Label>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox/DetailInfo/DetailSub");
        _detailSummary = GetNodeOrNull<Label>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox/DetailInfo/DetailSummary");
        _autoAssignBtn = GetNodeOrNull<Button>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox/DetailBtns/AutoAssignBtn");
        _unassignBtn = GetNodeOrNull<Button>("BgPanel/RootVBox/BodySplit/RightCol/DetailCard/DetailHBox/DetailBtns/UnassignBtn");
        _zonesPanel = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/RightCol/ZonesPanel");
        _zonesVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/RightCol/ZonesPanel/ZonesScroll/ZonesVBox");
        _feedbackLabel = GetNodeOrNull<Label>("BgPanel/RootVBox/FeedbackLabel");

        if (_bgPanel is not null) _bgPanel.GuiInput += OnPassthroughGuiInput;
        if (_autoAssignBtn is not null) { _autoAssignBtn.FocusMode = FocusModeEnum.None; _autoAssignBtn.Pressed += OnAutoAssign; _autoAssignBtn.GuiInput += OnPassthroughGuiInput; }
        if (_unassignBtn is not null) { _unassignBtn.FocusMode = FocusModeEnum.None; _unassignBtn.Pressed += OnUnassign; _unassignBtn.GuiInput += OnPassthroughGuiInput; }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_portraitRect is not null) _portraitRect.Texture = null;
        if (_bgPanel is not null) _bgPanel.GuiInput -= OnPassthroughGuiInput;
        if (_autoAssignBtn is not null) { _autoAssignBtn.Pressed -= OnAutoAssign; _autoAssignBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_unassignBtn is not null) { _unassignBtn.Pressed -= OnUnassign; _unassignBtn.GuiInput -= OnPassthroughGuiInput; }

        _bgStyle?.Dispose(); _bgStyle = null;
        _cardStyle?.Dispose(); _cardStyle = null;
        _subPanelStyle?.Dispose(); _subPanelStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnActiveStyle?.Dispose(); _btnActiveStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
        _itemSelectedStyle?.Dispose(); _itemSelectedStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;
        _scale = scale;

        int b1 = Math.Max(1, Mathf.RoundToInt(1f * scale));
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

        _bgStyle?.Dispose();
        _bgStyle = new StyleBoxFlat
        {
            BgColor = UiStyle.PanelBg,
            ContentMarginLeft = 10f * scale,
            ContentMarginRight = 10f * scale,
            ContentMarginTop = 4f * scale,
            ContentMarginBottom = 8f * scale,
        };
        _bgPanel?.AddThemeStyleboxOverride("panel", _bgStyle);

        _cardStyle?.Dispose(); _cardStyle = Box(UiStyle.CardBg, UiStyle.BrassDim, 8f, 6f);
        _subPanelStyle?.Dispose(); _subPanelStyle = Box(UiStyle.SubPanelBg, UiStyle.BrassDim, 6f, 6f);
        _btnNormalStyle?.Dispose(); _btnNormalStyle = Box(new Color(0.16f, 0.15f, 0.22f, 0.94f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.55f), 8f, 3f);
        _btnActiveStyle?.Dispose(); _btnActiveStyle = Box(new Color(0.36f, 0.27f, 0.14f, 0.96f), UiStyle.BrassBright, 8f, 3f);
        _btnHoverStyle?.Dispose(); _btnHoverStyle = Box(new Color(0.24f, 0.21f, 0.30f, 0.98f), UiStyle.BrassBright, 8f, 3f);
        _itemSelectedStyle?.Dispose(); _itemSelectedStyle = Box(UiStyle.CardSelectedBg, UiStyle.BrassBright, 8f, 5f);

        _summaryBar?.AddThemeStyleboxOverride("panel", _cardStyle);
        _listPanel?.AddThemeStyleboxOverride("panel", _subPanelStyle);
        _detailCard?.AddThemeStyleboxOverride("panel", _cardStyle);
        _zonesPanel?.AddThemeStyleboxOverride("panel", _subPanelStyle);

        _rootVBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));
        _bodySplit?.AddThemeConstantOverride("separation", Math.Max(5, Mathf.RoundToInt(10f * scale)));
        _rightCol?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));
        _detailHBox?.AddThemeConstantOverride("separation", Math.Max(6, Mathf.RoundToInt(10f * scale)));
        _listVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _zonesVBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(7f * scale)));

        if (_leftSummary is not null) { _leftSummary.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, scale, 8)); _leftSummary.AddThemeColorOverride("font_color", UiStyle.TextPrimary); }
        if (_rightHint is not null) { _rightHint.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8)); _rightHint.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }
        if (_portraitRect is not null) _portraitRect.CustomMinimumSize = new Vector2(Mathf.Round(56f * scale), Mathf.Round(56f * scale));
        if (_detailTitle is not null) { _detailTitle.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(11f, scale, 9)); _detailTitle.AddThemeColorOverride("font_color", UiStyle.BrassBright); }
        if (_detailSub is not null) { _detailSub.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, scale, 8)); _detailSub.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }
        if (_detailSummary is not null) { _detailSummary.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8)); _detailSummary.AddThemeColorOverride("font_color", UiStyle.TextMuted); }

        foreach (var b in new[] { _autoAssignBtn, _unassignBtn })
        {
            if (b is null) continue;
            b.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, scale, 8));
            b.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            b.AddThemeStyleboxOverride("pressed", _btnActiveStyle);
        }

        if (_feedbackLabel is not null)
            _feedbackLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));

        _lastStateSignature = "";
    }

    public void UpdateState(Rect2 contentRect, GameSession session, double now, float scale)
    {
        if (contentRect.Size.X <= 1f)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        _lastSession = session;
        _lastNow = now;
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

        int assignedCount = 0;
        for (int i = 0; i < sim.Crew.Count; i++)
            if (sim.Crew[i].IsAssigned) assignedCount++;

        double nextCost = sim.NextStoryCrewPlacementCost;
        string costText = nextCost <= 0.0 ? "무료 (0G)" : $"{nextCost:0}G";
        if (_summaryBar is not null) _summaryBar.Visible = false;

        if (_feedbackLabel is not null)
        {
            if (_feedbackText is not null && now <= _feedbackUntil)
            {
                _feedbackLabel.Visible = true;
                _feedbackLabel.Text = _feedbackText;
                _feedbackLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
            }
            else
            {
                _feedbackLabel.Text = "";
                _feedbackLabel.Visible = false;
            }
        }

        var selected = ResolveSelectedCrew(sim);

        // 상태 변경 시그니처가 바뀔 때만 목록/보드 재구축
        var sb = new System.Text.StringBuilder();
        sb.Append(sim.Crew.Count).Append('|').Append(_selectedCrewId).Append('|').Append((int)sim.Coins / 10).Append('|').Append(_scale.ToString("0.00"));
        for (int i = 0; i < sim.Crew.Count; i++)
            sb.Append('|').Append(sim.Crew[i].Id).Append(':').Append(sim.Crew[i].AssignedZone).Append(':').Append(sim.Crew[i].IsPlacementSettled);
        for (int z = 0; z < 4; z++)
        {
            var zs = sim.ZoneOf((ZoneType)z);
            sb.Append('|').Append(zs.Level).Append('/').Append(zs.Cabins).Append('/').Append(zs.StoryCrew);
        }
        string sig = sb.ToString();
        if (sig == _lastStateSignature) return;
        _lastStateSignature = sig;

        RebuildCrewList(sim, story, selected);
        RebuildDetailCard(sim, story, selected);
        RebuildZonesBoard(sim, selected);
    }

    private void RebuildCrewList(TrainSimulation sim, DesktopRail.Core.Story.StoryEngine story, CrewMember? selected)
    {
        if (_listVBox is null) return;
        ClearChildren(_listVBox);

        if (sim.Crew.Count == 0)
        {
            var lbl = new Label
            {
                Text = "합류한 승무원이 없습니다.\n\n정류장 사연을 진행하면 합류합니다.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            lbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, _scale, 8));
            lbl.AddThemeColorOverride("font_color", UiStyle.TextMuted);
            _listVBox.AddChild(lbl);
            return;
        }

        for (int i = 0; i < sim.Crew.Count; i++)
        {
            var member = sim.Crew[i];
            bool isSel = selected is not null && string.Equals(selected.Id, member.Id, StringComparison.Ordinal);
            var def = story.GetCrewDef(member.Id);
            string role = def?.Role ?? (member.Kind == CrewKind.Story ? "사연 승무원" : "일반 승무원");

            string badge;
            Color badgeCol;
            if (member.IsAssigned && member.AssignedZone is { } z)
            {
                badge = $"● {UiStyle.ZoneName(z)} 배치 중 (×{sim.ZoneOf(z).CrewMultiplier:0.00})";
                badgeCol = UiStyle.SuccessMint;
            }
            else if (member.IsPlacementSettled)
            {
                badge = "○ 대기 중 · 재배치 무료";
                badgeCol = new Color(0.60f, 0.84f, 0.96f);
            }
            else
            {
                double cost = sim.NextStoryCrewPlacementCost;
                badge = cost <= 0.0 ? "○ 대기 중 · 최초 배치 무료" : $"○ 대기 중 · 최초 배치 {cost:0}G";
                badgeCol = UiStyle.AlertAmber;
            }

            var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            card.AddThemeStyleboxOverride("panel", isSel ? _itemSelectedStyle : _cardStyle);
            string id = member.Id;
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    _selectedCrewId = id;
                    _lastStateSignature = "";
                }
                else
                {
                    OnPassthroughGuiInput(e);
                }
            };

            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * _scale)));

            Texture2D? portrait = ArtAssets.LoadPortrait("crew", null, member.Name, def?.PortraitKey);
            if (portrait is not null)
            {
                var tr = new TextureRect
                {
                    Texture = portrait,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(Mathf.Round(42f * _scale), Mathf.Round(42f * _scale)),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                row.AddChild(tr);
            }

            var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            vbox.AddThemeConstantOverride("separation", 1);

            var nameLbl = new Label { Text = member.Name, MouseFilter = MouseFilterEnum.Ignore };
            nameLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.8f, _scale, 9));
            nameLbl.AddThemeColorOverride("font_color", UiStyle.TextPrimary);

            var roleLbl = new Label { Text = role, ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            roleLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.8f, _scale, 7));
            roleLbl.AddThemeColorOverride("font_color", UiStyle.TextSecondary);

            var badgeLbl = new Label { Text = badge, ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
            badgeLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.8f, _scale, 7));
            badgeLbl.AddThemeColorOverride("font_color", badgeCol);

            vbox.AddChild(nameLbl);
            vbox.AddChild(roleLbl);
            vbox.AddChild(badgeLbl);
            row.AddChild(vbox);
            card.AddChild(row);
            _listVBox.AddChild(card);
        }
    }

    private void RebuildDetailCard(TrainSimulation sim, DesktopRail.Core.Story.StoryEngine story, CrewMember? selected)
    {
        if (selected is null)
        {
            if (_detailCard is not null) _detailCard.Visible = false;
            return;
        }
        if (_detailCard is not null) _detailCard.Visible = true;
        if (_detailSub is not null) _detailSub.Visible = true;
        if (_detailSummary is not null) _detailSummary.Visible = true;

        var def = story.GetCrewDef(selected.Id);
        Texture2D? portrait = ArtAssets.LoadPortrait("crew", null, selected.Name, def?.PortraitKey);
        if (_portraitRect is not null)
        {
            _portraitRect.Visible = portrait is not null;
            _portraitRect.Texture = portrait;
        }

        string prefText = def is not null ? $"선호 구역: {UiStyle.ZoneName(def.PreferredZone)}" : "전 구역 배치 가능";
        string settleText = selected.IsPlacementSettled
            ? "정산 완료 (무료 재배치)"
            : sim.NextStoryCrewPlacementCost <= 0.0
                ? "최초 배치 무료 (0G)"
                : $"최초 배치 {sim.NextStoryCrewPlacementCost:0}G";

        if (_detailTitle is not null) _detailTitle.Text = $"{selected.Name}  —  {def?.Role ?? "열차 승무원"}";
        if (_detailSub is not null) _detailSub.Text = $"{prefText}  |  {settleText}";
        if (_detailSummary is not null) _detailSummary.Text = def?.Summary ?? "";

        if (_autoAssignBtn is not null)
        {
            _autoAssignBtn.Visible = true;
            _autoAssignBtn.AddThemeStyleboxOverride("normal", !selected.IsAssigned ? _btnActiveStyle : _btnNormalStyle);
            _autoAssignBtn.AddThemeColorOverride("font_color", !selected.IsAssigned ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);
        }
        if (_unassignBtn is not null)
        {
            _unassignBtn.Visible = selected.IsAssigned;
            _unassignBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            _unassignBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
    }

    private void RebuildZonesBoard(TrainSimulation sim, CrewMember? selected)
    {
        if (_zonesVBox is null) return;
        ClearChildren(_zonesVBox);

        // 승무원은 어느 구역에 배치하든 효과가 동일하므로 복잡한 효과 미리보기 대신 2×2 단순 슬롯 보드로 표시한다.
        var grid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        grid.AddThemeConstantOverride("h_separation", Math.Max(6, Mathf.RoundToInt(8f * _scale)));
        grid.AddThemeConstantOverride("v_separation", Math.Max(6, Mathf.RoundToInt(8f * _scale)));

        for (int z = 0; z < EconomyRules.DefaultCrewZoneOrder.Length; z++)
        {
            var zone = EconomyRules.DefaultCrewZoneOrder[z];
            var zs = sim.ZoneOf(zone);

            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, Mathf.Round(76f * _scale)),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            card.AddThemeStyleboxOverride("panel", _cardStyle);

            var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            vbox.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * _scale)));

            var topRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var zoneLbl = new Label
            {
                Text = UiStyle.ZoneName(zone),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            zoneLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.2f, _scale, 8));
            zoneLbl.AddThemeColorOverride("font_color", UiStyle.ZoneAccent(zone).Lightened(0.25f));

            string slotText = zs.CrewMultiplier > 1.001
                ? $"{zs.StoryCrew}/{zs.StoryCrewCapacity} (×{zs.CrewMultiplier:0.00})"
                : $"{zs.StoryCrew}/{zs.StoryCrewCapacity}";
            var slotLbl = new Label
            {
                Text = slotText,
                HorizontalAlignment = HorizontalAlignment.Right,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            slotLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, _scale, 8));
            slotLbl.AddThemeColorOverride("font_color", zs.StoryCrew > 0 ? UiStyle.SuccessMint : UiStyle.TextSecondary);
            topRow.AddChild(zoneLbl);
            topRow.AddChild(slotLbl);
            vbox.AddChild(topRow);

            string crewNames = FormatAssignedCrewNames(sim.Crew, zone) ?? "빈 자리";
            var namesLbl = new Label
            {
                Text = crewNames,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            namesLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, _scale, 8));
            namesLbl.AddThemeColorOverride("font_color", zs.StoryCrew > 0 ? UiStyle.TextPrimary : UiStyle.TextMuted);
            vbox.AddChild(namesLbl);

            if (selected is not null)
            {
                bool alreadyHere = selected.AssignedZone == zone;
                int maxSlots = selected.Kind == CrewKind.Story ? zs.StoryCrewCapacity : zs.GeneralCrewCapacity;
                int othersHere = CountOtherCrewInZone(sim.Crew, selected, zone);
                bool full = othersHere >= maxSlots;

                string btnLabel;
                bool enabled;
                bool highlighted = false;

                if (alreadyHere) { btnLabel = "배치됨 ✓"; enabled = false; highlighted = true; }
                else if (full) { btnLabel = "만석"; enabled = false; }
                else if (selected.IsPlacementSettled) { btnLabel = selected.IsAssigned ? "이동" : "배치"; enabled = true; }
                else
                {
                    double cost = sim.NextStoryCrewPlacementCost;
                    btnLabel = cost <= 0.0 ? "배치 (무료)" : $"배치 ({cost:0}G)";
                    enabled = cost <= 0.0 || sim.Coins + 1e-9 >= cost;
                    highlighted = cost <= 0.0;
                }

                var btn = new Button
                {
                    FocusMode = FocusModeEnum.None,
                    Text = btnLabel,
                    Disabled = !enabled,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0f, Mathf.Round(24f * _scale)),
                };
                btn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, _scale, 8));
                btn.AddThemeStyleboxOverride("normal", highlighted ? _btnActiveStyle : _btnNormalStyle);
                btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
                btn.AddThemeColorOverride("font_color", highlighted ? new Color(1f, 0.95f, 0.80f) : (enabled ? UiStyle.TextPrimary : UiStyle.TextMuted));
                var targetZone = zone;
                btn.Pressed += () =>
                {
                    if (_lastSession is null) return;
                    var sel = ResolveSelectedCrew(_lastSession.Simulation);
                    if (sel is not null)
                    {
                        TryAssignAndReport(_lastSession.Simulation, sel, targetZone, _lastNow);
                        _lastStateSignature = "";
                    }
                };
                vbox.AddChild(btn);
            }

            card.AddChild(vbox);
            grid.AddChild(card);
        }

        _zonesVBox.AddChild(grid);
    }

    private void OnAutoAssign()
    {
        if (_lastSession is null) return;
        var sim = _lastSession.Simulation;
        var selected = ResolveSelectedCrew(sim);
        if (selected is null) return;
        var zone = sim.SuggestCrewSlot(selected.Kind);
        if (zone is null)
            ShowFeedback("배치할 수 있는 빈 승무원 자리가 없습니다. (선실 5개마다 자리 +2)", _lastNow);
        else
            TryAssignAndReport(sim, selected, zone.Value, _lastNow);
        _lastStateSignature = "";
    }

    private void OnUnassign()
    {
        if (_lastSession is null) return;
        var sim = _lastSession.Simulation;
        var selected = ResolveSelectedCrew(sim);
        if (selected is not null && sim.UnassignCrew(selected.Id))
        {
            AudioController.TryPlaySfx("crew_assign");
            ShowFeedback($"{selected.Name} 배치를 해제했습니다. (재배치는 무료입니다)", _lastNow);
        }
        _lastStateSignature = "";
    }

    private void TryAssignAndReport(TrainSimulation sim, CrewMember member, ZoneType zone, double now)
    {
        bool wasSettled = member.IsPlacementSettled;
        double cost = (!wasSettled && member.Kind == CrewKind.Story) ? sim.NextStoryCrewPlacementCost : 0.0;
        var res = sim.TryAssignCrew(member.Id, zone);
        string dest = UiStyle.ZoneName(zone);
        switch (res)
        {
            case CrewAssignResult.Success:
                AudioController.TryPlaySfx("crew_assign");
                string costNote = wasSettled ? "무료 재배치 완료" : cost <= 0.0 ? "첫 승무원 무료 배치 완료" : $"{cost:0}G 정산 배치 완료 (이후 재배치 무료)";
                ShowFeedback($"{member.Name} → {dest} ({costNote})", now);
                break;
            case CrewAssignResult.AlreadyAssignedHere:
                AudioController.TryPlaySfx("ui_click");
                ShowFeedback($"{member.Name}은(는) 이미 {dest}에 배치되어 있습니다.", now);
                break;
            case CrewAssignResult.ZoneSlotFull:
                AudioController.TryPlaySfx("denied");
                ShowFeedback($"{dest} 승무원 자리가 가득 찼습니다(선실 5개마다 자리 +2).", now);
                break;
            case CrewAssignResult.InsufficientCoins:
                AudioController.TryPlaySfx("denied");
                ShowFeedback($"금화가 부족합니다(최초 배치 비용 {cost:0}G, 보유 {sim.Coins:0}G).", now);
                break;
            default:
                AudioController.TryPlaySfx("denied");
                ShowFeedback("배치에 실패했습니다.", now);
                break;
        }
    }

    private CrewMember? ResolveSelectedCrew(TrainSimulation sim)
    {
        if (sim.Crew.Count == 0) { _selectedCrewId = null; return null; }
        if (_selectedCrewId is not null)
        {
            for (int i = 0; i < sim.Crew.Count; i++)
                if (string.Equals(sim.Crew[i].Id, _selectedCrewId, StringComparison.Ordinal))
                    return sim.Crew[i];
        }
        _selectedCrewId = sim.Crew[0].Id;
        return sim.Crew[0];
    }

    private static int CountOtherCrewInZone(IReadOnlyList<CrewMember> crew, CrewMember selected, ZoneType zone)
    {
        int count = 0;
        for (int i = 0; i < crew.Count; i++)
            if (crew[i] != selected && crew[i].Kind == selected.Kind && crew[i].AssignedZone == zone)
                count++;
        return count;
    }

    private static string? FormatAssignedCrewNames(IReadOnlyList<CrewMember> crew, ZoneType zone)
    {
        var names = new List<string>();
        for (int i = 0; i < crew.Count; i++)
            if (crew[i].AssignedZone == zone) names.Add(crew[i].Name);
        return names.Count > 0 ? string.Join(", ", names) : null;
    }

    private void ShowFeedback(string text, double now) { _feedbackText = text; _feedbackUntil = now + 3.2; }

    private static void ClearChildren(Node parent)
    {
        for (int i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            parent.RemoveChild(child);
            child.QueueFree();
        }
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
