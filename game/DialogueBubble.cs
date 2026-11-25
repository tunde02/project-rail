using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 비방해 말풍선 UI(docs/PHASE3_TECH.md 3.2·4.1절).
/// - StoryEngine의 비파괴 TryPeekBubble / AcknowledgeBubble 큐와 연동해 표시 완료 전 유실을 방지한다.
/// - 클릭을 가로채지 않으며(클릭 투과 준수), 일반 뷰 반투명(클릭 통과) 모드(Main.Modulate) 시 함께 반투명해진다.
/// - 대사 1줄 기본 표시 시간 6.0초(DialogueLine.DurationSec 생략 시) 적용.
/// </summary>
public sealed class DialogueBubble
{
    public const double DefaultDurationSec = 6.0;
    private const float FadeInSec = 0.22f;
    private const float FadeOutSec = 0.35f;

    private string? _activeEntryId;
    private int _lineIndex;
    private float _lineElapsed;
    private NarrativePresentation? _current;

    public bool IsVisible => _current is not null;

    /// <summary>
    /// 말풍선 큐를 비파괴 조회하고 타이머를 갱신한다.
    /// canDisplay=false(접기·컷신 재생 중)면 타이머를 멈추고 현재 항목을 그대로 유지한다.
    /// </summary>
    public void Update(float dt, StoryEngine story, bool canDisplay)
    {
        if (!canDisplay)
        {
            _current = null;
            return;
        }

        if (!story.TryPeekBubble(out var bubble) || bubble is null)
        {
            Reset();
            return;
        }

        if (bubble.Lines.Count == 0)
        {
            story.AcknowledgeBubble(bubble.EntryId);
            Reset();
            return;
        }

        if (!string.Equals(_activeEntryId, bubble.EntryId, StringComparison.Ordinal))
        {
            _activeEntryId = bubble.EntryId;
            _lineIndex = 0;
            _lineElapsed = 0f;
        }

        _current = bubble;
        _lineElapsed += MathF.Max(0f, dt);

        var line = bubble.Lines[Math.Clamp(_lineIndex, 0, bubble.Lines.Count - 1)];
        float duration = (float)(line.DurationSec ?? DefaultDurationSec);
        duration = Mathf.Clamp(duration, 2.0f, 20.0f);

        if (_lineElapsed >= duration)
        {
            if (_lineIndex + 1 < bubble.Lines.Count)
            {
                _lineIndex++;
                _lineElapsed = 0f;
            }
            else
            {
                story.AcknowledgeBubble(bubble.EntryId);
                Reset();
            }
        }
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

        int safeIdx = Math.Clamp(_lineIndex, 0, _current.Lines.Count - 1);
        var line = _current.Lines[safeIdx];
        float duration = Mathf.Clamp((float)(line.DurationSec ?? DefaultDurationSec), 2.0f, 20.0f);

        float alpha = 1f;
        if (_lineElapsed < FadeInSec)
            alpha = Mathf.Clamp(_lineElapsed / FadeInSec, 0f, 1f);
        else if (_lineElapsed > duration - FadeOutSec)
            alpha = Mathf.Clamp((duration - _lineElapsed) / FadeOutSec, 0f, 1f);

        if (alpha <= 0.01f) return;

        var font = ThemeDB.FallbackFont;
        int headerFontSize = Mathf.Max(8, Mathf.RoundToInt(9.5f * scale));
        int bodyFontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * scale));
        float padX = 11f * scale;
        float padY = 7f * scale;
        float lineH = 16f * scale;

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
        var wrapped = UiStyle.WrapText(font, line.Text, bodyFontSize, maxTextW, maxLines: 2);
        if (wrapped.Count == 0) return;

        // 내용 길이에 맞춰 자연스러운 폭 계산(최소 210dp, 최대 maxBubbleW)
        string kindTag = $"[{UiStyle.NarrativeKindLabel(_current.Kind)}]";
        string speakerName = UiStyle.FormatSpeakerName(line);
        string stepSuffix = _current.Lines.Count > 1 ? $" ({safeIdx + 1}/{_current.Lines.Count})" : "";
        string headerText = $"{kindTag} {speakerName}{stepSuffix}";

        float contentW = UiStyle.MeasureWidth(font, headerText, headerFontSize);
        foreach (string wl in wrapped)
            contentW = Mathf.Max(contentW, UiStyle.MeasureWidth(font, wl, bodyFontSize));

        float bubbleW = Mathf.Clamp(contentW + padX * 2f + 6f * scale, Mathf.Min(210f * scale, maxBubbleW), maxBubbleW);
        float headerH = 15f * scale;
        float bubbleH = padY * 2f + headerH + wrapped.Count * lineH;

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

        // 화자 헤더
        Color speakerCol = UiStyle.SpeakerColor(line.Speaker);
        speakerCol.A = alpha;
        canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.Position.Y + padY + 11f * scale),
            headerText, HorizontalAlignment.Left, rect.Size.X - padX * 2f, headerFontSize, speakerCol);

        // 대사 본문 (최대 2줄)
        Color textCol = UiStyle.TextPrimary;
        textCol.A = alpha;
        float textY = rect.Position.Y + padY + headerH + 12f * scale;
        for (int i = 0; i < wrapped.Count; i++)
        {
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, textY + i * lineH),
                wrapped[i], HorizontalAlignment.Left, rect.Size.X - padX * 2f, bodyFontSize, textCol);
        }
    }

    private void Reset()
    {
        _activeEntryId = null;
        _lineIndex = 0;
        _lineElapsed = 0f;
        _current = null;
    }
}
