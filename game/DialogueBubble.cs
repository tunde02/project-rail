using System;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 스토리 대화 말풍선 UI(docs/PHASE3_TECH.md 3.2·4.1절, PHASE3B2_TECH 15.2절).
/// - 피드백 2차: 자동으로 넘기지 않는다. 사용자가 대화 알림을 눌러 Open()한 뒤 말풍선을 클릭해 한 줄씩 넘기고,
///   마지막 줄 다음 클릭에서 닫으며 AcknowledgeBubble(확인 완료)을 호출한다. 대기 중인 대화가 더 있으면 이어서 연다.
/// - StoryEngine의 비파괴 TryPeekBubble 큐와 연동해 확인 전 유실을 방지한다.
/// - 말풍선 영역(HitRect)이 클릭을 받는다(패널 밖 여백이 클릭 투과인 확장 뷰에서도 이 영역은 클릭을 수신한다).
/// </summary>
public sealed class DialogueBubble
{
    private const float FadeInSec = 0.22f;

    private string? _activeEntryId;
    private int _lineIndex;
    private float _lineElapsed;
    private NarrativePresentation? _current;
    private bool _open;

    /// <summary>현재 화면에 그려지는 중인지(열림 + 표시 가능 상태).</summary>
    public bool IsVisible => _current is not null;

    /// <summary>사용자가 대화 알림을 눌러 확인을 시작한 상태인지. 접힘·컷신으로 잠시 숨겨져도 유지된다.</summary>
    public bool IsOpen => _open;

    /// <summary>마지막으로 그린 말풍선 영역(클릭 판정·클릭 투과 해제용). 보이지 않으면 크기 0.</summary>
    public Rect2 HitRect { get; private set; }

    /// <summary>대기 중인 스토리 대화를 연다(대화 알림 클릭). 대기 항목이 없으면 false.</summary>
    public bool Open(StoryEngine story)
    {
        if (!story.TryPeekBubble(out var bubble) || bubble is null)
            return false;
        _open = true;
        BeginEntry(bubble);
        return true;
    }

    /// <summary>
    /// 열린 말풍선의 표시 상태를 갱신한다. 시간이 지나도 줄을 넘기지 않는다(페이드인만 진행).
    /// canDisplay=false(접기·컷신 재생 중)면 숨기되 열림 상태와 현재 줄은 유지한다.
    /// </summary>
    public void Update(float dt, GameSession session, bool canDisplay)
    {
        var story = session.Story;
        if (!_open)
        {
            Hide();
            return;
        }

        if (!story.TryPeekBubble(out var bubble) || bubble is null)
        {
            // 일지에서 직접 읽거나 모두 읽음으로 대기열이 비면 닫는다.
            Close();
            return;
        }

        if (bubble.Lines.Count == 0)
        {
            session.AcknowledgeBubble(bubble.EntryId);
            return;
        }

        if (!string.Equals(_activeEntryId, bubble.EntryId, StringComparison.Ordinal))
            BeginEntry(bubble);

        if (!canDisplay)
        {
            Hide();
            return;
        }

        _current = bubble;
        _lineElapsed += MathF.Max(0f, dt);
    }

    /// <summary>
    /// 말풍선 클릭: 다음 줄로 넘기거나, 마지막 줄이면 확인 완료(AcknowledgeBubble) 후 다음 대기 대화를 연다.
    /// 처리했으면 true.
    /// </summary>
    public bool HandleClick(GameSession session, Vector2 position)
    {
        var story = session.Story;
        if (_current is null || HitRect.Size.X <= 1f || !HitRect.HasPoint(position))
            return false;

        if (_lineIndex + 1 < _current.Lines.Count)
        {
            _lineIndex++;
            _lineElapsed = 0f;
            return true;
        }

        // 사연 단계 확인(효과·완료)은 GameSession 경로로만 한다(PHASE3E_TECH 3.1a절).
        session.AcknowledgeBubble(_current.EntryId);
        if (story.TryPeekBubble(out var next) && next is not null)
            BeginEntry(next);
        else
            Close();
        return true;
    }

    private void BeginEntry(NarrativePresentation bubble)
    {
        _activeEntryId = bubble.EntryId;
        _lineIndex = 0;
        _lineElapsed = 0f;
        _current = bubble;
    }

    private void Hide()
    {
        _current = null;
        HitRect = new Rect2();
    }

    private void Close()
    {
        _open = false;
        _activeEntryId = null;
        _lineIndex = 0;
        _lineElapsed = 0f;
        Hide();
    }

    public void Draw(
        CanvasItem canvas,
        Vector2 winSize,
        Rect2 trainBounds,
        Rect2 hudRect,
        bool panelCoversCenter,
        float scale,
        Rect2 expandedRect = default)
    {
        if (_current is null || _current.Lines.Count == 0) return;

        HitRect = new Rect2();
        int safeIdx = Math.Clamp(_lineIndex, 0, _current.Lines.Count - 1);
        var line = _current.Lines[safeIdx];

        // 자동 넘김이 없으므로 페이드아웃 없이 줄마다 짧은 페이드인만 준다(최소 알파 0.35로 클릭 대상은 항상 보이게).
        float alpha = Mathf.Clamp(0.35f + 0.65f * (_lineElapsed / FadeInSec), 0.35f, 1f);

        var font = ThemeDB.FallbackFont;
        int headerFontSize = UiStyle.FontPx(9.5f, scale, 8);
        int bodyFontSize = UiStyle.FontPx(10.5f, scale, 9);
        int hintFontSize = UiStyle.FontPx(8.5f, scale, 8);
        float padX = 11f * scale;
        float padY = 7f * scale;
        float lineH = bodyFontSize * 1.42f;

        bool hudHiddenPanel = panelCoversCenter && hudRect.Size.X <= 1f && expandedRect.Size.X > 1f;
        float panelRightSpace = hudHiddenPanel ? (winSize.X - expandedRect.End.X - 28f * scale) : 0f;
        bool useRightOfPanel = hudHiddenPanel && panelRightSpace >= 200f * scale;

        float maxBubbleW;
        if (hudHiddenPanel)
        {
            maxBubbleW = useRightOfPanel
                ? Mathf.Clamp(panelRightSpace, 200f * scale, 410f * scale)
                : Mathf.Clamp(expandedRect.Size.X - 24f * scale, 180f * scale, 410f * scale);
        }
        else if (panelCoversCenter)
        {
            maxBubbleW = Mathf.Clamp(winSize.X - hudRect.End.X - 36f * scale, 220f * scale, 410f * scale);
        }
        else
        {
            maxBubbleW = Mathf.Min(winSize.X - 32f * scale, 410f * scale);
        }
        if (maxBubbleW < 140f * scale) return;

        float maxTextW = maxBubbleW - padX * 2f;
        var wrapped = UiStyle.WrapText(font, line.Text, bodyFontSize, maxTextW, maxLines: 3);
        if (wrapped.Count == 0) return;

        // 내용 길이에 맞춰 자연스러운 폭 계산(최소 210dp, 최대 maxBubbleW)
        string kindTag = $"[{UiStyle.NarrativeKindLabel(_current.Kind)}]";
        string speakerName = UiStyle.FormatSpeakerName(line);
        string stepSuffix = _current.Lines.Count > 1 ? $" ({safeIdx + 1}/{_current.Lines.Count})" : "";
        string headerText = $"{kindTag} {speakerName}{stepSuffix}";

        float contentW = UiStyle.MeasureWidth(font, headerText, headerFontSize);
        foreach (string wl in wrapped)
            contentW = Mathf.Max(contentW, UiStyle.MeasureWidth(font, wl, bodyFontSize));

        bool isLastLine = safeIdx + 1 >= _current.Lines.Count;
        string hintText = isLastLine ? "클릭: 닫기 ✕" : "클릭: 다음 ▶";
        contentW = Mathf.Max(contentW, UiStyle.MeasureWidth(font, hintText, hintFontSize));

        float bubbleW = Mathf.Clamp(contentW + padX * 2f + 6f * scale, Mathf.Min(210f * scale, maxBubbleW), maxBubbleW);
        float headerH = headerFontSize * 1.45f;
        float hintH = hintFontSize * 1.5f;
        float bubbleH = padY * 2f + headerH + wrapped.Count * lineH + hintH;

        float bx;
        float by;
        bool drawTail = false;
        float tailTipX = 0f;

        if (hudHiddenPanel)
        {
            if (useRightOfPanel)
            {
                // H4: 패널 우측 빈 공간 하단 정렬(알림 배지 위쪽 여백 확보)
                float minX = expandedRect.End.X + 12f * scale;
                float maxX = Mathf.Max(minX, winSize.X - bubbleW - 16f * scale);
                bx = Mathf.Clamp(minX, minX, maxX);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 40f * scale, 8f * scale, winSize.Y - bubbleH - 8f * scale);
            }
            else
            {
                // 좁은 화면 폴백: 패널 하단 중앙 안쪽
                bx = Mathf.Clamp(expandedRect.GetCenter().X - bubbleW * 0.5f, expandedRect.Position.X + 12f * scale, expandedRect.End.X - bubbleW - 12f * scale);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 12f * scale, expandedRect.Position.Y + 44f * scale, winSize.Y - bubbleH - 8f * scale);
            }
        }
        else if (panelCoversCenter)
        {
            // 확장 패널(구역 상세·일지·승무원)이 중앙을 가릴 때는 HUD 우측 상단 라인에 배치(하단 알림 배지와 겹침 방지)
            bx = Mathf.Clamp(winSize.X - bubbleW - 18f * scale, hudRect.End.X + 12f * scale, winSize.X - bubbleW - 10f * scale);
            by = Mathf.Clamp(hudRect.Position.Y, 8f * scale, winSize.Y - bubbleH - 8f * scale);
        }
        else
        {
            float anchorX = trainBounds.Size.X > 1f ? trainBounds.GetCenter().X : winSize.X * 0.5f;
            float anchorTopY = trainBounds.Size.Y > 1f ? trainBounds.Position.Y : winSize.Y * 0.55f;

            bx = Mathf.Clamp(anchorX - bubbleW * 0.5f, 12f * scale, winSize.X - bubbleW - 12f * scale);
            by = Mathf.Clamp(anchorTopY - bubbleH - 12f * scale, 6f * scale, winSize.Y - bubbleH - 10f * scale);

            // 작은 해상도에서 좌측 HUD와 세로가 겹치면 HUD 오른쪽으로 밀어 겹침 방지
            var tentative = new Rect2(bx, by, bubbleW, bubbleH);
            if (hudRect.Size.X > 1f && tentative.Intersects(hudRect.Grow(4f * scale)))
            {
                float shiftedX = hudRect.End.X + 12f * scale;
                if (shiftedX + bubbleW <= winSize.X - 8f * scale)
                    bx = shiftedX;
            }

            drawTail = by + bubbleH + 8f * scale <= anchorTopY + 6f * scale;
            tailTipX = Mathf.Clamp(anchorX, bx + 18f * scale, bx + bubbleW - 18f * scale);
        }

        var rect = new Rect2(bx, by, bubbleW, bubbleH);
        Color bg = new(0.09f, 0.08f, 0.14f, 0.90f * alpha);
        Color border = UiStyle.NarrativeKindColor(_current.Kind);
        border.A = 0.85f * alpha;

        canvas.DrawRect(new Rect2(rect.Position + new Vector2(2f * scale, 3f * scale), rect.Size), new Color(0f, 0f, 0f, 0.30f * alpha));
        canvas.DrawRect(rect, bg);
        canvas.DrawRect(rect, border, filled: false, width: Mathf.Max(1f, 1.4f * scale));

        if (drawTail)
        {
            float tw = 6f * scale;
            float th = 6f * scale;
            var pts = new[]
            {
                new Vector2(tailTipX - tw, rect.End.Y),
                new Vector2(tailTipX + tw, rect.End.Y),
                new Vector2(tailTipX, rect.End.Y + th),
            };
            canvas.DrawColoredPolygon(pts, bg);
            canvas.DrawLine(pts[0], pts[2], border, Mathf.Max(1f, 1.2f * scale));
            canvas.DrawLine(pts[2], pts[1], border, Mathf.Max(1f, 1.2f * scale));
        }

        HitRect = rect;

        // 화자 헤더
        Color speakerCol = UiStyle.SpeakerColor(line.Speaker);
        speakerCol.A = alpha;
        canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.Position.Y + padY + headerFontSize * 1.05f),
            headerText, HorizontalAlignment.Left, rect.Size.X - padX * 2f, headerFontSize, speakerCol);

        // 대사 본문 (최대 3줄)
        Color textCol = UiStyle.TextPrimary;
        textCol.A = alpha;
        float textY = rect.Position.Y + padY + headerH + bodyFontSize * 1.05f;
        for (int i = 0; i < wrapped.Count; i++)
        {
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, textY + i * lineH),
                wrapped[i], HorizontalAlignment.Left, rect.Size.X - padX * 2f, bodyFontSize, textCol);
        }

        // 클릭 안내(우측 하단): 자동으로 넘어가지 않음을 알린다
        Color hintCol = UiStyle.BrassBright;
        hintCol.A = 0.85f * alpha;
        canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.End.Y - padY - hintFontSize * 0.25f),
            hintText, HorizontalAlignment.Right, rect.Size.X - padX * 2f, hintFontSize, hintCol);
    }

}
