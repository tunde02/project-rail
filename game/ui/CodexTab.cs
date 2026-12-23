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

    private GameSession? _lastSession;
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
        if (Visible && IsDetailOpen && e is InputEventKey { Pressed: true, Keycode: Key.Escape })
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
            if (pc is null)
                CloseDetail();
            else
            {
                if (_listView is not null) _listView.Visible = false;
                if (_detailView is not null) _detailView.Visible = true;
                bool unlocked = session.CompanionSettings.DiscoveredPostcardIds.Contains(pc.Id);
                UpdatePostcardDetail(pc, unlocked, session);
                return;
            }
        }

        if (_detailEntryId is not null)
        {
            var entry = codex.GetEntry(_detailEntryId);
            if (entry is null)
                CloseDetail();
            else
            {
                if (_listView is not null) _listView.Visible = false;
                if (_detailView is not null) _detailView.Visible = true;
                bool unlocked = codex.IsUnlocked(entry, story);
                UpdateDetail(entry, unlocked, session);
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

        // 불필요한 재료/물건 분리를 제거하고 성격이 다른 [수집품]과 [풍경 엽서] 2개 카테고리만 유지한다.
        if (_filter is FilterMaterial or FilterArtifact)
            _filter = FilterAll;

        int postcardTotal = PostcardCatalog.All.Length;
        int postcardUnlocked = session.CompanionSettings.DiscoveredPostcardIds.Count;
        if (_countLabel is not null)
        {
            _countLabel.Text = _filter == FilterPostcard
                ? $"{postcardUnlocked} / {postcardTotal}"
                : $"{unlockedCount} / {totalCount}";
        }
        string[] fltLabels = { "수집품", "", "", "풍경 엽서" };
        for (int i = 0; i < _filterBtns.Length; i++)
        {
            if (_filterBtns[i] is { } btn)
            {
                bool showBtn = i is FilterAll or FilterPostcard;
                btn.Visible = showBtn;
                if (!showBtn) continue;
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

        string sig = $"{_filter}|{_page}|{cols}|{unlockedCount}|{codex.CountUnread(story)}|{_scale:0.00}";
        if (sig == _lastGridSignature || _cardGrid is null) return;
        _lastGridSignature = sig;

        ClearChildren(_cardGrid);
        int start = _page * pageSize;
        for (int slot = 0; slot < pageSize; slot++)
        {
            int idx = start + slot;
            if (idx >= filtered.Count)
            {
                _cardGrid.AddChild(new Control
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    SizeFlagsVertical = SizeFlags.ExpandFill,
                    MouseFilter = MouseFilterEnum.Ignore,
                });
                continue;
            }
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
                    _detailEntryId = captured.Id;
                    if (capturedUnlocked)
                        _lastSession.Story.MarkCodexViewed(captured.Id);
                    if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
                    _lastGridSignature = "";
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
                Text = unlocked ? $"{dot}{entry.Name}" : entry.Name,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MaxLinesVisible = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, _scale, 8));
            nameLbl.AddThemeColorOverride("font_color", unlocked ? UiStyle.TextPrimary : UiStyle.TextMuted);

            vbox.AddChild(nameLbl);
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

        var discovered = session.CompanionSettings.DiscoveredPostcardIds;
        string sig = $"postcards|{_page}|{cols}|{string.Join(",", discovered)}|{_scale:0.00}";
        if (sig == _lastGridSignature || _cardGrid is null) return;
        _lastGridSignature = sig;

        ClearChildren(_cardGrid);
        int start = _page * pageSize;
        for (int slot = 0; slot < pageSize; slot++)
        {
            int idx = start + slot;
            if (idx >= all.Length)
            {
                _cardGrid.AddChild(new Control
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    SizeFlagsVertical = SizeFlags.ExpandFill,
                    MouseFilter = MouseFilterEnum.Ignore,
                });
                continue;
            }
            var pc = all[idx];
            bool unlocked = discovered.Contains(pc.Id);

            var card = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Stop,
            };
            card.AddThemeStyleboxOverride("panel", unlocked ? _cardStyle : _lockedCardStyle);
            var captured = pc;
            bool capturedUnlocked = unlocked;
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    _detailPostcardId = captured.Id;
                    if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
                    _lastGridSignature = "";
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
                Text = pc.Title,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MaxLinesVisible = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            nameLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.8f, _scale, 8));
            nameLbl.AddThemeColorOverride("font_color", unlocked ? UiStyle.TextPrimary : UiStyle.TextMuted);

            vbox.AddChild(nameLbl);
            card.AddChild(vbox);
            _cardGrid.AddChild(card);
        }
    }

    private void UpdatePostcardDetail(PostcardDefinition pc, bool unlocked, GameSession session)
    {
        Texture2D? tex = ArtAssets.LoadIcon("station_lantern");
        if (_bigIconRect is not null && _bigIconFallback is not null)
        {
            _bigIconRect.Visible = tex is not null;
            _bigIconFallback.Visible = false;
            if (tex is not null)
            {
                _bigIconRect.Texture = tex;
                _bigIconRect.Modulate = unlocked ? UiStyle.BrassBright : new Color(0.15f, 0.14f, 0.22f, 0.90f);
            }
        }
        if (_catLabel is not null)
        {
            _catLabel.Text = unlocked ? "희귀 풍경 엽서" : "미수집 · 희귀 풍경 엽서";
            _catLabel.AddThemeColorOverride("font_color", unlocked ? UiStyle.BrassBright : UiStyle.TextMuted);
        }
        if (_passengerLabel is not null)
            _passengerLabel.Visible = false;
        if (_entryName is not null) _entryName.Text = pc.Title;
        if (_entrySummary is not null)
            _entrySummary.Text = unlocked ? pc.Summary : "아직 목격하지 못한 희귀 풍경입니다.";
        if (_noteHeader is not null)
            _noteHeader.Text = unlocked ? "태엽 소녀의 기록" : "목격 조건 힌트";
        if (_noteLabel is not null)
            _noteLabel.Text = unlocked ? pc.GirlNote + FormatObservationRecord(pc, session) : pc.UnlockHint;

        bool canStep = PostcardCatalog.All.Length > 1;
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

    private bool _detailFallbackLocked;

    private void UpdateDetail(CodexEntryDef entry, bool unlocked, GameSession session)
    {
        Texture2D? tex = ArtAssets.LoadIcon(entry.IconKey);
        if (_bigIconRect is not null && _bigIconFallback is not null)
        {
            _bigIconRect.Visible = tex is not null;
            _bigIconFallback.Visible = tex is null;
            if (tex is not null)
            {
                _bigIconRect.Texture = tex;
                _bigIconRect.Modulate = unlocked ? Colors.White : new Color(0.15f, 0.14f, 0.22f, 0.90f);
            }
            else
            {
                _detailFallbackIconKey = entry.IconKey;
                _detailFallbackLocked = !unlocked;
                _bigIconFallback.QueueRedraw();
            }
        }

        if (_catLabel is not null)
        {
            string kind = entry.Category == CodexCategory.Material ? "감정 재료" : "핵심 물건";
            _catLabel.Text = unlocked ? $"{kind} · 0구간" : $"미수집 · {kind}";
            _catLabel.AddThemeColorOverride("font_color", !unlocked ? UiStyle.TextMuted : entry.Category == CodexCategory.Material ? UiStyle.SuccessMint : UiStyle.BrassBright);
        }
        if (_passengerLabel is not null)
        {
            _passengerLabel.Visible = unlocked && !string.IsNullOrWhiteSpace(entry.RelatedPassenger);
            _passengerLabel.Text = $"관련 승객: {entry.RelatedPassenger}";
        }
        if (_entryName is not null) _entryName.Text = entry.Name;
        if (_entrySummary is not null)
            _entrySummary.Text = !unlocked
                ? "아직 수집하지 않은 항목입니다."
                : string.Equals(entry.Summary, "TODO(대본)", StringComparison.Ordinal) ? "항목 요약 대본 작성 예정" : entry.Summary;
        if (_noteHeader is not null)
            _noteHeader.Text = unlocked ? "태엽 소녀의 기록" : "획득 힌트";
        if (_noteLabel is not null)
            _noteLabel.Text = !unlocked
                ? entry.UnlockHint
                : string.Equals(entry.GirlNote, "TODO(대본)", StringComparison.Ordinal) ? "태엽 소녀의 감상문 작성 예정" : entry.GirlNote;

        var filtered = BuildFiltered(session);
        bool canStep = filtered.Count > 1;
        if (_detailPrevBtn is not null) { _detailPrevBtn.Disabled = !canStep; _detailPrevBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_detailNextBtn is not null) { _detailNextBtn.Disabled = !canStep; _detailNextBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle); }
        if (_detailCloseBtn is not null) { _detailCloseBtn.AddThemeStyleboxOverride("normal", _btnActiveStyle); _detailCloseBtn.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.80f)); }
    }

    private void OnBigIconFallbackDraw()
    {
        if (_bigIconFallback is null || string.IsNullOrEmpty(_detailFallbackIconKey)) return;
        CodexIconDrawer.DrawIcon(_bigIconFallback, new Rect2(Vector2.Zero, _bigIconFallback.Size), _detailFallbackIconKey, locked: _detailFallbackLocked, _scale);
    }

    private void NavigateDetail(int delta)
    {
        if (_lastSession is null) return;
        if (_detailPostcardId is not null)
        {
            var all = PostcardCatalog.All;
            if (all.Length <= 1) return;
            int idx = -1;
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].Id, _detailPostcardId, StringComparison.Ordinal)) { idx = i; break; }
            if (idx < 0) return;
            _detailPostcardId = all[(idx + delta + all.Length) % all.Length].Id;
            if (_noteScroll is not null) _noteScroll.ScrollVertical = 0;
            return;
        }
        if (_detailEntryId is null) return;
        var filtered = BuildFiltered(_lastSession);
        if (filtered.Count <= 1) return;
        int cur = filtered.FindIndex(e => string.Equals(e.Id, _detailEntryId, StringComparison.Ordinal));
        if (cur < 0) return;
        int next = (cur + delta + filtered.Count) % filtered.Count;
        _detailEntryId = filtered[next].Id;
        if (_lastSession.Codex.IsUnlocked(filtered[next], _lastSession.Story))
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
