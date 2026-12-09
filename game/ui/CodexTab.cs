using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 확장 5탭 '도감' 탭 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-13).
/// 카테고리 필터·페이지 전환·도트 PNG TextureRect(미매핑 시 CodexIconDrawer 폴백)·상세 감상문(ScrollContainer).
/// </summary>
public partial class CodexTab : Control
{
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private const int FilterAll = 0;
    private const int FilterMaterial = 1;
    private const int FilterArtifact = 2;
    private const int FilterPostcard = 3;

    private PanelContainer? _bgPanel;
    private VBoxContainer? _listView;
    private PanelContainer? _topBar;
    private HBoxContainer? _topHBox;
    private Label? _countLabel;
    private readonly Button?[] _filterBtns = new Button?[4];
    private Button? _prevPageBtn;
    private Label? _pageLabel;
    private Button? _nextPageBtn;
    private GridContainer? _cardGrid;
    private PanelContainer? _hintBar;
    private Label? _hintLabel;

    private PanelContainer? _detailView;
    private VBoxContainer? _detailVBox;
    private HBoxContainer? _detailBody;
    private TextureRect? _bigIconRect;
    private Control? _bigIconFallback;
    private Label? _catLabel;
    private Label? _passengerLabel;
    private Label? _entryName;
    private Label? _entrySummary;
    private Label? _noteHeader;
    private ScrollContainer? _noteScroll;
    private Label? _noteLabel;
    private Button? _detailPrevBtn;
    private Button? _detailNextBtn;
    private Button? _detailCloseBtn;

    private StyleBoxFlat? _bgStyle;
    private StyleBoxFlat? _subStyle;
    private StyleBoxFlat? _cardStyle;
    private StyleBoxFlat? _lockedCardStyle;
    private StyleBoxFlat? _detailStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnActiveStyle;
    private StyleBoxFlat? _btnHoverStyle;

    private int _filter = FilterAll;
    private int _page;
    private int _totalPages = 1;
    private string? _detailEntryId;
    private string? _detailPostcardId;
    private string? _detailFallbackIconKey;
    private string? _hintToastText;
    private double _hintToastUntil;

    private GameSession? _lastSession;
    private double _lastNow;
    private float _appliedScale = -1f;
    private float _scale = 1f;
    private string _lastGridSignature = "";

    public bool IsDetailOpen => _detailEntryId is not null || _detailPostcardId is not null;

    public void CloseDetail()
    {
        _detailEntryId = null;
        _detailPostcardId = null;
        if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
        _lastGridSignature = "";
    }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bgPanel = GetNodeOrNull<PanelContainer>("BgPanel");
        _listView = GetNodeOrNull<VBoxContainer>("BgPanel/ListView");
        _topBar = GetNodeOrNull<PanelContainer>("BgPanel/ListView/TopBar");
        _topHBox = GetNodeOrNull<HBoxContainer>("BgPanel/ListView/TopBar/TopHBox");
        _countLabel = GetNodeOrNull<Label>("BgPanel/ListView/TopBar/TopHBox/CountLabel");
        _filterBtns[0] = GetNodeOrNull<Button>("BgPanel/ListView/TopBar/TopHBox/FilterAll");
        _filterBtns[1] = GetNodeOrNull<Button>("BgPanel/ListView/TopBar/TopHBox/FilterMat");
        _filterBtns[2] = GetNodeOrNull<Button>("BgPanel/ListView/TopBar/TopHBox/FilterArt");
        _filterBtns[3] = GetNodeOrNull<Button>("BgPanel/ListView/TopBar/TopHBox/FilterPostcard");
        _prevPageBtn = GetNodeOrNull<Button>("BgPanel/ListView/TopBar/TopHBox/PrevPageBtn");
        _pageLabel = GetNodeOrNull<Label>("BgPanel/ListView/TopBar/TopHBox/PageLabel");
        _nextPageBtn = GetNodeOrNull<Button>("BgPanel/ListView/TopBar/TopHBox/NextPageBtn");
        _cardGrid = GetNodeOrNull<GridContainer>("BgPanel/ListView/CardGrid");
        _hintBar = GetNodeOrNull<PanelContainer>("BgPanel/ListView/HintBar");
        _hintLabel = GetNodeOrNull<Label>("BgPanel/ListView/HintBar/HintLabel");

        _detailView = GetNodeOrNull<PanelContainer>("BgPanel/DetailView");
        _detailVBox = GetNodeOrNull<VBoxContainer>("BgPanel/DetailView/DetailVBox");
        _detailBody = GetNodeOrNull<HBoxContainer>("BgPanel/DetailView/DetailVBox/DetailBody");
        _bigIconRect = GetNodeOrNull<TextureRect>("BgPanel/DetailView/DetailVBox/DetailBody/LeftBox/BigIconRect");
        _bigIconFallback = GetNodeOrNull<Control>("BgPanel/DetailView/DetailVBox/DetailBody/LeftBox/BigIconFallback");
        _catLabel = GetNodeOrNull<Label>("BgPanel/DetailView/DetailVBox/DetailBody/LeftBox/CatLabel");
        _passengerLabel = GetNodeOrNull<Label>("BgPanel/DetailView/DetailVBox/DetailBody/LeftBox/PassengerLabel");
        _entryName = GetNodeOrNull<Label>("BgPanel/DetailView/DetailVBox/DetailBody/RightBox/EntryName");
        _entrySummary = GetNodeOrNull<Label>("BgPanel/DetailView/DetailVBox/DetailBody/RightBox/EntrySummary");
        _noteHeader = GetNodeOrNull<Label>("BgPanel/DetailView/DetailVBox/DetailBody/RightBox/NoteHeader");
        _noteScroll = GetNodeOrNull<ScrollContainer>("BgPanel/DetailView/DetailVBox/DetailBody/RightBox/NoteScroll");
        _noteLabel = GetNodeOrNull<Label>("BgPanel/DetailView/DetailVBox/DetailBody/RightBox/NoteScroll/NoteLabel");
        _detailPrevBtn = GetNodeOrNull<Button>("BgPanel/DetailView/DetailVBox/DetailFooter/DetailPrevBtn");
        _detailNextBtn = GetNodeOrNull<Button>("BgPanel/DetailView/DetailVBox/DetailFooter/DetailNextBtn");
        _detailCloseBtn = GetNodeOrNull<Button>("BgPanel/DetailView/DetailVBox/DetailFooter/DetailCloseBtn");

        if (_bgPanel is not null) _bgPanel.GuiInput += OnPassthroughGuiInput;
        if (_bigIconFallback is not null) _bigIconFallback.Draw += OnBigIconFallbackDraw;

        for (int i = 0; i < _filterBtns.Length; i++)
        {
            int flt = i;
            if (_filterBtns[i] is { } btn)
            {
                btn.FocusMode = FocusModeEnum.None;
                btn.Pressed += () => { _filter = flt; _page = 0; _lastGridSignature = ""; };
                btn.GuiInput += OnPassthroughGuiInput;
            }
        }
        if (_prevPageBtn is not null) { _prevPageBtn.FocusMode = FocusModeEnum.None; _prevPageBtn.Pressed += () => { if (_page > 0) { _page--; _lastGridSignature = ""; } }; _prevPageBtn.GuiInput += OnPassthroughGuiInput; }
        if (_nextPageBtn is not null) { _nextPageBtn.FocusMode = FocusModeEnum.None; _nextPageBtn.Pressed += () => { if (_page + 1 < _totalPages) { _page++; _lastGridSignature = ""; } }; _nextPageBtn.GuiInput += OnPassthroughGuiInput; }
        if (_detailPrevBtn is not null) { _detailPrevBtn.FocusMode = FocusModeEnum.None; _detailPrevBtn.Pressed += () => NavigateDetail(-1); _detailPrevBtn.GuiInput += OnPassthroughGuiInput; }
        if (_detailNextBtn is not null) { _detailNextBtn.FocusMode = FocusModeEnum.None; _detailNextBtn.Pressed += () => NavigateDetail(+1); _detailNextBtn.GuiInput += OnPassthroughGuiInput; }
        if (_detailCloseBtn is not null) { _detailCloseBtn.FocusMode = FocusModeEnum.None; _detailCloseBtn.Pressed += CloseDetail; _detailCloseBtn.GuiInput += OnPassthroughGuiInput; }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_bigIconRect is not null) _bigIconRect.Texture = null;
        if (_bgPanel is not null) _bgPanel.GuiInput -= OnPassthroughGuiInput;
        if (_bigIconFallback is not null) _bigIconFallback.Draw -= OnBigIconFallbackDraw;
        if (_detailCloseBtn is not null) _detailCloseBtn.Pressed -= CloseDetail;

        _bgStyle?.Dispose(); _bgStyle = null;
        _subStyle?.Dispose(); _subStyle = null;
        _cardStyle?.Dispose(); _cardStyle = null;
        _lockedCardStyle?.Dispose(); _lockedCardStyle = null;
        _detailStyle?.Dispose(); _detailStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnActiveStyle?.Dispose(); _btnActiveStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Visible && _detailEntryId is not null && e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            CloseDetail();
            GetViewport().SetInputAsHandled();
        }
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;
        _scale = scale;

        int b1 = Math.Max(1, Mathf.RoundToInt(1f * scale));
        int b2 = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        StyleBoxFlat Box(Color bg, Color border, int bw, float px, float py) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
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
            ContentMarginBottom = 10f * scale,
        };
        _bgPanel?.AddThemeStyleboxOverride("panel", _bgStyle);

        _subStyle?.Dispose(); _subStyle = Box(UiStyle.SubPanelBg, UiStyle.BrassDim, b1, 8f, 4f);
        _cardStyle?.Dispose(); _cardStyle = Box(UiStyle.CardBg, UiStyle.Brass, b1, 8f, 6f);
        _lockedCardStyle?.Dispose(); _lockedCardStyle = Box(new Color(0.09f, 0.08f, 0.13f, 0.90f), new Color(0.30f, 0.29f, 0.36f, 0.55f), b1, 8f, 6f);
        _detailStyle?.Dispose(); _detailStyle = Box(UiStyle.SubPanelBg, UiStyle.BrassBright, b2, 12f, 10f);
        _btnNormalStyle?.Dispose(); _btnNormalStyle = Box(new Color(0.16f, 0.15f, 0.22f, 0.94f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.55f), b1, 8f, 3f);
        _btnActiveStyle?.Dispose(); _btnActiveStyle = Box(new Color(0.36f, 0.27f, 0.14f, 0.96f), UiStyle.BrassBright, b1, 8f, 3f);
        _btnHoverStyle?.Dispose(); _btnHoverStyle = Box(new Color(0.24f, 0.21f, 0.30f, 0.98f), UiStyle.BrassBright, b1, 8f, 3f);

        _topBar?.AddThemeStyleboxOverride("panel", _subStyle);
        _hintBar?.AddThemeStyleboxOverride("panel", _btnActiveStyle);
        _detailView?.AddThemeStyleboxOverride("panel", _detailStyle);

        _listView?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(7f * scale)));
        _topHBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _cardGrid?.AddThemeConstantOverride("h_separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _cardGrid?.AddThemeConstantOverride("v_separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));
        _detailVBox?.AddThemeConstantOverride("separation", Math.Max(5, Mathf.RoundToInt(8f * scale)));
        _detailBody?.AddThemeConstantOverride("separation", Math.Max(8, Mathf.RoundToInt(14f * scale)));

        int ctrlFs = UiStyle.FontPx(9.5f, scale, 8);
        if (_countLabel is not null) { _countLabel.AddThemeFontSizeOverride("font_size", ctrlFs); _countLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright); }
        if (_pageLabel is not null) { _pageLabel.AddThemeFontSizeOverride("font_size", ctrlFs); _pageLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary); }
        if (_hintLabel is not null) { _hintLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, scale, 8)); _hintLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright); }

        foreach (var b in new[] { _filterBtns[0], _filterBtns[1], _filterBtns[2], _filterBtns[3], _prevPageBtn, _nextPageBtn, _detailPrevBtn, _detailNextBtn, _detailCloseBtn })
        {
            if (b is null) continue;
            b.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, scale, 8));
            b.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            b.AddThemeStyleboxOverride("pressed", _btnActiveStyle);
        }

        Vector2 bigSz = new(Mathf.Round(96f * scale), Mathf.Round(96f * scale));
        if (_bigIconRect is not null) _bigIconRect.CustomMinimumSize = bigSz;
        if (_bigIconFallback is not null) _bigIconFallback.CustomMinimumSize = bigSz;
        if (_catLabel is not null) _catLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
        if (_passengerLabel is not null) { _passengerLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.8f, scale, 8)); _passengerLabel.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }
        if (_entryName is not null) { _entryName.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(13f, scale, 10)); _entryName.AddThemeColorOverride("font_color", UiStyle.BrassBright); }
        if (_entrySummary is not null) { _entrySummary.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, scale, 8)); _entrySummary.AddThemeColorOverride("font_color", UiStyle.TextPrimary); }
        if (_noteHeader is not null) { _noteHeader.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, scale, 8)); _noteHeader.AddThemeColorOverride("font_color", new Color(0.68f, 0.88f, 0.96f)); }
        if (_noteLabel is not null) { _noteLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, scale, 8)); _noteLabel.AddThemeColorOverride("font_color", UiStyle.TextSecondary); }

        _lastGridSignature = "";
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

        var codex = session.Codex;
        var story = session.Story;

        if (_detailPostcardId is not null)
        {
            var pc = PostcardCatalog.FindById(_detailPostcardId);
            if (pc is null || !session.CompanionSettings.DiscoveredPostcardIds.Contains(pc.Id))
                CloseDetail();
            else
            {
                if (_listView is not null) _listView.Visible = false;
                if (_detailView is not null) _detailView.Visible = true;
                UpdatePostcardDetail(pc, session);
                return;
            }
        }

        if (_detailEntryId is not null)
        {
            var entry = codex.GetEntry(_detailEntryId);
            if (entry is null || !codex.IsUnlocked(entry, story))
                CloseDetail();
            else
            {
                if (_listView is not null) _listView.Visible = false;
                if (_detailView is not null) _detailView.Visible = true;
                UpdateDetail(entry, session);
                return;
            }
        }

        if (_listView is not null) _listView.Visible = true;
        if (_detailView is not null) _detailView.Visible = false;

        int totalCount = codex.Entries.Count;
        int unlockedCount = codex.CountUnlocked(story);
        int matCount = 0, artCount = 0;
        for (int i = 0; i < totalCount; i++)
        {
            if (codex.Entries[i].Category == CodexCategory.Material) matCount++;
            else artCount++;
        }

        int postcardTotal = PostcardCatalog.All.Length;
        int postcardUnlocked = session.CompanionSettings.DiscoveredPostcardIds.Count;
        if (_countLabel is not null)
        {
            _countLabel.Text = _filter == FilterPostcard
                ? $"풍경 엽서 {postcardUnlocked} / {postcardTotal}"
                : $"도감 수집 {unlockedCount} / {totalCount}";
        }
        string[] fltLabels = { $"전체 ({totalCount})", $"재료 ({matCount})", $"물건 ({artCount})", $"풍경 엽서 ({postcardUnlocked}/{postcardTotal})" };
        for (int i = 0; i < _filterBtns.Length; i++)
        {
            if (_filterBtns[i] is { } btn)
            {
                btn.Text = fltLabels[i];
                btn.AddThemeStyleboxOverride("normal", _filter == i ? _btnActiveStyle : _btnNormalStyle);
                btn.AddThemeColorOverride("font_color", _filter == i ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);
            }
        }

        int cols = contentRect.Size.X < 580f * scale ? 3 : 4;
        if (_cardGrid is not null) _cardGrid.Columns = cols;

        if (_filter == FilterPostcard)
        {
            UpdatePostcardGrid(session, now, cols);
            return;
        }

        var filtered = BuildFiltered(session);
        int pageSize = cols * 2;
        _totalPages = Math.Max(1, (filtered.Count + pageSize - 1) / pageSize);
        _page = Math.Clamp(_page, 0, _totalPages - 1);

        if (_prevPageBtn is not null) { _prevPageBtn.Disabled = _page <= 0; _prevPageBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_nextPageBtn is not null) { _nextPageBtn.Disabled = _page + 1 >= _totalPages; _nextPageBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_pageLabel is not null) _pageLabel.Text = $"{_page + 1} / {_totalPages}";

        if (_hintBar is not null && _hintLabel is not null)
        {
            bool showHint = _hintToastText is not null && now <= _hintToastUntil;
            _hintBar.Visible = showHint;
            if (showHint) _hintLabel.Text = _hintToastText!;
        }

        string sig = $"{_filter}|{_page}|{cols}|{unlockedCount}|{codex.CountUnread(story)}|{_scale:0.00}";
        if (sig == _lastGridSignature || _cardGrid is null) return;
        _lastGridSignature = sig;

        ClearChildren(_cardGrid);
        int start = _page * pageSize;
        for (int slot = 0; slot < pageSize; slot++)
        {
            int idx = start + slot;
            if (idx >= filtered.Count) break;
            var entry = filtered[idx];
            bool unlocked = codex.IsUnlocked(entry, story);
            bool unread = unlocked && codex.IsUnread(entry.Id, story);

            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
            };
            card.AddThemeStyleboxOverride("panel", unlocked ? _cardStyle : _lockedCardStyle);
            var captured = entry;
            bool capturedUnlocked = unlocked;
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _lastSession is not null)
                {
                    if (capturedUnlocked)
                    {
                        _detailEntryId = captured.Id;
                        _lastSession.Story.MarkCodexViewed(captured.Id);
                        if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
                        _lastGridSignature = "";
                    }
                    else
                    {
                        _hintToastText = $"잠금 힌트: {captured.UnlockHint}";
                        _hintToastUntil = _lastNow + 4.0;
                    }
                }
                else
                {
                    OnPassthroughGuiInput(e);
                }
            };

            var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            vbox.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * _scale)));

            Texture2D? iconTex = ArtAssets.LoadIcon(entry.IconKey);
            float icPx = Mathf.Round(38f * _scale);
            if (iconTex is not null)
            {
                var tr = new TextureRect
                {
                    Texture = iconTex,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(icPx, icPx),
                    SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                    Modulate = unlocked ? Colors.White : new Color(0.15f, 0.14f, 0.22f, 0.90f),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                vbox.AddChild(tr);
            }
            else
            {
                var fb = new Control
                {
                    CustomMinimumSize = new Vector2(icPx, icPx),
                    SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                string key = entry.IconKey;
                bool lk = !unlocked;
                fb.Draw += () => CodexIconDrawer.DrawIcon(fb, new Rect2(Vector2.Zero, fb.Size), key, lk, _scale);
                vbox.AddChild(fb);
            }

            string dot = unread ? "● " : "";
            var nameLbl = new Label
            {
                Text = unlocked ? $"{dot}{entry.Name}" : "???",
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, _scale, 8));
            nameLbl.AddThemeColorOverride("font_color", unlocked ? UiStyle.TextPrimary : UiStyle.TextMuted);

            string subText = unlocked
                ? (string.IsNullOrWhiteSpace(entry.Subtitle) ? (entry.Category == CodexCategory.Material ? "감정 재료" : "물건") : entry.Subtitle)
                : entry.UnlockHint;
            var subLbl = new Label
            {
                Text = subText,
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            subLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.2f, _scale, 7));
            subLbl.AddThemeColorOverride("font_color", unlocked ? UiStyle.TextSecondary : new Color(0.50f, 0.49f, 0.58f));

            vbox.AddChild(nameLbl);
            vbox.AddChild(subLbl);
            card.AddChild(vbox);
            _cardGrid.AddChild(card);
        }
    }

    private void UpdatePostcardGrid(GameSession session, double now, int cols)
    {
        var all = PostcardCatalog.All;
        int pageSize = cols * 2;
        _totalPages = Math.Max(1, (all.Length + pageSize - 1) / pageSize);
        _page = Math.Clamp(_page, 0, _totalPages - 1);

        if (_prevPageBtn is not null) { _prevPageBtn.Disabled = _page <= 0; _prevPageBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_nextPageBtn is not null) { _nextPageBtn.Disabled = _page + 1 >= _totalPages; _nextPageBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_pageLabel is not null) _pageLabel.Text = $"{_page + 1} / {_totalPages}";

        if (_hintBar is not null && _hintLabel is not null)
        {
            bool showHint = _hintToastText is not null && now <= _hintToastUntil;
            _hintBar.Visible = showHint;
            if (showHint) _hintLabel.Text = _hintToastText!;
        }

        var discovered = session.CompanionSettings.DiscoveredPostcardIds;
        string sig = $"postcards|{_page}|{cols}|{string.Join(",", discovered)}|{_scale:0.00}";
        if (sig == _lastGridSignature || _cardGrid is null) return;
        _lastGridSignature = sig;

        ClearChildren(_cardGrid);
        int start = _page * pageSize;
        for (int slot = 0; slot < pageSize; slot++)
        {
            int idx = start + slot;
            if (idx >= all.Length) break;
            var pc = all[idx];
            bool unlocked = discovered.Contains(pc.Id);

            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
            };
            card.AddThemeStyleboxOverride("panel", unlocked ? _cardStyle : _lockedCardStyle);
            if (!unlocked) card.TooltipText = $"목격 단서: {pc.UnlockHint}";
            var captured = pc;
            bool capturedUnlocked = unlocked;
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    if (capturedUnlocked)
                    {
                        _detailPostcardId = captured.Id;
                        if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
                        _lastGridSignature = "";
                    }
                    else
                    {
                        _hintToastText = $"목격 힌트: {captured.UnlockHint}";
                        _hintToastUntil = _lastNow + 4.0;
                    }
                }
                else
                {
                    OnPassthroughGuiInput(e);
                }
            };

            var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            vbox.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * _scale)));

            Texture2D? iconTex = ArtAssets.LoadIcon("station_lantern");
            float icPx = Mathf.Round(36f * _scale);
            if (iconTex is not null)
            {
                var tr = new TextureRect
                {
                    Texture = iconTex,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(icPx, icPx),
                    SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                    Modulate = unlocked ? UiStyle.BrassBright : new Color(0.15f, 0.14f, 0.22f, 0.90f),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                vbox.AddChild(tr);
            }

            var nameLbl = new Label
            {
                Text = unlocked ? pc.Title : "???",
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, _scale, 8));
            nameLbl.AddThemeColorOverride("font_color", unlocked ? UiStyle.TextPrimary : UiStyle.TextMuted);

            // 미수집 단서(시간대·기상·오르골)는 잘리지 않게 두 줄까지 감는다.
            var subLbl = new Label
            {
                Text = unlocked ? "희귀 풍경 엽서" : pc.UnlockHint,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                ClipText = false,
                MaxLinesVisible = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            subLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.2f, _scale, 7));
            subLbl.AddThemeColorOverride("font_color", unlocked ? UiStyle.TextSecondary : new Color(0.50f, 0.49f, 0.58f));

            vbox.AddChild(nameLbl);
            vbox.AddChild(subLbl);
            card.AddChild(vbox);
            _cardGrid.AddChild(card);
        }
    }

    private void UpdatePostcardDetail(PostcardDefinition pc, GameSession session)
    {
        Texture2D? tex = ArtAssets.LoadIcon("station_lantern");
        if (_bigIconRect is not null && _bigIconFallback is not null)
        {
            _bigIconRect.Visible = tex is not null;
            _bigIconFallback.Visible = false;
            if (tex is not null) _bigIconRect.Texture = tex;
        }
        if (_catLabel is not null)
        {
            _catLabel.Text = "희귀 풍경 엽서";
            _catLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }
        if (_passengerLabel is not null)
            _passengerLabel.Visible = false;
        if (_entryName is not null) _entryName.Text = pc.Title;
        if (_entrySummary is not null) _entrySummary.Text = pc.Summary;
        if (_noteLabel is not null) _noteLabel.Text = pc.GirlNote + FormatObservationRecord(pc, session);

        bool canStep = session.CompanionSettings.DiscoveredPostcardIds.Count > 1;
        if (_detailPrevBtn is not null) { _detailPrevBtn.Disabled = !canStep; _detailPrevBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_detailNextBtn is not null) { _detailNextBtn.Disabled = !canStep; _detailNextBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_detailCloseBtn is not null) { _detailCloseBtn.AddThemeStyleboxOverride("normal", _btnActiveStyle); _detailCloseBtn.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.80f)); }
    }

    /// <summary>
    /// 첫 목격 관찰 대화를 감상문 뒤에 붙일 문단으로 만든다(없으면 빈 문자열).
    /// 상세는 수집한 엽서만 열리므로, 단위 ④ 이전에 모은 엽서도 여기서 관찰 기록을 읽을 수 있다.
    /// </summary>
    private static string FormatObservationRecord(PostcardDefinition pc, GameSession session)
    {
        var script = session.SightingScripts.FindByPostcardId(pc.Id);
        if (script is null) return "";
        var sb = new System.Text.StringBuilder("\n\n[첫 목격 관찰 기록]");
        foreach (var line in script.Lines)
            sb.Append('\n').Append(UiStyle.FormatSpeakerName(line)).Append(": ").Append(line.Text);
        return sb.ToString();
    }

    /// <summary>개발 캡처용: 풍경 엽서 필터로 바꾼다.</summary>
    public void SelectPostcardFilter()
    {
        CloseDetail();
        _filter = FilterPostcard;
        _page = 0;
    }

    /// <summary>개발 캡처용: 수집한 엽서의 상세를 연다.</summary>
    public void OpenPostcardDetail(string postcardId)
    {
        SelectPostcardFilter();
        _detailPostcardId = postcardId;
    }

    private void UpdateDetail(CodexEntryDef entry, GameSession session)
    {
        Texture2D? tex = ArtAssets.LoadIcon(entry.IconKey);
        if (_bigIconRect is not null && _bigIconFallback is not null)
        {
            _bigIconRect.Visible = tex is not null;
            _bigIconFallback.Visible = tex is null;
            if (tex is not null)
                _bigIconRect.Texture = tex;
            else
            {
                _detailFallbackIconKey = entry.IconKey;
                _bigIconFallback.QueueRedraw();
            }
        }

        if (_catLabel is not null)
        {
            _catLabel.Text = entry.Category == CodexCategory.Material ? "감정 재료 · 0구간" : "핵심 물건 · 0구간";
            _catLabel.AddThemeColorOverride("font_color", entry.Category == CodexCategory.Material ? UiStyle.SuccessMint : UiStyle.BrassBright);
        }
        if (_passengerLabel is not null)
        {
            _passengerLabel.Visible = !string.IsNullOrWhiteSpace(entry.RelatedPassenger);
            _passengerLabel.Text = $"관련 승객: {entry.RelatedPassenger}";
        }
        if (_entryName is not null) _entryName.Text = entry.Name;
        if (_entrySummary is not null)
            _entrySummary.Text = string.Equals(entry.Summary, "TODO(대본)", StringComparison.Ordinal) ? "항목 요약 대본 작성 예정" : entry.Summary;
        if (_noteLabel is not null)
            _noteLabel.Text = string.Equals(entry.GirlNote, "TODO(대본)", StringComparison.Ordinal) ? "태엽 소녀의 감상문 작성 예정" : entry.GirlNote;

        var unlocked = BuildUnlocked(session);
        bool canStep = unlocked.Count > 1;
        if (_detailPrevBtn is not null) { _detailPrevBtn.Disabled = !canStep; _detailPrevBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_detailNextBtn is not null) { _detailNextBtn.Disabled = !canStep; _detailNextBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_detailCloseBtn is not null) { _detailCloseBtn.AddThemeStyleboxOverride("normal", _btnActiveStyle); _detailCloseBtn.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.80f)); }
    }

    private void OnBigIconFallbackDraw()
    {
        if (_bigIconFallback is null || string.IsNullOrEmpty(_detailFallbackIconKey)) return;
        CodexIconDrawer.DrawIcon(_bigIconFallback, new Rect2(Vector2.Zero, _bigIconFallback.Size), _detailFallbackIconKey, locked: false, _scale);
    }

    private void NavigateDetail(int delta)
    {
        if (_lastSession is null) return;
        if (_detailPostcardId is not null)
        {
            var ids = _lastSession.CompanionSettings.DiscoveredPostcardIds;
            if (ids.Count <= 1) return;
            int idx = ids.IndexOf(_detailPostcardId);
            if (idx < 0) return;
            _detailPostcardId = ids[(idx + delta + ids.Count) % ids.Count];
            if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
            return;
        }
        if (_detailEntryId is null) return;
        var unlocked = BuildUnlocked(_lastSession);
        if (unlocked.Count <= 1) return;
        int cur = unlocked.FindIndex(e => string.Equals(e.Id, _detailEntryId, StringComparison.Ordinal));
        if (cur < 0) return;
        int next = (cur + delta + unlocked.Count) % unlocked.Count;
        _detailEntryId = unlocked[next].Id;
        _lastSession.Story.MarkCodexViewed(_detailEntryId);
        if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
    }

    private List<CodexEntryDef> BuildFiltered(GameSession session)
    {
        var list = new List<CodexEntryDef>();
        var entries = session.Codex.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (_filter == FilterMaterial && e.Category != CodexCategory.Material) continue;
            if (_filter == FilterArtifact && e.Category != CodexCategory.Artifact) continue;
            list.Add(e);
        }
        return list;
    }

    private List<CodexEntryDef> BuildUnlocked(GameSession session)
    {
        var list = new List<CodexEntryDef>();
        var filtered = BuildFiltered(session);
        for (int i = 0; i < filtered.Count; i++)
            if (session.Codex.IsUnlocked(filtered[i], session.Story))
                list.Add(filtered[i]);
        return list;
    }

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
