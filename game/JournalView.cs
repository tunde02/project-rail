using System;
using System.Collections.Generic;
using System.Linq;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 일지 뷰(docs/PHASE3_TECH.md 1.2·4.1절).
/// 놓친 대사(미확인 일지), 완료/진행 중인 핵심 승객 사연, 기억 조각·감정 재료 진행 현황을
/// 55% 확장 패널 안에서 조회하고 컷신을 재생/다시 보기할 수 있다.
/// </summary>
public sealed class JournalView
{
    public enum JournalFilter { All, Unread, Stories, CutscenesAndForeshadow }

    private readonly List<(Rect2 Rect, JournalFilter Filter)> _filterHitboxes = new();
    private readonly List<(Rect2 Rect, string EntryId)> _entryHitboxes = new();
    private readonly List<JournalEntry> _filteredBuf = new();
    private Rect2 _summaryBarRect;
    private Rect2 _leftAreaRect;
    private Rect2 _rightAreaRect;
    private Rect2 _storyCardRect;
    private Rect2 _markAllReadBtnRect;
    private Rect2 _replayBtnRect;
    private Rect2 _listViewportRect;
    private Rect2 _detailViewportRect;

    private JournalFilter _filter = JournalFilter.All;
    private string? _selectedEntryId;
    private float _listScrollY;
    private float _detailScrollY;

    // L-E: 우측 대사 본문 줄바꿈 결과 캐시
    private string? _cachedDetailEntryId;
    private float _cachedDetailWidth;
    private int _cachedDetailFontSize;
    private float _cachedDetailTotalH;
    private readonly List<(string SpeakerHeader, Color SpeakerCol, List<string> WrappedLines)> _cachedDetailBlocks = new();

    public void FocusUnread(StoryEngine story)
    {
        if (story.UnreadJournalCount > 0)
        {
            _filter = JournalFilter.Unread;
            _listScrollY = 0f;
            _detailScrollY = 0f;
            JournalEntry? latestUnread = null;
            for (int i = story.Journal.Count - 1; i >= 0; i--)
            {
                if (!story.Journal[i].IsRead)
                {
                    latestUnread = story.Journal[i];
                    break;
                }
            }
            _selectedEntryId = latestUnread?.EntryId;
        }
        else
        {
            _filter = JournalFilter.All;
        }
    }

    /// <summary>
    /// L-H: 레이아웃과 히트박스를 Draw 이전에 독립 계산해 탭 전환 직후 첫 클릭에도 정확한 히트박스를 보장한다.
    /// </summary>
    public void UpdateLayout(Rect2 panelRect, GameSession session, float scale)
    {
        var sim = session.Simulation;
        var story = session.Story;

        float pad = 12f * scale;
        float contentTop = panelRect.Position.Y + 42f * scale;
        float contentW = panelRect.Size.X - pad * 2f;

        float barH = 30f * scale;
        _summaryBarRect = new Rect2(panelRect.Position.X + pad, contentTop, contentW, barH);

        float markReadW = 74f * scale;
        float filterGap = 4f * scale;
        float filterBtnH = 20f * scale;
        float filterY = _summaryBarRect.Position.Y + 5f * scale;
        _markAllReadBtnRect = new Rect2(_summaryBarRect.End.X - markReadW - 6f * scale, filterY, markReadW, filterBtnH);

        ReadOnlySpan<(JournalFilter Filter, float WidthDp)> filterDefs = stackalloc (JournalFilter, float)[]
        {
            (JournalFilter.All, 42f),
            (JournalFilter.Unread, 68f),
            (JournalFilter.Stories, 42f),
            (JournalFilter.CutscenesAndForeshadow, 42f),
        };
        float totalFilterW = 0f;
        for (int i = 0; i < filterDefs.Length; i++)
            totalFilterW += filterDefs[i].WidthDp * scale + filterGap;
        float fx = _markAllReadBtnRect.Position.X - totalFilterW - 6f * scale;

        _filterHitboxes.Clear();
        for (int i = 0; i < filterDefs.Length; i++)
        {
            var r = new Rect2(fx, filterY, filterDefs[i].WidthDp * scale, filterBtnH);
            _filterHitboxes.Add((r, filterDefs[i].Filter));
            fx += r.Size.X + filterGap;
        }

        float bodyTop = _summaryBarRect.End.Y + 8f * scale;
        float bodyH = Mathf.Max(80f * scale, panelRect.End.Y - bodyTop - pad);
        float splitGap = 10f * scale;
        float leftW = Mathf.Round((contentW - splitGap) * 0.41f);
        float rightW = contentW - splitGap - leftW;

        _leftAreaRect = new Rect2(panelRect.Position.X + pad, bodyTop, leftW, bodyH);
        _rightAreaRect = new Rect2(_leftAreaRect.End.X + splitGap, bodyTop, rightW, bodyH);

        var chapter = story.GetChapterForSection(sim.Section);
        float storyCardH = chapter is { PassengerStories.Count: > 0 }
            ? Mathf.Min(_leftAreaRect.Size.Y * 0.42f, (24f + chapter.PassengerStories.Count * 17f) * scale)
            : 0f;

        float listTop = _leftAreaRect.Position.Y;
        if (storyCardH > 20f * scale && chapter is not null)
        {
            _storyCardRect = new Rect2(_leftAreaRect.Position.X, _leftAreaRect.Position.Y, _leftAreaRect.Size.X, storyCardH);
            listTop = _storyCardRect.End.Y + 6f * scale;
        }
        else
        {
            _storyCardRect = new Rect2();
        }

        _listViewportRect = new Rect2(_leftAreaRect.Position.X, listTop, _leftAreaRect.Size.X, Mathf.Max(40f * scale, _leftAreaRect.End.Y - listTop));
        _detailViewportRect = _rightAreaRect;

        PopulateFilteredEntries(story);
        _entryHitboxes.Clear();

        if (_filteredBuf.Count == 0)
        {
            _listScrollY = 0f;
        }
        else
        {
            bool selectedInList = false;
            if (_selectedEntryId is not null)
            {
                for (int i = 0; i < _filteredBuf.Count; i++)
                {
                    if (string.Equals(_filteredBuf[i].EntryId, _selectedEntryId, StringComparison.Ordinal))
                    {
                        selectedInList = true;
                        break;
                    }
                }
            }
            if (!selectedInList)
                _selectedEntryId = _filteredBuf[0].EntryId;

            float itemH = 34f * scale;
            float itemGap = 4f * scale;
            float lPad = 6f * scale;
            float totalContentH = lPad * 2f + _filteredBuf.Count * (itemH + itemGap) - itemGap;
            float maxScroll = Mathf.Max(0f, totalContentH - _listViewportRect.Size.Y);
            _listScrollY = Mathf.Clamp(_listScrollY, 0f, maxScroll);

            float y = _listViewportRect.Position.Y + lPad - _listScrollY;
            for (int i = 0; i < _filteredBuf.Count; i++)
            {
                var itemRect = new Rect2(_listViewportRect.Position.X + lPad, y, _listViewportRect.Size.X - lPad * 2f, itemH);
                y += itemH + itemGap;

                if (itemRect.End.Y < _listViewportRect.Position.Y + 2f || itemRect.Position.Y > _listViewportRect.End.Y - 2f)
                    continue;

                var visibleRect = itemRect.Intersection(_listViewportRect);
                if (visibleRect.Size.Y >= 10f * scale)
                    _entryHitboxes.Add((visibleRect, _filteredBuf[i].EntryId));
            }
        }

        // 우측 다시 보기 / 장면 보기 버튼 히트박스
        _replayBtnRect = new Rect2();
        var selectedEntry = FindJournalEntry(story, _selectedEntryId);
        if (selectedEntry is not null && selectedEntry.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial)
        {
            float btnW = 92f * scale;
            _replayBtnRect = new Rect2(_rightAreaRect.End.X - btnW - 8f * scale, _rightAreaRect.Position.Y + 8f * scale, btnW, 22f * scale);
        }
    }

    public bool HandleInput(
        InputEvent e,
        Rect2 panelRect,
        GameSession session,
        float scale,
        out NarrativePresentation? requestedCutscene,
        out bool isReplay)
    {
        requestedCutscene = null;
        isReplay = false;

        if (!panelRect.HasPoint(GetMousePos(e)))
            return false;

        UpdateLayout(panelRect, session, scale);

        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                if (_listViewportRect.HasPoint(mb.Position))
                {
                    _listScrollY = Mathf.Max(0f, _listScrollY - 36f * scale);
                    return true;
                }
                if (_detailViewportRect.HasPoint(mb.Position))
                {
                    _detailScrollY = Mathf.Max(0f, _detailScrollY - 36f * scale);
                    return true;
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                if (_listViewportRect.HasPoint(mb.Position))
                {
                    _listScrollY += 36f * scale;
                    return true;
                }
                if (_detailViewportRect.HasPoint(mb.Position))
                {
                    _detailScrollY += 36f * scale;
                    return true;
                }
            }
            else if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_markAllReadBtnRect.Size.X > 1f && _markAllReadBtnRect.HasPoint(mb.Position))
                {
                    session.Story.MarkAllJournalRead();
                    if (_filter == JournalFilter.Unread)
                        _filter = JournalFilter.All;
                    return true;
                }

                for (int i = 0; i < _filterHitboxes.Count; i++)
                {
                    var (rect, filter) = _filterHitboxes[i];
                    if (rect.HasPoint(mb.Position))
                    {
                        _filter = filter;
                        _listScrollY = 0f;
                        return true;
                    }
                }

                if (_replayBtnRect.Size.X > 1f && _replayBtnRect.HasPoint(mb.Position))
                {
                    if (TryBuildCutsceneForSelected(session, out requestedCutscene, out isReplay))
                        return true;
                }

                for (int i = 0; i < _entryHitboxes.Count; i++)
                {
                    var (rect, entryId) = _entryHitboxes[i];
                    if (rect.HasPoint(mb.Position))
                    {
                        _selectedEntryId = entryId;
                        _detailScrollY = 0f;
                        session.Story.MarkJournalRead(entryId);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private bool TryBuildCutsceneForSelected(GameSession session, out NarrativePresentation? cutscene, out bool isReplay)
    {
        cutscene = null;
        isReplay = false;
        var entry = FindJournalEntry(session.Story, _selectedEntryId);
        if (entry is null || entry.Kind is not (NarrativeKind.Cutscene or NarrativeKind.Tutorial))
            return false;

        // 아직 미완료 컷신 큐에 있으면 정식 재생(완료 시 CompleteCutscene 호출)
        var pendingList = session.Story.PendingCutscenes;
        for (int i = 0; i < pendingList.Count; i++)
        {
            if (string.Equals(pendingList[i].SourceId, entry.SourceId, StringComparison.Ordinal))
            {
                cutscene = pendingList[i];
                isReplay = false;
                return true;
            }
        }

        // 이미 완료된 컷신이면 일지 기록으로 다시 보기 재생
        var ev = session.Story.GetEventDef(entry.SourceId);
        cutscene = new NarrativePresentation(
            entry.EntryId,
            entry.SourceId,
            entry.Kind,
            ev?.DisplayMode ?? CutsceneDisplayMode.Notification,
            entry.Title,
            entry.Lines,
            PlayAlertSound: false,
            entry.OccurredAtElapsedSeconds,
            ev?.Priority ?? 50);
        isReplay = true;
        return true;
    }

    public void Draw(CanvasItem canvas, Rect2 panelRect, GameSession session, float scale)
    {
        var font = ThemeDB.FallbackFont;
        var sim = session.Simulation;
        var story = session.Story;

        UpdateLayout(panelRect, session, scale);

        // 1. 상단 서사 요약 + 필터 바
        canvas.DrawRect(_summaryBarRect, UiStyle.CardBg);
        canvas.DrawRect(_summaryBarRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        var chapter = story.GetChapterForSection(sim.Section);
        int reqStories = chapter?.Emotion?.RequiredStoryIds.Count ?? EconomyRules.SectionCoreStoryCounts[sim.Section];
        int doneStories = 0;
        if (chapter?.Emotion is { } emo)
        {
            for (int i = 0; i < emo.RequiredStoryIds.Count; i++)
                if (story.CompletedStoryIds.Contains(emo.RequiredStoryIds[i])) doneStories++;
        }
        else
        {
            doneStories = story.CompletedStoryIds.Count;
        }

        int reqMats = chapter?.Emotion?.RequiredMaterials.Count ?? 4;
        int gotMats = 0;
        if (chapter?.Emotion is { } emo2)
        {
            for (int i = 0; i < emo2.RequiredMaterials.Count; i++)
                if (story.CollectedMaterials.Contains(emo2.RequiredMaterials[i])) gotMats++;
        }
        else
        {
            gotMats = story.CollectedMaterials.Count;
        }

        string summaryText = $"기억 조각 {story.MemoryFragments}  |  사연 {doneStories}/{reqStories}  |  재료 {gotMats}/{reqMats}  |  " +
                             $"정차 {sim.SectionStops}/{sim.RequiredStopsForCurrentSection}  |  소녀: {UiStyle.FormatGirlMoodState(story.GirlMoodState)}";

        int unreadCount = story.UnreadJournalCount;
        UiStyle.DrawButton(canvas, _markAllReadBtnRect, "모두 읽음", unreadCount > 0, highlighted: false, scale, font, 9f);

        for (int i = 0; i < _filterHitboxes.Count; i++)
        {
            var (r, flt) = _filterHitboxes[i];
            string label = flt switch
            {
                JournalFilter.All => "전체",
                JournalFilter.Unread => unreadCount > 0 ? $"미확인({unreadCount})" : "미확인",
                JournalFilter.Stories => "사연",
                _ => "장면",
            };
            UiStyle.DrawButton(canvas, r, label, enabled: true, highlighted: _filter == flt, scale, font, 9f);
        }

        float summaryMaxW = Mathf.Max(60f * scale, (_filterHitboxes.Count > 0 ? _filterHitboxes[0].Rect.Position.X : _markAllReadBtnRect.Position.X) - _summaryBarRect.Position.X - 16f * scale);
        canvas.DrawString(font, new Vector2(_summaryBarRect.Position.X + 8f * scale, _summaryBarRect.Position.Y + 19f * scale),
            summaryText, HorizontalAlignment.Left, summaryMaxW, Mathf.RoundToInt(10f * scale), UiStyle.TextPrimary);

        DrawLeftColumn(canvas, session, chapter, font, scale);
        DrawRightDetail(canvas, _rightAreaRect, session, font, scale);
    }

    private void DrawLeftColumn(CanvasItem canvas, GameSession session, StoryChapterData? chapter, Font font, float scale)
    {
        var story = session.Story;

        // 상단: 현재 구간 핵심 사연 진행 미니 카드
        if (_storyCardRect.Size.Y > 20f * scale && chapter is not null)
        {
            canvas.DrawRect(_storyCardRect, UiStyle.SubPanelBg);
            canvas.DrawRect(_storyCardRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

            canvas.DrawString(font, _storyCardRect.Position + new Vector2(8f * scale, 15f * scale),
                $"핵심 사연 진행 ({chapter.Title})", HorizontalAlignment.Left, _storyCardRect.Size.X - 16f * scale,
                Mathf.RoundToInt(9.5f * scale), UiStyle.BrassBright);

            var active = story.GetActiveStory(chapter.Section);
            float rowY = _storyCardRect.Position.Y + 31f * scale;
            float rowStep = 16.5f * scale;

            for (int i = 0; i < chapter.PassengerStories.Count; i++)
            {
                var st = chapter.PassengerStories[i];
                if (rowY > _storyCardRect.End.Y - 4f * scale) break;
                bool completed = story.CompletedStoryIds.Contains(st.Id);
                bool inProgress = active is not null && string.Equals(active.StoryId, st.Id, StringComparison.Ordinal);

                string status = completed
                    ? "✓ 완료"
                    : inProgress
                        ? $"● {active!.CurrentStep}/{st.Steps.Count}"
                        : $"○ {st.StartAtSectionStop}정차~";
                Color col = completed ? UiStyle.SuccessMint : inProgress ? UiStyle.AlertAmber : UiStyle.TextMuted;

                string line = $"{status}  {st.PassengerName} ({st.PassengerRole})";
                canvas.DrawString(font, new Vector2(_storyCardRect.Position.X + 8f * scale, rowY), line,
                    HorizontalAlignment.Left, _storyCardRect.Size.X - 16f * scale, Mathf.RoundToInt(9.2f * scale), col);
                rowY += rowStep;
            }
        }

        // 하단: 대사 기록 목록 (스크롤 가능)
        canvas.DrawRect(_listViewportRect, UiStyle.SubPanelBg);
        canvas.DrawRect(_listViewportRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        if (_filteredBuf.Count == 0)
        {
            string emptyMsg = _filter == JournalFilter.Unread
                ? "미확인 대사가 없습니다."
                : "기록된 대사가 아직 없습니다.";
            canvas.DrawString(font, _listViewportRect.Position + new Vector2(10f * scale, 24f * scale), emptyMsg,
                HorizontalAlignment.Left, _listViewportRect.Size.X - 20f * scale, Mathf.RoundToInt(10f * scale), UiStyle.TextMuted);
            return;
        }

        float itemH = 34f * scale;
        float itemGap = 4f * scale;
        float pad = 6f * scale;
        float y = _listViewportRect.Position.Y + pad - _listScrollY;

        for (int i = 0; i < _filteredBuf.Count; i++)
        {
            var entry = _filteredBuf[i];
            var itemRect = new Rect2(_listViewportRect.Position.X + pad, y, _listViewportRect.Size.X - pad * 2f, itemH);
            y += itemH + itemGap;

            if (itemRect.End.Y < _listViewportRect.Position.Y + 2f || itemRect.Position.Y > _listViewportRect.End.Y - 2f)
                continue;

            var visibleRect = itemRect.Intersection(_listViewportRect);
            if (visibleRect.Size.Y < 10f * scale) continue;

            bool selected = string.Equals(entry.EntryId, _selectedEntryId, StringComparison.Ordinal);
            canvas.DrawRect(visibleRect, selected ? UiStyle.CardSelectedBg : UiStyle.CardBg);
            canvas.DrawRect(visibleRect, selected ? UiStyle.BrassBright : UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

            if (itemRect.Position.Y >= _listViewportRect.Position.Y - 4f * scale && itemRect.End.Y <= _listViewportRect.End.Y + 4f * scale)
            {
                float tx = itemRect.Position.X + 8f * scale;
                if (!entry.IsRead)
                {
                    canvas.DrawCircle(new Vector2(tx + 3f * scale, itemRect.Position.Y + 11f * scale), 3.2f * scale, UiStyle.UnreadDot);
                    tx += 10f * scale;
                }

                string kindLabel = $"[{UiStyle.NarrativeKindLabel(entry.Kind)}]";
                string timeLabel = UiStyle.FormatElapsed(entry.OccurredAtElapsedSeconds);
                canvas.DrawString(font, new Vector2(tx, itemRect.Position.Y + 14f * scale), kindLabel,
                    HorizontalAlignment.Left, 48f * scale, Mathf.RoundToInt(9f * scale), UiStyle.NarrativeKindColor(entry.Kind));

                canvas.DrawString(font, new Vector2(itemRect.End.X - 58f * scale, itemRect.Position.Y + 14f * scale), timeLabel,
                    HorizontalAlignment.Right, 52f * scale, Mathf.RoundToInt(8.5f * scale), UiStyle.TextMuted);

                float titleLeft = tx + 40f * scale;
                float titleW = Mathf.Max(30f * scale, itemRect.End.X - 60f * scale - titleLeft);
                canvas.DrawString(font, new Vector2(titleLeft, itemRect.Position.Y + 14f * scale), entry.Title,
                    HorizontalAlignment.Left, titleW, Mathf.RoundToInt(9.5f * scale), selected ? UiStyle.TextPrimary : UiStyle.TextSecondary);

                string preview = entry.Lines.Count > 0 ? entry.Lines[0].Text : "";
                canvas.DrawString(font, new Vector2(itemRect.Position.X + 8f * scale, itemRect.Position.Y + 28f * scale), preview,
                    HorizontalAlignment.Left, itemRect.Size.X - 16f * scale, Mathf.RoundToInt(8.8f * scale), UiStyle.TextMuted);
            }
        }
    }

    private void DrawRightDetail(CanvasItem canvas, Rect2 area, GameSession session, Font font, float scale)
    {
        canvas.DrawRect(area, UiStyle.SubPanelBg);
        canvas.DrawRect(area, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        var entry = FindJournalEntry(session.Story, _selectedEntryId);
        if (entry is null)
        {
            var lines = UiStyle.WrapText(font,
                "아직 기록된 이야기가 없습니다. 열차가 정류장에 도착하면 승객들의 사연과 전조, 컷신 대사가 이곳에 차곡차곡 기록됩니다.",
                Mathf.RoundToInt(10.5f * scale), area.Size.X - 24f * scale);
            float py = area.Position.Y + 32f * scale;
            for (int i = 0; i < lines.Count; i++)
            {
                canvas.DrawString(font, new Vector2(area.Position.X + 12f * scale, py), lines[i],
                    HorizontalAlignment.Left, area.Size.X - 24f * scale, Mathf.RoundToInt(10.5f * scale), UiStyle.TextMuted);
                py += 18f * scale;
            }
            return;
        }

        float pad = 12f * scale;
        float headerH = 38f * scale;
        canvas.DrawRect(new Rect2(area.Position.X + 1f, area.Position.Y + 1f, area.Size.X - 2f, headerH), UiStyle.CardBg);
        canvas.DrawLine(
            new Vector2(area.Position.X, area.Position.Y + headerH),
            new Vector2(area.End.X, area.Position.Y + headerH),
            UiStyle.BrassDim, Mathf.Max(1f, scale));

        bool isCutsceneKind = entry.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial;
        bool isPendingCutscene = false;
        if (isCutsceneKind)
        {
            var pendingList = session.Story.PendingCutscenes;
            for (int i = 0; i < pendingList.Count; i++)
            {
                if (string.Equals(pendingList[i].SourceId, entry.SourceId, StringComparison.Ordinal))
                {
                    isPendingCutscene = true;
                    break;
                }
            }
        }

        float rightReserved = 8f * scale;
        if (isCutsceneKind && _replayBtnRect.Size.X > 1f)
        {
            UiStyle.DrawButton(canvas, _replayBtnRect, isPendingCutscene ? "▶ 장면 보기" : "▶ 다시 보기",
                enabled: true, highlighted: isPendingCutscene, scale, font, 9.2f);
            rightReserved = _replayBtnRect.Size.X + 18f * scale;
        }

        canvas.DrawString(font, new Vector2(area.Position.X + pad, area.Position.Y + 16f * scale), entry.Title,
            HorizontalAlignment.Left, Mathf.Max(60f * scale, area.Size.X - pad - rightReserved),
            Mathf.RoundToInt(11f * scale), UiStyle.TextPrimary);

        string meta = $"{UiStyle.NarrativeKindLabel(entry.Kind)}  ·  운행 {UiStyle.FormatElapsed(entry.OccurredAtElapsedSeconds)}  ·  대사 {entry.Lines.Count}줄";
        canvas.DrawString(font, new Vector2(area.Position.X + pad, area.Position.Y + 31f * scale), meta,
            HorizontalAlignment.Left, Mathf.Max(60f * scale, area.Size.X - pad - rightReserved),
            Mathf.RoundToInt(9f * scale), UiStyle.TextSecondary);

        // 대사 본문 (스크롤 지원, L-E: 줄바꿈 캐시 사용)
        var bodyRect = new Rect2(area.Position.X + pad, area.Position.Y + headerH + 8f * scale,
            area.Size.X - pad * 2f, Mathf.Max(30f * scale, area.Size.Y - headerH - 16f * scale));

        int speakerFontSize = Mathf.RoundToInt(10f * scale);
        int textFontSize = Mathf.RoundToInt(10.5f * scale);
        float lineH = 17f * scale;
        float wrapW = bodyRect.Size.X - 6f * scale;

        EnsureDetailWrapCache(entry, font, textFontSize, wrapW, lineH, scale);

        float maxScroll = Mathf.Max(0f, _cachedDetailTotalH - bodyRect.Size.Y);
        _detailScrollY = Mathf.Clamp(_detailScrollY, 0f, maxScroll);

        float cy = bodyRect.Position.Y + 12f * scale - _detailScrollY;
        for (int b = 0; b < _cachedDetailBlocks.Count; b++)
        {
            var block = _cachedDetailBlocks[b];
            if (cy >= bodyRect.Position.Y + 4f * scale && cy <= bodyRect.End.Y - 2f * scale)
            {
                canvas.DrawString(font, new Vector2(bodyRect.Position.X, cy), block.SpeakerHeader,
                    HorizontalAlignment.Left, bodyRect.Size.X, speakerFontSize, block.SpeakerCol);
            }
            cy += 16f * scale;

            for (int w = 0; w < block.WrappedLines.Count; w++)
            {
                if (cy >= bodyRect.Position.Y + 4f * scale && cy <= bodyRect.End.Y - 2f * scale)
                {
                    canvas.DrawString(font, new Vector2(bodyRect.Position.X + 6f * scale, cy), block.WrappedLines[w],
                        HorizontalAlignment.Left, wrapW, textFontSize, UiStyle.TextPrimary);
                }
                cy += lineH;
            }
            cy += 10f * scale;
        }
    }

    private void EnsureDetailWrapCache(JournalEntry entry, Font font, int textFontSize, float wrapW, float lineH, float scale)
    {
        if (string.Equals(_cachedDetailEntryId, entry.EntryId, StringComparison.Ordinal)
            && _cachedDetailFontSize == textFontSize
            && Mathf.Abs(_cachedDetailWidth - wrapW) < 1f)
        {
            return;
        }

        _cachedDetailEntryId = entry.EntryId;
        _cachedDetailFontSize = textFontSize;
        _cachedDetailWidth = wrapW;
        _cachedDetailBlocks.Clear();

        float totalH = 0f;
        for (int i = 0; i < entry.Lines.Count; i++)
        {
            var line = entry.Lines[i];
            string speaker = UiStyle.FormatSpeakerName(line);
            string? mood = UiStyle.FormatMoodTag(line.Mood);
            string sh = mood is not null ? $"{speaker} ({mood})" : speaker;
            var wrapped = UiStyle.WrapText(font, line.Text, textFontSize, wrapW);
            _cachedDetailBlocks.Add((sh, UiStyle.SpeakerColor(line.Speaker), wrapped));
            totalH += 16f * scale + wrapped.Count * lineH + 10f * scale;
        }
        _cachedDetailTotalH = totalH;
    }

    private void PopulateFilteredEntries(StoryEngine story)
    {
        _filteredBuf.Clear();
        var journal = story.Journal;
        for (int i = journal.Count - 1; i >= 0; i--)
        {
            var e = journal[i];
            bool ok = _filter switch
            {
                JournalFilter.Unread => !e.IsRead,
                JournalFilter.Stories => e.Kind == NarrativeKind.PassengerStory,
                JournalFilter.CutscenesAndForeshadow => e.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial or NarrativeKind.Foreshadow,
                _ => true,
            };
            if (ok) _filteredBuf.Add(e);
        }
    }

    private static JournalEntry? FindJournalEntry(StoryEngine story, string? entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId)) return null;
        var journal = story.Journal;
        for (int i = 0; i < journal.Count; i++)
        {
            if (string.Equals(journal[i].EntryId, entryId, StringComparison.Ordinal))
                return journal[i];
        }
        return null;
    }

    private static Vector2 GetMousePos(InputEvent e) => e switch
    {
        InputEventMouseButton mb => mb.Position,
        InputEventMouseMotion mm => mm.Position,
        _ => new Vector2(-1, -1),
    };
}
