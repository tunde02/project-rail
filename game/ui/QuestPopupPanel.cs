using System;
using System.Collections.Generic;
using System.Text;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 단편 승객 퀘스트 팝업 Control 장면(COMPANION_V2_TECH 6.4절).
/// - [의뢰] 여는 버튼(메모 버튼 왼쪽)과 우측 도킹 팝업 본문을 함께 가진다. 도트 아이콘 텍스처만 쓴다(컬러 이모지 금지).
/// - 제안 카드: 남은 제안 시간·기한·보상과 [수락]/[거절]. 진행 카드: 진행 바·남은 시간·동종 대기 안내와 유형별 버튼.
/// - 모든 버튼은 FocusMode=None이다(WS_EX_NOACTIVATE 유지). 우클릭·휠클릭은 Main 메뉴로 넘긴다.
/// - 카드 순서는 완료 가능 → 제안 → 진행 중이다.
/// - 카드는 구조 키(인스턴스·상태·대기 여부)가 바뀔 때만 다시 만들고, 진행·남은 시간은 제자리에서 갱신한다.
/// </summary>
public partial class QuestPopupPanel : Control
{
    public event Action? OpenTogglePressed;
    public event Action? CloseRequested;
    public event Action<string>? AcceptRequested;
    public event Action<string>? DeclineRequested;
    public event Action<string>? AbandonRequested;
    /// <summary>[완료]·[납품 &amp; 완료].</summary>
    public event Action<string>? CompleteRequested;
    /// <summary>[이야기 듣기].</summary>
    public event Action<string>? StoryRequested;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    /// <summary>의뢰 아이콘(편지 묶음 도트 아이콘).</summary>
    public const string QuestIconName = "art_mail_bundle";

    private Button? _openBtn;
    private PanelContainer? _panel;
    private VBoxContainer? _vbox;
    private HBoxContainer? _headerRow;
    private TextureRect? _iconRect;
    private Label? _titleLabel;
    private Button? _closeBtn;
    private Label? _statusLabel;
    private ScrollContainer? _scroll;
    private VBoxContainer? _listVBox;
    private Label? _emptyLabel;
    private Label? _hintLabel;

    private sealed class CardRefs
    {
        public ProgressBar? Bar;
        public Label? CountLabel;
        public Label? InfoLabel;
    }

    private readonly List<Control> _cards = new();
    private readonly Dictionary<string, CardRefs> _cardRefs = new(StringComparer.Ordinal);
    private string _rowsKey = "";
    private float _appliedScale = -1f;
    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _cardStyle;
    private StyleBoxFlat? _cardReadyStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private StyleBoxFlat? _btnAccentStyle;
    private StyleBoxFlat? _openNormalStyle;
    private StyleBoxFlat? _barBgStyle;
    private StyleBoxFlat? _barFillStyle;
    private double _statusUntil;
    /// <summary>낮은 팝업(일반 바)에서는 카드 설명 줄을 접고 툴팁으로 돌린다.</summary>
    private bool _compactCards;

    public bool IsOpen { get; private set; }

    public Rect2 PanelRect =>
        Visible && _panel is { Visible: true } ? new Rect2(_panel.Position, _panel.Size) : new Rect2();

    public Rect2 OpenButtonRect =>
        Visible && _openBtn is { Visible: true } ? new Rect2(_openBtn.Position, _openBtn.Size) : new Rect2();

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _openBtn = GetNodeOrNull<Button>("OpenButton");
        _panel = GetNodeOrNull<PanelContainer>("Panel");
        _vbox = GetNodeOrNull<VBoxContainer>("Panel/VBox");
        _headerRow = GetNodeOrNull<HBoxContainer>("Panel/VBox/HeaderRow");
        _iconRect = GetNodeOrNull<TextureRect>("Panel/VBox/HeaderRow/IconRect");
        _titleLabel = GetNodeOrNull<Label>("Panel/VBox/HeaderRow/TitleLabel");
        _closeBtn = GetNodeOrNull<Button>("Panel/VBox/HeaderRow/CloseButton");
        _statusLabel = GetNodeOrNull<Label>("Panel/VBox/StatusLabel");
        _scroll = GetNodeOrNull<ScrollContainer>("Panel/VBox/Scroll");
        _listVBox = GetNodeOrNull<VBoxContainer>("Panel/VBox/Scroll/ListVBox");
        _emptyLabel = GetNodeOrNull<Label>("Panel/VBox/Scroll/ListVBox/EmptyLabel");
        _hintLabel = GetNodeOrNull<Label>("Panel/VBox/HintLabel");

        var icon = ArtAssets.LoadIcon(QuestIconName);
        if (_iconRect is not null) _iconRect.Texture = icon;
        if (_openBtn is not null) _openBtn.Icon = icon;

        WireButton(_openBtn, OnOpenPressed);
        WireButton(_closeBtn, OnClosePressed);
        if (_panel is not null) _panel.GuiInput += OnPassthroughGuiInput;

        Visible = true;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        UnwireButton(_openBtn, OnOpenPressed);
        UnwireButton(_closeBtn, OnClosePressed);
        if (_panel is not null) _panel.GuiInput -= OnPassthroughGuiInput;
        if (_iconRect is not null) _iconRect.Texture = null;
        if (_openBtn is not null) _openBtn.Icon = null;
        ClearCards();

        _panelStyle?.Dispose(); _panelStyle = null;
        _cardStyle?.Dispose(); _cardStyle = null;
        _cardReadyStyle?.Dispose(); _cardReadyStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
        _btnAccentStyle?.Dispose(); _btnAccentStyle = null;
        _openNormalStyle?.Dispose(); _openNormalStyle = null;
        _barBgStyle?.Dispose(); _barBgStyle = null;
        _barFillStyle?.Dispose(); _barFillStyle = null;
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        _rowsKey = "";
        if (_scroll is not null) _scroll.ScrollVertical = 0;
    }

    public void Close()
    {
        IsOpen = false;
        if (_panel is not null) _panel.Visible = false;
    }

    /// <summary>해금 전·숨김 뷰에서 여는 버튼과 본문을 모두 감춘다.</summary>
    public void HideAll()
    {
        Close();
        if (_openBtn is not null) _openBtn.Visible = false;
    }

    public void ShowStatus(string text, double now, double seconds = 3.0)
    {
        if (_statusLabel is null) return;
        _statusLabel.Text = text;
        _statusLabel.Visible = true;
        _statusUntil = now + seconds;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;
        _rowsKey = "";

        int b1 = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        int b2 = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int smallFs = UiStyle.FontPx(9f, scale, 8);

        StyleBoxFlat Box(Color bg, Color border, int bw, float mx, float my) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = mx * scale,
            ContentMarginRight = mx * scale,
            ContentMarginTop = my * scale,
            ContentMarginBottom = my * scale,
        };

        _panelStyle?.Dispose();
        _panelStyle = Box(new Color(0.09f, 0.08f, 0.14f, 0.96f), UiStyle.BrassBright, b2, 9f, 7f);
        _panelStyle.ShadowColor = new Color(0f, 0f, 0f, 0.42f);
        _panelStyle.ShadowSize = Math.Max(3, Mathf.RoundToInt(4f * scale));
        _panel?.AddThemeStyleboxOverride("panel", _panelStyle);

        _cardStyle?.Dispose();
        _cardStyle = Box(UiStyle.CardBg, UiStyle.BrassDim, 1, 7f, 5f);
        _cardReadyStyle?.Dispose();
        _cardReadyStyle = Box(UiStyle.CardSelectedBg, UiStyle.SuccessMint, b1, 7f, 5f);
        _btnNormalStyle?.Dispose();
        _btnNormalStyle = Box(new Color(0.18f, 0.16f, 0.24f, 0.94f), UiStyle.BrassDim, 1, 6f, 2f);
        _btnHoverStyle?.Dispose();
        _btnHoverStyle = Box(new Color(0.30f, 0.24f, 0.16f, 0.98f), UiStyle.BrassBright, 1, 6f, 2f);
        _btnAccentStyle?.Dispose();
        _btnAccentStyle = Box(new Color(0.22f, 0.19f, 0.12f, 0.96f), UiStyle.BrassBright, b1, 6f, 2f);
        _openNormalStyle?.Dispose();
        _openNormalStyle = Box(new Color(0.10f, 0.09f, 0.15f, 0.94f), UiStyle.Brass, b1, 6f, 3f);
        _barBgStyle?.Dispose();
        _barBgStyle = Box(new Color(0.16f, 0.16f, 0.22f), UiStyle.BrassDim, 1, 0f, 0f);
        _barFillStyle?.Dispose();
        _barFillStyle = Box(UiStyle.Brass, UiStyle.Brass, 0, 0f, 0f);

        _vbox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _headerRow?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _listVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));

        if (_iconRect is not null)
            _iconRect.CustomMinimumSize = new Vector2(MathF.Max(12f, 14f * scale), MathF.Max(12f, 14f * scale));
        if (_titleLabel is not null)
        {
            _titleLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 9));
            _titleLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }
        foreach (var label in new[] { _statusLabel, _emptyLabel, _hintLabel })
        {
            if (label is null) continue;
            label.AddThemeFontSizeOverride("font_size", smallFs);
            label.AddThemeColorOverride("font_color", label == _statusLabel ? UiStyle.AlertAmber : UiStyle.TextSecondary);
        }
        StyleButton(_closeBtn, UiStyle.FontPx(9.5f, scale, 8), accent: false);

        if (_openBtn is not null)
        {
            _openBtn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _openBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _openBtn.AddThemeColorOverride("font_hover_color", Colors.White);
            _openBtn.AddThemeStyleboxOverride("normal", _openNormalStyle);
            _openBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _openBtn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
            _openBtn.AddThemeConstantOverride("icon_max_width", Mathf.RoundToInt(MathF.Max(12f, 14f * scale)));
            _openBtn.AddThemeConstantOverride("h_separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        }
    }

    /// <summary>매 프레임 상태·배치를 맞춘다(TodoPopupPanel.UpdateState와 같은 규칙).</summary>
    /// <param name="openButtonRightX">[의뢰] 버튼 오른쪽 끝 x(px). 숨기려면 showOpenButton=false.</param>
    /// <param name="dockArea">팝업 본문을 놓을 영역(px). 오른쪽 위에 붙이고 높이는 maxHeight로 자른다.</param>
    public void UpdateState(
        IReadOnlyList<QuestViewItem> offered,
        IReadOnlyList<QuestViewItem> active,
        int alertCount,
        Vector2 winSize,
        float scale,
        bool showOpenButton,
        float openButtonRightX,
        float openButtonY,
        Rect2 dockArea,
        float panelWidth,
        float maxHeight,
        double now)
    {
        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = winSize;

        if (_openBtn is not null)
        {
            _openBtn.Visible = showOpenButton;
            if (showOpenButton)
            {
                _openBtn.Text = alertCount > 0 ? $"의뢰 {alertCount} ●" : "의뢰";
                _openBtn.AddThemeColorOverride("font_color", alertCount > 0 ? UiStyle.AlertAmber : UiStyle.TextPrimary);
                _openNormalStyle!.BorderColor = IsOpen || alertCount > 0 ? UiStyle.BrassBright : UiStyle.Brass;
                Vector2 sz = _openBtn.GetCombinedMinimumSize();
                sz.Y = MathF.Max(sz.Y, Mathf.Round(22f * scale));
                float x = MathF.Max(8f * scale, openButtonRightX - sz.X);
                _openBtn.Position = new Vector2(Mathf.Round(x), Mathf.Round(openButtonY));
                _openBtn.Size = new Vector2(Mathf.Round(sz.X), Mathf.Round(sz.Y));
            }
        }

        if (_panel is null) return;
        _panel.Visible = IsOpen && dockArea.Size.X > 1f;
        if (!_panel.Visible) return;

        if (_titleLabel is not null)
            _titleLabel.Text = $"승객 의뢰 (진행 {active.Count} · 제안 {offered.Count})";
        if (_statusLabel is not null && _statusLabel.Visible && now > _statusUntil)
            _statusLabel.Visible = false;

        // 720p·125%·1080p 일반 바처럼 낮은 팝업에서는 안내 줄과 카드 설명을 접어 버튼까지 한눈에 보이게 한다.
        bool compact = maxHeight < 220f * scale;
        if (compact != _compactCards) { _compactCards = compact; _rowsKey = ""; }
        if (_hintLabel is not null) _hintLabel.Visible = !compact;
        SyncCards(offered, active, scale);
        RefreshCardValues(offered);
        RefreshCardValues(active);

        float w = Mathf.Round(MathF.Min(panelWidth, MathF.Max(160f * scale, dockArea.Size.X)));
        if (_scroll is not null) _scroll.CustomMinimumSize = Vector2.Zero;
        _panel.Size = new Vector2(w, 0f);
        float baseH = _panel.GetCombinedMinimumSize().Y;
        float listH = _listVBox?.GetCombinedMinimumSize().Y ?? 0f;
        float scrollH = MathF.Max(0f, MathF.Min(listH, maxHeight - baseH));
        if (_scroll is not null) _scroll.CustomMinimumSize = new Vector2(0f, Mathf.Round(scrollH));
        float h = Mathf.Round(MathF.Min(maxHeight, baseH + scrollH));

        float x0 = dockArea.End.X - w;
        _panel.Position = new Vector2(Mathf.Round(MathF.Max(dockArea.Position.X, x0)), Mathf.Round(dockArea.Position.Y));
        _panel.Size = new Vector2(w, h);
    }

    private void SyncCards(IReadOnlyList<QuestViewItem> offered, IReadOnlyList<QuestViewItem> active, float scale)
    {
        var sb = new StringBuilder();
        foreach (var q in active)
            sb.Append(q.InstanceId).Append(':').Append((int)q.State).Append(q.IsQueuedBehindSameKind ? 'q' : '-').Append('\n');
        sb.Append('|');
        foreach (var q in offered)
            sb.Append(q.InstanceId).Append('\n');
        string key = sb.ToString();
        if (key == _rowsKey) return;
        _rowsKey = key;

        ClearCards();
        if (_emptyLabel is not null) _emptyLabel.Visible = offered.Count == 0 && active.Count == 0;
        if (_listVBox is null) return;

        // 바로 눌러야 할 것을 위에: 완료 가능 → 제안 → 진행 중(수락 순, 동종 대기 포함).
        foreach (var q in active)
            if (q.State == QuestState.ReadyToComplete) AddCard(q, scale);
        foreach (var q in offered)
            AddCard(q, scale);
        foreach (var q in active)
            if (q.State != QuestState.ReadyToComplete) AddCard(q, scale);
    }

    private void AddCard(QuestViewItem q, float scale)
    {
        if (_listVBox is null) return;
        string id = q.InstanceId;
        bool ready = q.State == QuestState.ReadyToComplete;
        var refs = new CardRefs();

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        card.AddThemeStyleboxOverride("panel", ready ? _cardReadyStyle! : _cardStyle!);
        var vb = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vb.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(3f * scale)));
        card.AddChild(vb);

        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        var title = MakeLabel(q.Def.Title, UiStyle.FontPx(10f, scale, 9), UiStyle.TextPrimary);
        title.ClipText = true;
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(title);
        var (tagText, tagColor) = StateTag(q);
        top.AddChild(MakeLabel(tagText, UiStyle.FontPx(9f, scale, 8), tagColor));
        vb.AddChild(top);

        string descText = $"{q.Def.PassengerName}: {q.Def.Description}";
        if (_compactCards)
        {
            card.TooltipText = descText;
        }
        else
        {
            var desc = MakeLabel(descText, UiStyle.FontPx(9f, scale, 8), UiStyle.TextSecondary);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            vb.AddChild(desc);
        }

        if (q.State != QuestState.Offered && HasProgressBar(q.Kind))
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
            refs.Bar = new ProgressBar
            {
                MaxValue = 1.0,
                ShowPercentage = false,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(0f, Mathf.Round(7f * scale)),
            };
            refs.Bar.AddThemeStyleboxOverride("background", _barBgStyle!);
            refs.Bar.AddThemeStyleboxOverride("fill", _barFillStyle!);
            row.AddChild(refs.Bar);
            refs.CountLabel = MakeLabel("", UiStyle.FontPx(9f, scale, 8), UiStyle.TextPrimary);
            row.AddChild(refs.CountLabel);
            vb.AddChild(row);
        }

        if (q.IsQueuedBehindSameKind && q.State == QuestState.Active)
        {
            var queued = MakeLabel("대기 중 (앞선 동일 의뢰 완료 후 진행)", UiStyle.FontPx(8.8f, scale, 8), UiStyle.AlertAmber);
            queued.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            vb.AddChild(queued);
        }

        // 접힌 카드는 남은 시간·보상 줄과 버튼을 한 줄에 둔다(넘치는 글자는 잘리고 설명은 툴팁).
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        refs.InfoLabel = MakeLabel("", UiStyle.FontPx(8.8f, scale, 8), UiStyle.TextSecondary);
        if (_compactCards)
        {
            refs.InfoLabel.ClipText = true;
            refs.InfoLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            buttons.AddChild(refs.InfoLabel);
        }
        else
        {
            refs.InfoLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            vb.AddChild(refs.InfoLabel);
        }
        int bfs = UiStyle.FontPx(9.2f, scale, 8);
        if (q.State == QuestState.Offered)
        {
            AddCardButton(buttons, "수락", bfs, accent: true, () => AcceptRequested?.Invoke(id));
            AddCardButton(buttons, "거절", bfs, accent: false, () => DeclineRequested?.Invoke(id));
        }
        else if (ready)
        {
            AddCardButton(buttons, "완료", bfs, accent: true, () => CompleteRequested?.Invoke(id));
        }
        else
        {
            if (q.Kind == QuestKind.DeliverResource)
                AddCardButton(buttons, "납품 & 완료", bfs, accent: true, () => CompleteRequested?.Invoke(id));
            else if (q.Kind == QuestKind.ListenStory)
                AddCardButton(buttons, "이야기 듣기", bfs, accent: true, () => StoryRequested?.Invoke(id));
            AddCardButton(buttons, "포기", bfs, accent: false, () => AbandonRequested?.Invoke(id));
        }
        vb.AddChild(buttons);

        card.GuiInput += OnPassthroughGuiInput;
        _listVBox.AddChild(card);
        _cards.Add(card);
        _cardRefs[id] = refs;
    }

    private void RefreshCardValues(IReadOnlyList<QuestViewItem> items)
    {
        foreach (var q in items)
        {
            if (!_cardRefs.TryGetValue(q.InstanceId, out var refs)) continue;
            if (refs.Bar is not null && Math.Abs(refs.Bar.Value - q.Progress) > 0.0005)
                refs.Bar.Value = q.Progress;
            SetTextIfChanged(refs.CountLabel, ProgressText(q));
            SetTextIfChanged(refs.InfoLabel, InfoText(q));
        }
    }

    private static bool HasProgressBar(QuestKind kind) =>
        kind is QuestKind.Keystrokes or QuestKind.FocusSession or QuestKind.WitnessWeather;

    private static (string Text, Color Color) StateTag(QuestViewItem q) => q.State switch
    {
        QuestState.Offered => ("제안", UiStyle.AlertAmber),
        QuestState.ReadyToComplete => ("완료 가능", UiStyle.SuccessMint),
        _ when q.IsQueuedBehindSameKind => ("대기", UiStyle.TextMuted),
        _ => ("진행 중", UiStyle.BrassBright),
    };

    /// <summary>진행 바 옆 숫자. 감상은 초 단위로 센다.</summary>
    internal static string ProgressText(QuestViewItem q) => q.Kind switch
    {
        QuestKind.Keystrokes => $"타자 {q.Current}/{q.Target}",
        QuestKind.FocusSession => $"집중 {q.Current}/{q.Target}회",
        QuestKind.WitnessWeather => $"{WeatherName(q.Def.WeatherKind)} {q.Current}/{q.Target}초",
        _ => "",
    };

    /// <summary>남은 시간·목표·보상 한 줄.</summary>
    internal static string InfoText(QuestViewItem q)
    {
        var parts = new List<string>(4);
        switch (q.State)
        {
            case QuestState.Offered:
                parts.Add($"제안 {Minutes(q.OfferRemainingSec)}분 남음");
                parts.Add($"기한 {q.Def.MaxDurationMinutes}분");
                string goal = GoalText(q.Def);
                if (goal.Length > 0) parts.Add(goal);
                break;
            case QuestState.Active:
                parts.Add($"{Minutes(q.RemainingSec)}분 남음");
                if (!HasProgressBar(q.Kind)) parts.Add(GoalText(q.Def));
                break;
            default:
                break;
        }
        parts.Add(RewardText(q.Def.Reward));
        return string.Join(" · ", parts);
    }

    internal static string GoalText(PassengerQuestDef def) => def.Kind switch
    {
        QuestKind.Keystrokes => $"타자 {def.Target}회",
        QuestKind.FocusSession => $"집중 {def.Target}회 완료",
        QuestKind.WitnessWeather => $"{WeatherName(def.WeatherKind)} {def.Target}초 감상",
        QuestKind.DeliverResource when def.DeliverResource == DeliverResourceKind.Gears => $"톱니 {def.DeliverAmount:0.#}개 납품",
        QuestKind.DeliverResource => $"연료 탱크 {def.DeliverAmount * 100.0:0}% 납품",
        QuestKind.ListenStory => "이야기 끝까지 듣기",
        _ => "",
    };

    internal static string RewardText(QuestRewardDef r)
    {
        var parts = new List<string>(4);
        if (r.CoinsMinutes > 0) parts.Add($"금화 {r.CoinsMinutes:0.#}분치");
        if (r.FixedCoins > 0) parts.Add($"금화 {r.FixedCoins:0}");
        if (r.FuelRatio > 0) parts.Add($"연료 {r.FuelRatio * 100.0:0}%");
        if (r.Gears > 0) parts.Add($"톱니 {r.Gears:0.#}");
        return parts.Count == 0 ? "보상 없음" : "보상 " + string.Join("+", parts);
    }

    internal static string WeatherName(WeatherKind? kind) =>
        kind is { } k && WeatherTunerCatalog.FindByKind(k) is { } m ? m.WeatherName : "기상";

    private static int Minutes(double seconds) => Math.Max(0, (int)Math.Ceiling(seconds / 60.0));

    private static void SetTextIfChanged(Label? label, string text)
    {
        if (label is not null && label.Text != text) label.Text = text;
    }

    private static Label MakeLabel(string text, int fs, Color color)
    {
        var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", fs);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private void AddCardButton(HBoxContainer row, string text, int fs, bool accent, Action onPressed)
    {
        var btn = new Button { Text = text, FocusMode = FocusModeEnum.None };
        StyleButton(btn, fs, accent);
        // 카드를 다시 만들며 눌린 버튼을 떼어 내므로, 버튼 신호 처리 중이 아닌 프레임 끝에 넘긴다.
        btn.Pressed += () => Callable.From(onPressed).CallDeferred();
        btn.GuiInput += OnPassthroughGuiInput;
        row.AddChild(btn);
    }

    private void ClearCards()
    {
        foreach (var card in _cards)
        {
            if (!IsInstanceValid(card)) continue;
            card.GetParent()?.RemoveChild(card);
            card.QueueFree();
        }
        _cards.Clear();
        _cardRefs.Clear();
    }

    private void StyleButton(Button? btn, int fs, bool accent)
    {
        if (btn is null) return;
        btn.FocusMode = FocusModeEnum.None;
        btn.AddThemeFontSizeOverride("font_size", fs);
        btn.AddThemeColorOverride("font_color", accent ? UiStyle.BrassBright : UiStyle.TextPrimary);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_disabled_color", UiStyle.TextSecondary);
        var normal = accent ? _btnAccentStyle : _btnNormalStyle;
        if (normal is not null)
        {
            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("disabled", normal);
        }
        if (_btnHoverStyle is not null)
        {
            btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            btn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
        }
    }

    private void WireButton(Button? btn, Action handler)
    {
        if (btn is null) return;
        btn.FocusMode = FocusModeEnum.None;
        btn.Pressed += handler;
        btn.GuiInput += OnPassthroughGuiInput;
    }

    private void UnwireButton(Button? btn, Action handler)
    {
        if (btn is null) return;
        btn.Pressed -= handler;
        btn.GuiInput -= OnPassthroughGuiInput;
    }

    private void OnOpenPressed() => OpenTogglePressed?.Invoke();
    private void OnClosePressed() => CloseRequested?.Invoke();

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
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
