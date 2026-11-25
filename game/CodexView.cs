using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B-2 '도감' 탭 렌더러 및 입력 컨트롤러(docs/PHASE3B2_TECH.md 6.3절).
/// 상단 컨트롤 바(수집률·필터 3종·페이지 전환) + 4×2 그리드(좁은 화면 3×2, 40% 높이 반응형 축소)
/// + 해금 항목 클릭 시 인라인 상세 보기(아이콘 확대 + 태엽 소녀의 기록 + 이전/다음 탐색 + ESC 닫기).
/// </summary>
public sealed class CodexView
{
    private const int FilterAll = 0;
    private const int FilterMaterial = 1;
    private const int FilterArtifact = 2;

    private readonly List<CodexEntryDef> _filteredScratch = new();
    private readonly List<CodexEntryDef> _unlockedScratch = new();
    private readonly List<(Rect2 Rect, CodexEntryDef Entry, bool Unlocked)> _cardHitboxes = new();

    private Rect2 _lastContentRect;
    private readonly Rect2[] _filterRects = new Rect2[3];
    private Rect2 _prevPageBtnRect;
    private Rect2 _nextPageBtnRect;

    // 상세 보기 인라인 오버레이 상태
    private string? _detailEntryId;
    private Rect2 _detailPrevBtnRect;
    private Rect2 _detailNextBtnRect;
    private Rect2 _detailCloseBtnRect;
    private Rect2 _detailNoteRect;
    private float _detailScrollY;

    // 상세 본문 줄바꿈 캐시
    private string? _wrapCacheId;
    private float _wrapCacheWidth;
    private int _wrapCacheFontSize;
    private List<string> _wrappedSummary = new();
    private List<string> _wrappedNote = new();

    private int _filter = FilterAll;
    private int _page;
    private int _totalPages = 1;

    private string? _hintToastText;
    private double _hintToastUntil;

    public bool IsDetailOpen => _detailEntryId is not null;

    public void CloseDetail()
    {
        _detailEntryId = null;
        _detailScrollY = 0f;
    }

    public bool HandleInput(InputEvent e, Rect2 contentRect, GameSession session, double now, float scale)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            if (_detailEntryId is not null)
            {
                CloseDetail();
                return true;
            }
            return false;
        }

        if (_detailEntryId is not null)
            return HandleDetailInput(e, session, scale);

        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && _lastContentRect.HasPoint(mb.Position))
            {
                if (_page > 0) _page--;
                return true;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && _lastContentRect.HasPoint(mb.Position))
            {
                if (_page + 1 < _totalPages) _page++;
                return true;
            }
            if (mb.ButtonIndex == MouseButton.Left)
            {
                // 필터 3종
                for (int i = 0; i < 3; i++)
                {
                    if (_filterRects[i].HasPoint(mb.Position))
                    {
                        if (_filter != i)
                        {
                            _filter = i;
                            _page = 0;
                        }
                        return true;
                    }
                }

                // 페이지 이동
                if (_prevPageBtnRect.HasPoint(mb.Position))
                {
                    if (_page > 0) _page--;
                    return true;
                }
                if (_nextPageBtnRect.HasPoint(mb.Position))
                {
                    if (_page + 1 < _totalPages) _page++;
                    return true;
                }

                // 그리드 카드 클릭
                for (int i = 0; i < _cardHitboxes.Count; i++)
                {
                    var hit = _cardHitboxes[i];
                    if (!hit.Rect.HasPoint(mb.Position)) continue;

                    if (hit.Unlocked)
                    {
                        OpenDetail(hit.Entry.Id, session);
                    }
                    else
                    {
                        _hintToastText = $"잠금 힌트: {hit.Entry.UnlockHint}";
                        _hintToastUntil = now + 4.0;
                    }
                    return true;
                }
            }
        }

        return false;
    }

    private bool HandleDetailInput(InputEvent e, GameSession session, float scale)
    {
        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && _detailNoteRect.HasPoint(mb.Position))
            {
                _detailScrollY = MathF.Max(0f, _detailScrollY - 24f * scale);
                return true;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && _detailNoteRect.HasPoint(mb.Position))
            {
                _detailScrollY += 24f * scale;
                return true;
            }
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (_detailCloseBtnRect.HasPoint(mb.Position))
                {
                    CloseDetail();
                    return true;
                }
                if (_detailPrevBtnRect.HasPoint(mb.Position))
                {
                    NavigateUnlockedDetail(session, -1);
                    return true;
                }
                if (_detailNextBtnRect.HasPoint(mb.Position))
                {
                    NavigateUnlockedDetail(session, +1);
                    return true;
                }
            }
        }
        return false;
    }

    private void OpenDetail(string entryId, GameSession session)
    {
        _detailEntryId = entryId;
        _detailScrollY = 0f;
        session.Story.MarkCodexViewed(entryId);
    }

    private void NavigateUnlockedDetail(GameSession session, int delta)
    {
        RebuildFilteredLists(session);
        if (_unlockedScratch.Count <= 1 || _detailEntryId is null) return;

        int curIdx = -1;
        for (int i = 0; i < _unlockedScratch.Count; i++)
        {
            if (string.Equals(_unlockedScratch[i].Id, _detailEntryId, StringComparison.Ordinal))
            {
                curIdx = i;
                break;
            }
        }
        if (curIdx < 0) return;

        int nextIdx = (curIdx + delta + _unlockedScratch.Count) % _unlockedScratch.Count;
        OpenDetail(_unlockedScratch[nextIdx].Id, session);
    }

    public void Draw(CanvasItem canvas, Rect2 contentRect, GameSession session, double now, float scale)
    {
        _lastContentRect = contentRect;
        var font = ThemeDB.FallbackFont;
        var codex = session.Codex;
        var story = session.Story;

        RebuildFilteredLists(session);

        // 상세 보기 오버레이 활성 시(혹시 잠김으로 변했으면 자동 닫기)
        if (_detailEntryId is not null)
        {
            var entry = codex.GetEntry(_detailEntryId);
            if (entry is null || !codex.IsUnlocked(entry, story))
            {
                CloseDetail();
            }
            else
            {
                DrawDetailOverlay(canvas, contentRect, entry, session, scale, font);
                return;
            }
        }

        float pad = 12f * scale;
        float innerX = contentRect.Position.X + pad;
        float innerY = contentRect.Position.Y;
        float innerW = MathF.Max(120f * scale, contentRect.Size.X - pad * 2f);
        float innerH = MathF.Max(90f * scale, contentRect.Size.Y - pad);

        // 1) 상단 컨트롤 바 (30dp)
        float barH = 30f * scale;
        var barRect = new Rect2(innerX, innerY, innerW, barH);
        canvas.DrawRect(barRect, UiStyle.SubPanelBg);
        canvas.DrawRect(barRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        int totalCount = codex.Entries.Count;
        int unlockedCount = codex.CountUnlocked(story);
        int matCount = CountByCategory(codex, CodexCategory.Material);
        int artCount = CountByCategory(codex, CodexCategory.Artifact);

        int cols = innerW < 560f * scale ? 3 : 4;
        int pageSize = cols * 2;
        _totalPages = Math.Max(1, (_filteredScratch.Count + pageSize - 1) / pageSize);
        _page = Math.Clamp(_page, 0, _totalPages - 1);

        int ctrlFontSize = Mathf.Max(8, Mathf.RoundToInt(9.8f * scale));
        float textBaseline = barRect.Position.Y + 19f * scale;

        // 수집률
        float countW = 104f * scale;
        canvas.DrawString(font, new Vector2(barRect.Position.X + 8f * scale, textBaseline),
            $"도감 수집 {unlockedCount} / {totalCount}",
            HorizontalAlignment.Left, countW, ctrlFontSize, UiStyle.BrassBright);

        // 필터 버튼 3종
        float fx = barRect.Position.X + countW + 10f * scale;
        float filterBtnH = 22f * scale;
        float filterBtnY = barRect.Position.Y + 4f * scale;
        string[] filterLabels = { $"전체 ({totalCount})", $"재료 ({matCount})", $"물건 ({artCount})" };
        for (int i = 0; i < 3; i++)
        {
            float fw = MathF.Max(54f * scale, UiStyle.MeasureWidth(font, filterLabels[i], Mathf.Max(8, Mathf.RoundToInt(9.2f * scale))) + 14f * scale);
            _filterRects[i] = new Rect2(fx, filterBtnY, fw, filterBtnH);
            UiStyle.DrawButton(canvas, _filterRects[i], filterLabels[i], enabled: true, highlighted: _filter == i, scale, font, fontDp: 9.2f);
            fx += fw + 5f * scale;
        }

        // 우측 페이지 이동 버튼
        float navBtnW = 54f * scale;
        float pageLblW = 46f * scale;
        _nextPageBtnRect = new Rect2(barRect.End.X - navBtnW - 6f * scale, filterBtnY, navBtnW, filterBtnH);
        var pageLblRect = new Rect2(_nextPageBtnRect.Position.X - pageLblW - 4f * scale, barRect.Position.Y, pageLblW, barH);
        _prevPageBtnRect = new Rect2(pageLblRect.Position.X - navBtnW - 4f * scale, filterBtnY, navBtnW, filterBtnH);

        UiStyle.DrawButton(canvas, _prevPageBtnRect, "◀ 이전", enabled: _page > 0, highlighted: false, scale, font, fontDp: 9.0f);
        canvas.DrawString(font, new Vector2(pageLblRect.Position.X, textBaseline), $"{_page + 1} / {_totalPages}",
            HorizontalAlignment.Center, pageLblRect.Size.X, ctrlFontSize, UiStyle.TextPrimary);
        UiStyle.DrawButton(canvas, _nextPageBtnRect, "다음 ▶", enabled: _page + 1 < _totalPages, highlighted: false, scale, font, fontDp: 9.0f);

        // 2) 본문 그리드 (4×2 또는 3×2, 40% 높이 반응형 축소)
        float hintReserve = (_hintToastText is not null && now <= _hintToastUntil) ? 20f * scale : 0f;
        float gridY = barRect.End.Y + 8f * scale;
        float gridH = MathF.Max(70f * scale, innerH - barH - 8f * scale - hintReserve);
        float gapX = 8f * scale;
        float gapY = 8f * scale;
        float cardW = (innerW - gapX * (cols - 1)) / cols;
        float cardH = (gridH - gapY) / 2f;

        // 40% 최소 확장 높이에서도 2행 8카드가 클리핑되지 않도록 아이콘 크기 비례 축소
        float iconSize = Mathf.Clamp(cardH * 0.42f, 36f * scale, 48f * scale);
        iconSize = MathF.Min(iconSize, cardH - 34f * scale);
        iconSize = MathF.Max(22f * scale, iconSize);

        _cardHitboxes.Clear();
        int startIdx = _page * pageSize;
        for (int slot = 0; slot < pageSize; slot++)
        {
            int idx = startIdx + slot;
            if (idx >= _filteredScratch.Count) break;

            var entry = _filteredScratch[idx];
            int col = slot % cols;
            int row = slot / cols;
            var cardRect = new Rect2(innerX + col * (cardW + gapX), gridY + row * (cardH + gapY), cardW, cardH);

            bool unlocked = codex.IsUnlocked(entry, story);
            bool unread = unlocked && codex.IsUnread(entry.Id, story);
            _cardHitboxes.Add((cardRect, entry, unlocked));

            DrawGridCard(canvas, cardRect, entry, unlocked, unread, iconSize, scale, font);
        }

        if (_filteredScratch.Count == 0)
        {
            canvas.DrawString(font, new Vector2(innerX, gridY + gridH * 0.5f),
                "표시할 도감 항목이 없습니다.",
                HorizontalAlignment.Center, innerW, Mathf.Max(9, Mathf.RoundToInt(10.5f * scale)), UiStyle.TextMuted);
        }

        // 잠금 카드 클릭 시 힌트 강조 배너
        if (_hintToastText is not null && now <= _hintToastUntil)
        {
            var toastRect = new Rect2(innerX, innerY + innerH - 18f * scale, innerW, 18f * scale);
            canvas.DrawRect(toastRect, new Color(0.18f, 0.14f, 0.10f, 0.94f));
            canvas.DrawRect(toastRect, UiStyle.Brass, filled: false, width: Mathf.Max(1f, scale));
            canvas.DrawString(font, new Vector2(toastRect.Position.X + 8f * scale, toastRect.Position.Y + 13f * scale),
                _hintToastText, HorizontalAlignment.Left, toastRect.Size.X - 16f * scale,
                Mathf.Max(8, Mathf.RoundToInt(9.2f * scale)), UiStyle.BrassBright);
        }
    }

    private static void DrawGridCard(
        CanvasItem canvas,
        Rect2 rect,
        CodexEntryDef entry,
        bool unlocked,
        bool unread,
        float iconSize,
        float scale,
        Font font)
    {
        Color bg = unlocked ? UiStyle.CardBg : new Color(0.09f, 0.08f, 0.13f, 0.90f);
        Color border = unlocked
            ? (entry.Category == CodexCategory.Material ? new Color(0.56f, 0.88f, 0.68f, 0.72f) : UiStyle.Brass)
            : new Color(0.30f, 0.29f, 0.36f, 0.55f);

        canvas.DrawRect(rect, bg);
        canvas.DrawRect(rect, border, filled: false, width: Mathf.Max(1f, (unlocked ? 1.2f : 1.0f) * scale));

        float topPad = MathF.Max(4f * scale, (rect.Size.Y - iconSize - 30f * scale) * 0.35f);
        var iconRect = new Rect2(rect.Position.X + (rect.Size.X - iconSize) * 0.5f, rect.Position.Y + topPad, iconSize, iconSize);
        CodexIconDrawer.DrawIcon(canvas, iconRect, entry.IconKey, locked: !unlocked, scale);

        if (unread)
        {
            canvas.DrawCircle(new Vector2(rect.End.X - 8f * scale, rect.Position.Y + 8f * scale), 3.6f * scale, UiStyle.UnreadDot);
        }

        float padX = 6f * scale;
        float textW = MathF.Max(10f, rect.Size.X - padX * 2f);
        int nameSize = Mathf.Max(8, Mathf.RoundToInt(9.8f * scale));
        int subSize = Mathf.Max(7, Mathf.RoundToInt(8.2f * scale));

        float nameY = MathF.Min(rect.End.Y - 15f * scale, iconRect.End.Y + 13f * scale);
        float subY = rect.End.Y - 4f * scale;

        string displayName = unlocked ? entry.Name : "???";
        string subText = unlocked
            ? (string.IsNullOrWhiteSpace(entry.Subtitle) ? (entry.Category == CodexCategory.Material ? "감정 재료" : "물건") : entry.Subtitle)
            : entry.UnlockHint;

        canvas.DrawString(font, new Vector2(rect.Position.X + padX, nameY), displayName,
            HorizontalAlignment.Center, textW, nameSize, unlocked ? UiStyle.TextPrimary : UiStyle.TextMuted);
        canvas.DrawString(font, new Vector2(rect.Position.X + padX, subY), subText,
            HorizontalAlignment.Center, textW, subSize, unlocked ? UiStyle.TextSecondary : new Color(0.50f, 0.49f, 0.58f));
    }

    private void DrawDetailOverlay(
        CanvasItem canvas,
        Rect2 contentRect,
        CodexEntryDef entry,
        GameSession session,
        float scale,
        Font font)
    {
        float pad = 12f * scale;
        var card = new Rect2(
            contentRect.Position.X + pad,
            contentRect.Position.Y,
            MathF.Max(160f * scale, contentRect.Size.X - pad * 2f),
            MathF.Max(120f * scale, contentRect.Size.Y - pad));

        canvas.DrawRect(card, UiStyle.SubPanelBg);
        canvas.DrawRect(card, UiStyle.BrassBright, filled: false, width: Mathf.Max(1.2f, 1.5f * scale));

        float innerPad = 12f * scale;
        float footerH = 34f * scale;
        float bodyH = MathF.Max(60f * scale, card.Size.Y - innerPad * 2f - footerH);

        float leftW = MathF.Max(130f * scale, (card.Size.X - innerPad * 3f) * 0.36f);
        float rightX = card.Position.X + innerPad * 2f + leftW;
        float rightW = MathF.Max(100f * scale, card.End.X - innerPad - rightX);

        // 좌측 38%: 확대 아이콘 프레임(112~140dp 반응형) + 분류/승객 배지
        var leftRect = new Rect2(card.Position.X + innerPad, card.Position.Y + innerPad, leftW, bodyH);
        float maxIconByH = MathF.Max(64f * scale, bodyH - 44f * scale);
        float bigIcon = Mathf.Clamp(MathF.Min(leftW - 16f * scale, maxIconByH), 112f * scale, 140f * scale);
        bigIcon = MathF.Min(bigIcon, MathF.Min(leftW - 8f * scale, maxIconByH));
        var bigIconRect = new Rect2(leftRect.Position.X + (leftRect.Size.X - bigIcon) * 0.5f, leftRect.Position.Y + 4f * scale, bigIcon, bigIcon);
        CodexIconDrawer.DrawIcon(canvas, bigIconRect, entry.IconKey, locked: false, scale);

        string catTag = entry.Category == CodexCategory.Material ? "감정 재료 · 0구간" : "핵심 물건 · 0구간";
        Color catCol = entry.Category == CodexCategory.Material ? UiStyle.SuccessMint : UiStyle.BrassBright;
        float badgeY = bigIconRect.End.Y + 16f * scale;
        canvas.DrawString(font, new Vector2(leftRect.Position.X, badgeY), catTag,
            HorizontalAlignment.Center, leftRect.Size.X, Mathf.Max(8, Mathf.RoundToInt(9.5f * scale)), catCol);

        if (!string.IsNullOrWhiteSpace(entry.RelatedPassenger))
        {
            canvas.DrawString(font, new Vector2(leftRect.Position.X, badgeY + 15f * scale), $"관련 승객: {entry.RelatedPassenger}",
                HorizontalAlignment.Center, leftRect.Size.X, Mathf.Max(8, Mathf.RoundToInt(8.8f * scale)), UiStyle.TextSecondary);
        }

        // 좌우 구분선
        canvas.DrawLine(
            new Vector2(rightX - innerPad * 0.5f, card.Position.Y + innerPad),
            new Vector2(rightX - innerPad * 0.5f, card.End.Y - footerH - 6f * scale),
            UiStyle.BrassDim, Mathf.Max(1f, scale));

        // 우측 62%: 제목 + 요약 + 구분선 + "태엽 소녀의 기록" 스크롤 감상문
        float curY = card.Position.Y + innerPad;
        int titleSize = Mathf.Max(10, Mathf.RoundToInt(13f * scale));
        int bodySize = Mathf.Max(8, Mathf.RoundToInt(9.8f * scale));
        int labelSize = Mathf.Max(8, Mathf.RoundToInt(9.2f * scale));

        canvas.DrawString(font, new Vector2(rightX, curY + titleSize * 0.95f), entry.Name,
            HorizontalAlignment.Left, rightW, titleSize, UiStyle.BrassBright);
        curY += titleSize * 1.45f;

        EnsureDetailWrapCache(entry, font, rightW - 8f * scale, bodySize);

        float lineH = bodySize * 1.42f;
        for (int i = 0; i < _wrappedSummary.Count && i < 2; i++)
        {
            canvas.DrawString(font, new Vector2(rightX, curY + bodySize * 0.92f), _wrappedSummary[i],
                HorizontalAlignment.Left, rightW, bodySize, UiStyle.TextPrimary);
            curY += lineH;
        }

        curY += 6f * scale;
        canvas.DrawLine(new Vector2(rightX, curY), new Vector2(rightX + rightW, curY), UiStyle.BrassDim, Mathf.Max(1f, scale));
        curY += 8f * scale;

        canvas.DrawString(font, new Vector2(rightX, curY + labelSize * 0.92f), "태엽 소녀의 기록",
            HorizontalAlignment.Left, rightW, labelSize, new Color(0.68f, 0.88f, 0.96f));
        curY += labelSize * 1.45f;

        float noteBottom = card.End.Y - footerH - 6f * scale;
        float noteH = MathF.Max(28f * scale, noteBottom - curY);
        _detailNoteRect = new Rect2(rightX, curY, rightW, noteH);

        float totalNoteH = _wrappedNote.Count * lineH;
        float maxScroll = MathF.Max(0f, totalNoteH - noteH);
        _detailScrollY = Mathf.Clamp(_detailScrollY, 0f, maxScroll);

        float drawY = _detailNoteRect.Position.Y - _detailScrollY;
        for (int i = 0; i < _wrappedNote.Count; i++)
        {
            float baseline = drawY + bodySize * 0.92f;
            if (baseline >= _detailNoteRect.Position.Y + bodySize * 0.5f && baseline <= _detailNoteRect.End.Y + 2f * scale)
            {
                canvas.DrawString(font, new Vector2(rightX, baseline), _wrappedNote[i],
                    HorizontalAlignment.Left, rightW - 8f * scale, bodySize, UiStyle.TextSecondary);
            }
            drawY += lineH;
        }

        // 하단 우측 탐색 버튼: [◀ 이전 항목] [다음 항목 ▶] [목록으로 (ESC)]
        float btnH = 24f * scale;
        float btnY = card.End.Y - btnH - 6f * scale;
        float closeW = 104f * scale;
        float navW = 84f * scale;
        float btnGap = 6f * scale;

        _detailCloseBtnRect = new Rect2(card.End.X - innerPad - closeW, btnY, closeW, btnH);
        _detailNextBtnRect = new Rect2(_detailCloseBtnRect.Position.X - btnGap - navW, btnY, navW, btnH);
        _detailPrevBtnRect = new Rect2(_detailNextBtnRect.Position.X - btnGap - navW, btnY, navW, btnH);

        bool canStep = _unlockedScratch.Count > 1;
        UiStyle.DrawButton(canvas, _detailPrevBtnRect, "◀ 이전 항목", canStep, highlighted: false, scale, font, fontDp: 9.0f);
        UiStyle.DrawButton(canvas, _detailNextBtnRect, "다음 항목 ▶", canStep, highlighted: false, scale, font, fontDp: 9.0f);
        UiStyle.DrawButton(canvas, _detailCloseBtnRect, "목록으로 (ESC)", enabled: true, highlighted: true, scale, font, fontDp: 9.0f);
    }

    private void EnsureDetailWrapCache(CodexEntryDef entry, Font font, float maxW, int fontSize)
    {
        if (string.Equals(_wrapCacheId, entry.Id, StringComparison.Ordinal)
            && MathF.Abs(_wrapCacheWidth - maxW) < 0.5f
            && _wrapCacheFontSize == fontSize)
        {
            return;
        }

        _wrapCacheId = entry.Id;
        _wrapCacheWidth = maxW;
        _wrapCacheFontSize = fontSize;

        string summaryText = string.Equals(entry.Summary, "TODO(대본)", StringComparison.Ordinal)
            ? "항목 요약 대본 작성 예정 (TODO(대본))"
            : entry.Summary;
        string noteText = string.Equals(entry.GirlNote, "TODO(대본)", StringComparison.Ordinal)
            ? "태엽 소녀의 감상문은 별도 대본 작업(Step 8)에서 채워질 예정입니다. (TODO(대본))"
            : entry.GirlNote;

        _wrappedSummary = UiStyle.WrapText(font, summaryText, fontSize, maxW);
        _wrappedNote = UiStyle.WrapText(font, noteText, fontSize, maxW);
    }

    private void RebuildFilteredLists(GameSession session)
    {
        _filteredScratch.Clear();
        _unlockedScratch.Clear();

        var entries = session.Codex.Entries;
        var story = session.Story;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (_filter == FilterMaterial && e.Category != CodexCategory.Material) continue;
            if (_filter == FilterArtifact && e.Category != CodexCategory.Artifact) continue;

            _filteredScratch.Add(e);
            if (session.Codex.IsUnlocked(e, story))
                _unlockedScratch.Add(e);
        }
    }

    private static int CountByCategory(CodexCatalog codex, CodexCategory category)
    {
        int count = 0;
        var entries = codex.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Category == category) count++;
        }
        return count;
    }
}
