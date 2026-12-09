using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 확장 5탭 '일지' 탭 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-10).
/// 필터 4종·[모두 읽음]·네이티브 ScrollContainer 목록·선택 대사 전문·컷신 다시 보기를 제공한다.
/// </summary>
public partial class JournalTab : Control
{
    public enum JournalFilter { All, Unread, Stories, CutscenesAndForeshadow }

    public event Action<NarrativePresentation, bool>? CutsceneRequested;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private PanelContainer? _bgPanel;
    private VBoxContainer? _rootVBox;
    private PanelContainer? _summaryBar;
    private HBoxContainer? _summaryHBox;
    private Label? _summaryLabel;
    private readonly Button?[] _filterBtns = new Button?[4];
    private Button? _markAllReadBtn;
    private HBoxContainer? _bodySplit;
    private VBoxContainer? _leftCol;
    private PanelContainer? _storyCard;
    private VBoxContainer? _storyVBox;
    private PanelContainer? _listPanel;
    private ScrollContainer? _listScroll;
    private VBoxContainer? _listVBox;
    private PanelContainer? _rightPanel;
    private VBoxContainer? _rightVBox;
    private PanelContainer? _detailHeader;
    private Label? _detailTitle;
    private Label? _detailMeta;
    private Button? _replayBtn;
    private ScrollContainer? _detailScroll;
    private VBoxContainer? _detailVBox;

    private StyleBoxFlat? _bgStyle;
    private StyleBoxFlat? _cardStyle;
    private StyleBoxFlat? _subPanelStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnActiveStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private StyleBoxFlat? _itemNormalStyle;
    private StyleBoxFlat? _itemSelectedStyle;

    private JournalFilter _filter = JournalFilter.All;
    private string? _selectedEntryId;
    private GameSession? _lastSession;
    private float _appliedScale = -1f;
    private float _scale = 1f;

    private string _lastListSignature = "";
    private string _lastDetailSignature = "";
    private string _lastStorySignature = "";

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bgPanel = GetNodeOrNull<PanelContainer>("BgPanel");
        _rootVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox");
        _summaryBar = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/SummaryBar");
        _summaryHBox = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/SummaryBar/SummaryHBox");
        _summaryLabel = GetNodeOrNull<Label>("BgPanel/RootVBox/SummaryBar/SummaryHBox/SummaryLabel");
        _filterBtns[0] = GetNodeOrNull<Button>("BgPanel/RootVBox/SummaryBar/SummaryHBox/FilterAll");
        _filterBtns[1] = GetNodeOrNull<Button>("BgPanel/RootVBox/SummaryBar/SummaryHBox/FilterUnread");
        _filterBtns[2] = GetNodeOrNull<Button>("BgPanel/RootVBox/SummaryBar/SummaryHBox/FilterStories");
        _filterBtns[3] = GetNodeOrNull<Button>("BgPanel/RootVBox/SummaryBar/SummaryHBox/FilterScenes");
        _markAllReadBtn = GetNodeOrNull<Button>("BgPanel/RootVBox/SummaryBar/SummaryHBox/MarkAllReadBtn");
        _bodySplit = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/BodySplit");
        _leftCol = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/LeftCol");
        _storyCard = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/LeftCol/StoryCard");
        _storyVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/LeftCol/StoryCard/StoryVBox");
        _listPanel = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/LeftCol/ListPanel");
        _listScroll = GetNodeOrNull<ScrollContainer>("BgPanel/RootVBox/BodySplit/LeftCol/ListPanel/ListScroll");
        _listVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/LeftCol/ListPanel/ListScroll/ListVBox");
        _rightPanel = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/RightPanel");
        _rightVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox");
        _detailHeader = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox/DetailHeader");
        _detailTitle = GetNodeOrNull<Label>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox/DetailHeader/HeaderHBox/TitleVBox/DetailTitle");
        _detailMeta = GetNodeOrNull<Label>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox/DetailHeader/HeaderHBox/TitleVBox/DetailMeta");
        _replayBtn = GetNodeOrNull<Button>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox/DetailHeader/HeaderHBox/ReplayButton");
        _detailScroll = GetNodeOrNull<ScrollContainer>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox/DetailScroll");
        _detailVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/BodySplit/RightPanel/RightVBox/DetailScroll/DetailVBox");

        if (_bgPanel is not null) _bgPanel.GuiInput += OnPassthroughGuiInput;

        for (int i = 0; i < 4; i++)
        {
            var flt = (JournalFilter)i;
            if (_filterBtns[i] is { } btn)
            {
                btn.FocusMode = FocusModeEnum.None;
                btn.Pressed += () =>
                {
                    _filter = flt;
                    if (_listScroll is not null) _listScroll.ScrollVertical = 0;
                    _lastListSignature = "";
                };
                btn.GuiInput += OnPassthroughGuiInput;
            }
        }
        if (_markAllReadBtn is not null)
        {
            _markAllReadBtn.FocusMode = FocusModeEnum.None;
            _markAllReadBtn.Pressed += OnMarkAllRead;
            _markAllReadBtn.GuiInput += OnPassthroughGuiInput;
        }
        if (_replayBtn is not null)
        {
            _replayBtn.FocusMode = FocusModeEnum.None;
            _replayBtn.Pressed += OnReplayPressed;
            _replayBtn.GuiInput += OnPassthroughGuiInput;
        }
        ReadyStamps();

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_bgPanel is not null) _bgPanel.GuiInput -= OnPassthroughGuiInput;
        if (_markAllReadBtn is not null) _markAllReadBtn.Pressed -= OnMarkAllRead;
        if (_replayBtn is not null) _replayBtn.Pressed -= OnReplayPressed;
        ExitStamps();

        _bgStyle?.Dispose(); _bgStyle = null;
        _cardStyle?.Dispose(); _cardStyle = null;
        _subPanelStyle?.Dispose(); _subPanelStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnActiveStyle?.Dispose(); _btnActiveStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
        _itemNormalStyle?.Dispose(); _itemNormalStyle = null;
        _itemSelectedStyle?.Dispose(); _itemSelectedStyle = null;
    }

    public void FocusUnread(StoryEngine story)
    {
        if (story.UnreadJournalCount > 0)
        {
            _filter = JournalFilter.Unread;
            if (_listScroll is not null) _listScroll.ScrollVertical = 0;
            if (_detailScroll is not null) _detailScroll.ScrollVertical = 0;
            for (int i = story.Journal.Count - 1; i >= 0; i--)
            {
                if (!story.Journal[i].IsRead)
                {
                    _selectedEntryId = story.Journal[i].EntryId;
                    break;
                }
            }
        }
        else
        {
            _filter = JournalFilter.All;
        }
        _lastListSignature = "";
        _lastDetailSignature = "";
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
            ContentMarginBottom = 10f * scale,
        };
        _bgPanel?.AddThemeStyleboxOverride("panel", _bgStyle);

        _cardStyle?.Dispose(); _cardStyle = Box(UiStyle.CardBg, UiStyle.BrassDim, 8f, 4f);
        _subPanelStyle?.Dispose(); _subPanelStyle = Box(UiStyle.SubPanelBg, UiStyle.BrassDim, 6f, 6f);
        _btnNormalStyle?.Dispose(); _btnNormalStyle = Box(new Color(0.16f, 0.15f, 0.22f, 0.94f), new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.55f), 8f, 3f);
        _btnActiveStyle?.Dispose(); _btnActiveStyle = Box(new Color(0.36f, 0.27f, 0.14f, 0.96f), UiStyle.BrassBright, 8f, 3f);
        _btnHoverStyle?.Dispose(); _btnHoverStyle = Box(new Color(0.24f, 0.21f, 0.30f, 0.98f), UiStyle.BrassBright, 8f, 3f);
        _itemNormalStyle?.Dispose(); _itemNormalStyle = Box(UiStyle.CardBg, UiStyle.BrassDim, 8f, 5f);
        _itemSelectedStyle?.Dispose(); _itemSelectedStyle = Box(UiStyle.CardSelectedBg, UiStyle.BrassBright, 8f, 5f);

        _summaryBar?.AddThemeStyleboxOverride("panel", _cardStyle);
        _storyCard?.AddThemeStyleboxOverride("panel", _subPanelStyle);
        _listPanel?.AddThemeStyleboxOverride("panel", _subPanelStyle);
        _rightPanel?.AddThemeStyleboxOverride("panel", _subPanelStyle);
        _detailHeader?.AddThemeStyleboxOverride("panel", _cardStyle);

        _rootVBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(7f * scale)));
        _summaryHBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(4f * scale)));
        _bodySplit?.AddThemeConstantOverride("separation", Math.Max(5, Mathf.RoundToInt(10f * scale)));
        _leftCol?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));
        _storyVBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(3f * scale)));
        _listVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(4f * scale)));
        _rightVBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));
        _detailVBox?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(8f * scale)));

        int sumFs = UiStyle.FontPx(10f, scale, 8);
        int btnFs = UiStyle.FontPx(9.2f, scale, 8);
        if (_summaryLabel is not null)
        {
            _summaryLabel.AddThemeFontSizeOverride("font_size", sumFs);
            _summaryLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }

        foreach (var b in new[] { _filterBtns[0], _filterBtns[1], _filterBtns[2], _filterBtns[3], _markAllReadBtn, _replayBtn })
        {
            if (b is null) continue;
            b.AddThemeFontSizeOverride("font_size", btnFs);
            b.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            b.AddThemeStyleboxOverride("pressed", _btnActiveStyle);
        }

        if (_detailTitle is not null)
        {
            _detailTitle.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(11f, scale, 9));
            _detailTitle.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_detailMeta is not null)
        {
            _detailMeta.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8));
            _detailMeta.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
        }
        ApplyStampsScale(scale, btnFs);

        _lastListSignature = "";
        _lastDetailSignature = "";
        _lastStorySignature = "";
    }

    public void UpdateState(Rect2 contentRect, GameSession session, float scale)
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

        var sim = session.Simulation;
        var story = session.Story;
        var chapter = story.GetChapterForSection(sim.Section);

        int reqStories = chapter?.Emotion?.RequiredStoryIds.Count ?? EconomyRules.SectionCoreStoryCounts[sim.Section];
        int doneStories = 0;
        if (chapter?.Emotion is { } emo)
        {
            for (int i = 0; i < emo.RequiredStoryIds.Count; i++)
                if (story.CompletedStoryIds.Contains(emo.RequiredStoryIds[i])) doneStories++;
        }
        else doneStories = story.CompletedStoryIds.Count;

        int reqMats = chapter?.Emotion?.RequiredMaterials.Count ?? 2;
        int gotMats = 0;
        if (chapter?.Emotion is { } emo2)
        {
            for (int i = 0; i < emo2.RequiredMaterials.Count; i++)
                if (story.CollectedMaterials.Contains(emo2.RequiredMaterials[i])) gotMats++;
        }
        else gotMats = story.CollectedMaterials.Count;

        if (_summaryLabel is not null)
        {
            _summaryLabel.Text = $"기억 조각 {story.MemoryFragments}  |  사연 {doneStories}/{reqStories}  |  재료 {gotMats}/{reqMats}  |  " +
                                 $"정차 {sim.SectionStops}/{sim.RequiredStopsForCurrentSection}  |  소녀: {UiStyle.FormatGirlMoodState(story.GirlMoodState)}";
        }

        int unreadCount = story.UnreadJournalCount;
        if (_markAllReadBtn is not null)
        {
            _markAllReadBtn.Disabled = unreadCount <= 0;
            _markAllReadBtn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            _markAllReadBtn.AddThemeColorOverride("font_color", unreadCount > 0 ? UiStyle.TextPrimary : UiStyle.TextMuted);
        }

        string[] fltLabels = { "전체", unreadCount > 0 ? $"미확인({unreadCount})" : "미확인", "사연", "장면" };
        for (int i = 0; i < 4; i++)
        {
            if (_filterBtns[i] is { } btn)
            {
                bool active = (int)_filter == i;
                btn.Text = fltLabels[i];
                btn.AddThemeStyleboxOverride("normal", active ? _btnActiveStyle : _btnNormalStyle);
                btn.AddThemeColorOverride("font_color", active ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);
            }
        }

        if (UpdateStampsView(session))
            return;
        RefreshStoryCard(chapter, story);
        RefreshListAndDetail(session);
    }

    private void RefreshStoryCard(StoryChapterData? chapter, StoryEngine story)
    {
        if (_storyCard is null || _storyVBox is null) return;
        if (chapter is null || chapter.PassengerStories.Count == 0)
        {
            _storyCard.Visible = false;
            return;
        }
        _storyCard.Visible = true;

        var active = story.GetActiveStory(chapter.Section);
        string sig = $"{chapter.ChapterId}|{story.CompletedStoryIds.Count}|{active?.StoryId}|{active?.CurrentStep}|{_scale:0.00}";
        if (sig == _lastStorySignature) return;
        _lastStorySignature = sig;

        ClearChildren(_storyVBox);
        var hdr = new Label { Text = $"핵심 사연 진행 ({chapter.Title})", MouseFilter = MouseFilterEnum.Ignore };
        hdr.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, _scale, 8));
        hdr.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        _storyVBox.AddChild(hdr);

        for (int i = 0; i < chapter.PassengerStories.Count; i++)
        {
            var st = chapter.PassengerStories[i];
            bool completed = story.CompletedStoryIds.Contains(st.Id);
            bool inProgress = active is not null && string.Equals(active.StoryId, st.Id, StringComparison.Ordinal);
            string status = completed ? "✓ 완료" : inProgress ? $"● {active!.CurrentStep}/{st.Steps.Count}" : $"○ {st.StartAtSectionStop}정차~";
            Color col = completed ? UiStyle.SuccessMint : inProgress ? UiStyle.AlertAmber : UiStyle.TextMuted;

            var lbl = new Label { Text = $"{status}  {st.PassengerName} ({st.PassengerRole})", MouseFilter = MouseFilterEnum.Ignore, ClipText = true };
            lbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, _scale, 8));
            lbl.AddThemeColorOverride("font_color", col);
            _storyVBox.AddChild(lbl);
        }
    }

    private void RefreshListAndDetail(GameSession session)
    {
        var story = session.Story;
        var filtered = new List<JournalEntry>();
        for (int i = story.Journal.Count - 1; i >= 0; i--)
        {
            var e = story.Journal[i];
            bool ok = _filter switch
            {
                JournalFilter.Unread => !e.IsRead,
                JournalFilter.Stories => e.Kind == NarrativeKind.PassengerStory,
                JournalFilter.CutscenesAndForeshadow => e.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial or NarrativeKind.Foreshadow,
                _ => true,
            };
            if (ok) filtered.Add(e);
        }

        if (filtered.Count > 0)
        {
            bool found = false;
            for (int i = 0; i < filtered.Count; i++)
            {
                if (string.Equals(filtered[i].EntryId, _selectedEntryId, StringComparison.Ordinal))
                {
                    found = true;
                    break;
                }
            }
            if (!found) _selectedEntryId = filtered[0].EntryId;
        }
        else
        {
            _selectedEntryId = null;
        }

        string listSig = $"{(int)_filter}|{filtered.Count}|{story.UnreadJournalCount}|{_selectedEntryId}|{_scale:0.00}";
        if (listSig != _lastListSignature && _listVBox is not null)
        {
            _lastListSignature = listSig;
            ClearChildren(_listVBox);

            if (filtered.Count == 0)
            {
                var empty = new Label
                {
                    Text = _filter == JournalFilter.Unread ? "미확인 대사가 없습니다." : "기록된 대사가 아직 없습니다.",
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                empty.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, _scale, 8));
                empty.AddThemeColorOverride("font_color", UiStyle.TextMuted);
                _listVBox.AddChild(empty);
            }
            else
            {
                for (int i = 0; i < filtered.Count; i++)
                {
                    var entry = filtered[i];
                    bool selected = string.Equals(entry.EntryId, _selectedEntryId, StringComparison.Ordinal);
                    string dot = entry.IsRead ? "" : "● ";
                    string kind = $"[{UiStyle.NarrativeKindLabel(entry.Kind)}]";
                    string time = UiStyle.FormatElapsed(entry.OccurredAtElapsedSeconds);
                    string preview = entry.Lines.Count > 0 ? entry.Lines[0].Text : "";
                    if (preview.Length > 34) preview = preview[..34] + "…";

                    var btn = new Button
                    {
                        FocusMode = FocusModeEnum.None,
                        Alignment = HorizontalAlignment.Left,
                        ClipText = true,
                        Text = $"{dot}{kind} {entry.Title} ({time})\n{preview}",
                    };
                    btn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, _scale, 8));
                    btn.AddThemeColorOverride("font_color", selected ? UiStyle.TextPrimary : UiStyle.TextSecondary);
                    btn.AddThemeStyleboxOverride("normal", selected ? _itemSelectedStyle : _itemNormalStyle);
                    btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
                    btn.AddThemeStyleboxOverride("pressed", _itemSelectedStyle);
                    string id = entry.EntryId;
                    btn.Pressed += () =>
                    {
                        _selectedEntryId = id;
                        if (_detailScroll is not null) _detailScroll.ScrollVertical = 0;
                        _lastSession?.MarkJournalRead(id);
                        _lastListSignature = "";
                        _lastDetailSignature = "";
                    };
                    _listVBox.AddChild(btn);
                }
            }
        }

        JournalEntry? sel = FindEntry(story, _selectedEntryId);
        bool isPending = sel is not null && IsPendingCutscene(story, sel.SourceId);
        string detailSig = $"{sel?.EntryId}|{isPending}|{_scale:0.00}";
        if (detailSig != _lastDetailSignature && _detailVBox is not null)
        {
            _lastDetailSignature = detailSig;
            ClearChildren(_detailVBox);

            if (sel is null)
            {
                if (_detailTitle is not null) _detailTitle.Text = "일지";
                if (_detailMeta is not null) _detailMeta.Text = "";
                if (_replayBtn is not null) _replayBtn.Visible = false;
                var empty = new Label
                {
                    Text = "아직 기록된 이야기가 없습니다. 열차가 정류장에 도착하면 승객들의 사연과 전조, 컷신 대사가 이곳에 차곡차곡 기록됩니다.",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                empty.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, _scale, 9));
                empty.AddThemeColorOverride("font_color", UiStyle.TextMuted);
                _detailVBox.AddChild(empty);
            }
            else
            {
                if (_detailTitle is not null) _detailTitle.Text = sel.Title;
                if (_detailMeta is not null)
                    _detailMeta.Text = $"{UiStyle.NarrativeKindLabel(sel.Kind)}  ·  운행 {UiStyle.FormatElapsed(sel.OccurredAtElapsedSeconds)}  ·  대사 {sel.Lines.Count}줄";

                bool isCut = sel.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial;
                if (_replayBtn is not null)
                {
                    _replayBtn.Visible = isCut;
                    if (isCut)
                    {
                        _replayBtn.Text = isPending ? "▶ 장면 보기" : "▶ 다시 보기";
                        _replayBtn.AddThemeStyleboxOverride("normal", isPending ? _btnActiveStyle : _btnNormalStyle);
                        _replayBtn.AddThemeColorOverride("font_color", isPending ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);
                    }
                }

                for (int i = 0; i < sel.Lines.Count; i++)
                {
                    var line = sel.Lines[i];
                    var block = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                    block.AddThemeConstantOverride("separation", Math.Max(1, Mathf.RoundToInt(2f * _scale)));

                    string sp = UiStyle.FormatSpeakerName(line);
                    string? mood = UiStyle.FormatMoodTag(line.Mood);
                    var spLbl = new Label { Text = mood is not null ? $"{sp} ({mood})" : sp, MouseFilter = MouseFilterEnum.Ignore };
                    spLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10f, _scale, 8));
                    spLbl.AddThemeColorOverride("font_color", UiStyle.SpeakerColor(line.Speaker));
                    block.AddChild(spLbl);

                    var txtLbl = new Label
                    {
                        Text = line.Text,
                        AutowrapMode = TextServer.AutowrapMode.WordSmart,
                        MouseFilter = MouseFilterEnum.Ignore,
                    };
                    txtLbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, _scale, 9));
                    txtLbl.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
                    block.AddChild(txtLbl);

                    _detailVBox.AddChild(block);
                }
            }
        }
    }

    private void OnMarkAllRead()
    {
        if (_lastSession is null) return;
        _lastSession.MarkAllJournalRead();
        if (_filter == JournalFilter.Unread)
            _filter = JournalFilter.All;
        _lastListSignature = "";
    }

    private void OnReplayPressed()
    {
        if (_lastSession is null) return;
        var entry = FindEntry(_lastSession.Story, _selectedEntryId);
        if (entry is null || entry.Kind is not (NarrativeKind.Cutscene or NarrativeKind.Tutorial)) return;

        var pending = _lastSession.Story.PendingCutscenes;
        for (int i = 0; i < pending.Count; i++)
        {
            if (string.Equals(pending[i].SourceId, entry.SourceId, StringComparison.Ordinal))
            {
                CutsceneRequested?.Invoke(pending[i], false);
                return;
            }
        }

        var ev = _lastSession.Story.GetEventDef(entry.SourceId);
        var replay = new NarrativePresentation(
            entry.EntryId,
            entry.SourceId,
            entry.Kind,
            ev?.DisplayMode ?? CutsceneDisplayMode.Notification,
            entry.Title,
            entry.Lines,
            PlayAlertSound: false,
            entry.OccurredAtElapsedSeconds,
            ev?.Priority ?? 50);
        CutsceneRequested?.Invoke(replay, true);
    }

    private static bool IsPendingCutscene(StoryEngine story, string sourceId)
    {
        for (int i = 0; i < story.PendingCutscenes.Count; i++)
            if (string.Equals(story.PendingCutscenes[i].SourceId, sourceId, StringComparison.Ordinal))
                return true;
        return false;
    }

    private static JournalEntry? FindEntry(StoryEngine story, string? entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId)) return null;
        for (int i = 0; i < story.Journal.Count; i++)
            if (string.Equals(story.Journal[i].EntryId, entryId, StringComparison.Ordinal))
                return story.Journal[i];
        return null;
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
