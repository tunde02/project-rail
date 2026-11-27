using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 컷신·튜토리얼 오버레이(docs/PHASE3_TECH.md 3.2·4.1절).
/// - Forced(오프닝·첫 연료 부족 튜토리얼): 기본 바(18%)에서도 비포커스(NOACTIVATE) 55% 자동 확장 후 재생.
/// - Notification(클라이맥스 등): 사용자가 우체통 배지 또는 일지에서 열 때만 재생.
/// - 재생 중에는 창 전체가 클릭을 받는다(2026-11-27 오너 지시, 이전에는 패널 밖 투과). 해금 클라이맥스 양옆 무대 위 클릭은 아무 동작 없이 소비한다(교차 검토 L5).
/// </summary>
public sealed class CutsceneOverlay
{
    private const float CharsPerSecond = 42f;

    private NarrativePresentation? _current;
    private bool _isReplay;
    private int _lineIndex;
    private float _lineElapsed;

    private Rect2 _panelRect;
    private float _layoutScale = 1f;
    private Rect2 _dialogueHitRect;
    private Rect2 _nextBtnRect;
    private Rect2 _skipBtnRect;
    private Rect2 _laterBtnRect;
    private readonly CelebrationStage _stage = new();

    /// <summary>Phase 3C: 감정 해금 클라이맥스 무대 연출(대상 이벤트 ID는 Main이 로드된 장에서 넣는다).</summary>
    public CelebrationStage Stage => _stage;

    public bool IsActive => _current is not null;
    public NarrativePresentation? Current => _current;
    public bool IsForcedActive => _current is { DisplayMode: CutsceneDisplayMode.Forced } && !_isReplay;
    public Rect2 PanelRect => _panelRect;

    /// <summary>
    /// 해금 클라이맥스의 양옆 무대 위인지. 무대 위 클릭을 아무 동작 없이 소비하는 데 쓴다(오너 결정, 교차 검토 L5).
    /// 클릭 투과는 2026-11-27부터 컷신 중에 쓰지 않는다.
    /// </summary>
    public bool IsOverStage(Vector2 pos) =>
        _current is not null && _panelRect.Size.X > 1f && _stage.Applies(_current)
        && CelebrationStage.TryGetStageRects(_panelRect, _layoutScale, out var left, out var right)
        && (left.HasPoint(pos) || right.HasPoint(pos));

    public void Start(NarrativePresentation presentation, bool isReplay = false)
    {
        _current = presentation ?? throw new ArgumentNullException(nameof(presentation));
        _isReplay = isReplay;
        _lineIndex = 0;
        _lineElapsed = 0f;
        _stage.Reset();
    }

    /// <summary>개발용(--dev-shot): 지정한 줄로 바로 이동하고 타이핑 연출을 끝낸다.</summary>
    public void DevJumpToLine(int index)
    {
        if (_current is null || _current.Lines.Count == 0) return;
        _lineIndex = Math.Clamp(index, 0, _current.Lines.Count - 1);
        _lineElapsed = (_current.Lines[_lineIndex].Text.Length + 10) / CharsPerSecond;
    }

    public void CloseWithoutComplete()
    {
        _current = null;
        _isReplay = false;
        _lineIndex = 0;
        _lineElapsed = 0f;
        _panelRect = new Rect2();
    }

    public void Update(float dt)
    {
        _stage.Update(_current, _lineIndex, dt);
        if (_current is null) return;
        _lineElapsed += MathF.Max(0f, dt);
    }

    /// <summary>레이아웃을 계산해 클릭 투과 판정(PanelRect)을 렌더링 전에도 정확히 유지한다.</summary>
    public void UpdateLayout(Vector2 winSize, Rect2 hudRect, float scale)
    {
        if (_current is null)
        {
            _panelRect = new Rect2();
            return;
        }

        _layoutScale = scale;
        float marginX = 24f * scale;
        float panelW = Mathf.Min(winSize.X - marginX * 2f, 680f * scale);
        float topPad = 14f * scale;
        float bottomLimit = hudRect.Position.Y - 12f * scale;
        float availableH = Mathf.Max(140f * scale, bottomLimit - topPad);
        float panelH = Mathf.Min(270f * scale, availableH);

        float panelX = (winSize.X - panelW) * 0.5f;
        float panelY = topPad + (availableH - panelH) * 0.5f;
        _panelRect = new Rect2(panelX, panelY, panelW, panelH);

        float pad = 14f * scale;
        float headerH = 36f * scale;
        float footerH = 38f * scale;
        _dialogueHitRect = new Rect2(
            _panelRect.Position.X + pad,
            _panelRect.Position.Y + headerH,
            _panelRect.Size.X - pad * 2f,
            Mathf.Max(40f * scale, _panelRect.Size.Y - headerH - footerH - 4f * scale));

        float btnY = _panelRect.End.Y - footerH + 4f * scale;
        float btnH = 27f * scale;
        float nextW = 94f * scale;
        float skipW = 76f * scale;
        float laterW = 72f * scale;
        float gap = 8f * scale;

        _nextBtnRect = new Rect2(_panelRect.End.X - pad - nextW, btnY, nextW, btnH);
        _skipBtnRect = new Rect2(_nextBtnRect.Position.X - gap - skipW, btnY, skipW, btnH);
        _laterBtnRect = !IsForcedActive
            ? new Rect2(_skipBtnRect.Position.X - gap - laterW, btnY, laterW, btnH)
            : new Rect2();
    }

    /// <summary>
    /// 컷신 입력을 처리한다. 컷신이 완료되었거나 닫혔으면 out 인자로 상태를 알린다.
    /// </summary>
    public bool HandleInput(
        InputEvent e,
        out NarrativePresentation? completedCutscene,
        out bool dismissedWithoutComplete,
        out bool wasReplay)
    {
        completedCutscene = null;
        dismissedWithoutComplete = false;
        wasReplay = _isReplay;

        if (_current is null) return false;
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
            return false;

        if (!_panelRect.HasPoint(mb.Position))
            return IsOverStage(mb.Position); // 무대 위 클릭은 아무 동작 없이 소비한다(L5)

        if (!IsForcedActive && _laterBtnRect.Size.X > 1f && _laterBtnRect.HasPoint(mb.Position))
        {
            CloseWithoutComplete();
            dismissedWithoutComplete = true;
            return true;
        }

        if (_skipBtnRect.HasPoint(mb.Position))
        {
            completedCutscene = _current;
            wasReplay = _isReplay;
            CloseWithoutComplete();
            return true;
        }

        if (_nextBtnRect.HasPoint(mb.Position) || _dialogueHitRect.HasPoint(mb.Position))
        {
            AdvanceOrComplete(out completedCutscene, out wasReplay);
            return true;
        }

        // 패널 내부 빈 공간 클릭은 소비해 뒤 UI 오작동 방지
        return true;
    }

    private void AdvanceOrComplete(out NarrativePresentation? completedCutscene, out bool wasReplay)
    {
        completedCutscene = null;
        wasReplay = _isReplay;
        if (_current is null) return;

        if (_current.Lines.Count == 0)
        {
            completedCutscene = _current;
            CloseWithoutComplete();
            return;
        }

        var line = _current.Lines[Math.Clamp(_lineIndex, 0, _current.Lines.Count - 1)];
        int visibleChars = VisibleCharCount(line.Text);
        if (visibleChars < line.Text.Length)
        {
            // 타이핑 연출 중 클릭하면 즉시 전체 문장 표시
            _lineElapsed = (line.Text.Length + 10) / CharsPerSecond;
            return;
        }

        if (_lineIndex + 1 < _current.Lines.Count)
        {
            _lineIndex++;
            _lineElapsed = 0f;
            return;
        }

        completedCutscene = _current;
        CloseWithoutComplete();
    }

    public void Draw(CanvasItem canvas, Vector2 winSize, Rect2 hudRect, float scale)
    {
        if (_current is null) return;
        UpdateLayout(winSize, hudRect, scale);

        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1.5f, 2f * scale);

        if (_stage.Applies(_current))
            _stage.Draw(canvas, winSize, _panelRect, _current, _lineIndex, scale);

        // 외곽 그림자 + 이중 황동 프레임 카드
        var shadow = new Rect2(_panelRect.Position + new Vector2(4f * scale, 5f * scale), _panelRect.Size);
        canvas.DrawRect(shadow, new Color(0f, 0f, 0f, 0.45f));
        canvas.DrawRect(_panelRect, UiStyle.PanelBg);
        canvas.DrawRect(_panelRect, UiStyle.BrassBright, filled: false, width: borderW);
        canvas.DrawRect(_panelRect.Grow(-3f * scale), UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        float pad = 14f * scale;
        float headerH = 36f * scale;

        // 상단 헤더: 종류 배지 + 제목 + 진행 카운터
        var headerBg = new Rect2(_panelRect.Position.X + 2f * scale, _panelRect.Position.Y + 2f * scale,
            _panelRect.Size.X - 4f * scale, headerH - 2f * scale);
        canvas.DrawRect(headerBg, new Color(0.14f, 0.12f, 0.19f, 0.96f));
        canvas.DrawLine(
            new Vector2(_panelRect.Position.X + 4f * scale, _panelRect.Position.Y + headerH),
            new Vector2(_panelRect.End.X - 4f * scale, _panelRect.Position.Y + headerH),
            UiStyle.BrassDim, Mathf.Max(1f, scale));

        string badgeText = _isReplay
            ? "다시 보기"
            : _current.Kind == NarrativeKind.Tutorial
                ? "안내"
                : _current.DisplayMode == CutsceneDisplayMode.Forced
                    ? "오프닝"
                    : "새 장면";
        Color badgeCol = _current.Kind == NarrativeKind.Tutorial
            ? new Color(0.96f, 0.62f, 0.30f)
            : UiStyle.BrassBright;

        var badgeRect = new Rect2(_panelRect.Position.X + pad, _panelRect.Position.Y + 7f * scale, 70f * scale, 22f * scale);
        canvas.DrawRect(badgeRect, new Color(badgeCol.R * 0.25f, badgeCol.G * 0.25f, badgeCol.B * 0.25f, 0.95f));
        canvas.DrawRect(badgeRect, badgeCol, filled: false, width: Mathf.Max(1f, scale));
        canvas.DrawString(font, badgeRect.Position + new Vector2(4f * scale, 15.5f * scale), badgeText,
            HorizontalAlignment.Center, badgeRect.Size.X - 8f * scale, UiStyle.FontPx(9.5f, scale), badgeCol);

        int totalLines = Math.Max(1, _current.Lines.Count);
        string stepText = $"{Math.Min(_lineIndex + 1, totalLines)} / {totalLines}";
        float stepW = 60f * scale;
        canvas.DrawString(font, new Vector2(badgeRect.End.X + 10f * scale, _panelRect.Position.Y + 24f * scale),
            _current.Title, HorizontalAlignment.Left,
            Mathf.Max(40f, _panelRect.Size.X - (badgeRect.End.X - _panelRect.Position.X) - stepW - pad - 16f * scale),
            UiStyle.FontPx(11.5f, scale), UiStyle.TextPrimary);

        canvas.DrawString(font, new Vector2(_panelRect.End.X - pad - stepW, _panelRect.Position.Y + 24f * scale),
            stepText, HorizontalAlignment.Right, stepW, UiStyle.FontPx(10f, scale), UiStyle.TextSecondary);

        // 본문 영역: 좌측 초상화 메달 + 우측 화자명·대사
        if (_current.Lines.Count > 0)
        {
            var line = _current.Lines[Math.Clamp(_lineIndex, 0, _current.Lines.Count - 1)];
            bool isNarrator = string.Equals(line.Speaker, "narrator", StringComparison.OrdinalIgnoreCase);

            float textLeft = _dialogueHitRect.Position.X + 6f * scale;
            if (!isNarrator)
            {
                float portraitSize = Mathf.Min(76f * scale, _dialogueHitRect.Size.Y - 12f * scale);
                var portraitRect = new Rect2(
                    _dialogueHitRect.Position.X + 4f * scale,
                    _dialogueHitRect.Position.Y + (_dialogueHitRect.Size.Y - portraitSize) * 0.5f,
                    portraitSize,
                    portraitSize);
                DrawPortrait(canvas, portraitRect, line.Speaker, line.Mood, scale);
                textLeft = portraitRect.End.X + 14f * scale;
            }

            float textMaxW = Mathf.Max(80f * scale, _dialogueHitRect.End.X - textLeft - 8f * scale);
            float cursorY = _dialogueHitRect.Position.Y + 24f * scale;

            // 화자명 + 감정 태그
            string speakerLabel = UiStyle.FormatSpeakerName(line);
            string? moodTag = UiStyle.FormatMoodTag(line.Mood);
            string headerLine = moodTag is not null ? $"{speakerLabel}  ·  {moodTag}" : speakerLabel;
            canvas.DrawString(font, new Vector2(textLeft, cursorY), headerLine,
                HorizontalAlignment.Left, textMaxW, UiStyle.FontPx(11f, scale), UiStyle.SpeakerColor(line.Speaker));

            cursorY += 25f * scale;
            int visibleLen = VisibleCharCount(line.Text);
            string shownText = visibleLen >= line.Text.Length ? line.Text : line.Text[..visibleLen];
            int bodyFontSize = UiStyle.FontPx(12f, scale);
            float lineHeight = 23f * scale;
            int maxBodyLines = Math.Max(2, (int)((_dialogueHitRect.End.Y - cursorY + 12f * scale) / lineHeight));

            var wrapped = UiStyle.WrapText(font, shownText, bodyFontSize, textMaxW, maxBodyLines);
            for (int i = 0; i < wrapped.Count; i++)
            {
                canvas.DrawString(font, new Vector2(textLeft, cursorY + i * lineHeight), wrapped[i],
                    HorizontalAlignment.Left, textMaxW, bodyFontSize, UiStyle.TextPrimary);
            }
        }

        // 하단 안내 + 제어 버튼
        string hint = "대사 영역 클릭으로 다음 진행  |  카드 밖은 뒤 앱 클릭 투과";
        float hintMaxW = Mathf.Max(40f, (_laterBtnRect.Size.X > 1f ? _laterBtnRect.Position.X : _skipBtnRect.Position.X) - (_panelRect.Position.X + pad) - 8f * scale);
        canvas.DrawString(font, new Vector2(_panelRect.Position.X + pad, _nextBtnRect.Position.Y + 18f * scale),
            hint, HorizontalAlignment.Left, hintMaxW, UiStyle.FontPx(9.5f, scale), UiStyle.TextMuted);

        if (!IsForcedActive && _laterBtnRect.Size.X > 1f)
            UiStyle.DrawButton(canvas, _laterBtnRect, "나중에", enabled: true, highlighted: false, scale, font, 10f);

        UiStyle.DrawButton(canvas, _skipBtnRect, "건너뛰기", enabled: true, highlighted: false, scale, font, 10f);

        bool isLastLine = _current.Lines.Count == 0 || _lineIndex >= _current.Lines.Count - 1;
        string nextLabel = isLastLine ? "완료 ✓" : "다음 ▶";
        UiStyle.DrawButton(canvas, _nextBtnRect, nextLabel, enabled: true, highlighted: true, scale, font, 10f);
    }

    private int VisibleCharCount(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return Math.Clamp((int)(_lineElapsed * CharsPerSecond) + 1, 1, text.Length);
    }

    /// <summary>캐릭터 시트 최종 교체 전 임시 프로시저럴 스팀펑크 초상화 메달.</summary>
    private static void DrawPortrait(CanvasItem canvas, Rect2 r, string speaker, string? mood, float scale)
    {
        Color accent = UiStyle.SpeakerColor(speaker);
        canvas.DrawRect(r, new Color(0.11f, 0.10f, 0.16f, 0.96f));
        canvas.DrawRect(r, accent, filled: false, width: Mathf.Max(1.5f, 1.5f * scale));

        float cx = r.GetCenter().X;
        float w = r.Size.X;
        float h = r.Size.Y;

        switch (speaker.ToLowerInvariant())
        {
            case "scientist":
                // 백발~은발 내림머리 + 어두운 코트 + 황동 고글 실루엣(GDD 5.2)
                canvas.DrawRect(new Rect2(cx - w * 0.28f, r.End.Y - h * 0.34f, w * 0.56f, h * 0.32f), new Color(0.24f, 0.22f, 0.26f));
                canvas.DrawCircle(new Vector2(cx, r.Position.Y + h * 0.42f), w * 0.21f, new Color(0.90f, 0.80f, 0.72f));
                canvas.DrawRect(new Rect2(cx - w * 0.23f, r.Position.Y + h * 0.17f, w * 0.46f, h * 0.19f), new Color(0.84f, 0.85f, 0.88f));
                canvas.DrawRect(new Rect2(cx - w * 0.20f, r.Position.Y + h * 0.29f, w * 0.16f, h * 0.08f), UiStyle.BrassBright);
                canvas.DrawRect(new Rect2(cx + w * 0.04f, r.Position.Y + h * 0.29f, w * 0.16f, h * 0.08f), UiStyle.BrassBright);
                break;

            case "girl":
                // 남색 원피스 + 흰 옷깃 + 세미롱 + 밑테 안경 포인트 + 표정(GDD 5.2)
                canvas.DrawRect(new Rect2(cx - w * 0.25f, r.End.Y - h * 0.34f, w * 0.50f, h * 0.32f), new Color(0.14f, 0.18f, 0.34f));
                canvas.DrawRect(new Rect2(cx - w * 0.14f, r.End.Y - h * 0.34f, w * 0.28f, h * 0.10f), new Color(0.95f, 0.95f, 0.97f));
                canvas.DrawRect(new Rect2(cx - w * 0.24f, r.Position.Y + h * 0.18f, w * 0.48f, h * 0.42f), new Color(0.26f, 0.22f, 0.30f));
                canvas.DrawCircle(new Vector2(cx, r.Position.Y + h * 0.42f), w * 0.19f, new Color(0.94f, 0.87f, 0.82f));
                // 청회색 눈 + 밑테 안경
                canvas.DrawRect(new Rect2(cx - w * 0.11f, r.Position.Y + h * 0.40f, w * 0.07f, h * 0.05f), new Color(0.46f, 0.64f, 0.74f));
                canvas.DrawRect(new Rect2(cx + w * 0.04f, r.Position.Y + h * 0.40f, w * 0.07f, h * 0.05f), new Color(0.46f, 0.64f, 0.74f));
                canvas.DrawLine(new Vector2(cx - w * 0.12f, r.Position.Y + h * 0.46f), new Vector2(cx - w * 0.03f, r.Position.Y + h * 0.46f), UiStyle.Brass, Mathf.Max(1f, scale));
                canvas.DrawLine(new Vector2(cx + w * 0.03f, r.Position.Y + h * 0.46f), new Vector2(cx + w * 0.12f, r.Position.Y + h * 0.46f), UiStyle.Brass, Mathf.Max(1f, scale));
                if (string.Equals(mood, "smile", StringComparison.OrdinalIgnoreCase))
                {
                    canvas.DrawArc(new Vector2(cx, r.Position.Y + h * 0.50f), w * 0.06f, 0.2f, Mathf.Pi - 0.2f, 8, new Color(0.66f, 0.34f, 0.34f), Mathf.Max(1.2f, scale));
                }
                break;

            default:
                // 승무원/승객 황동 배지 아이콘
                canvas.DrawCircle(r.GetCenter(), w * 0.28f, new Color(accent.R, accent.G, accent.B, 0.22f));
                canvas.DrawArc(r.GetCenter(), w * 0.28f, 0, Mathf.Tau, 18, accent, Mathf.Max(1.5f, 1.5f * scale));
                canvas.DrawCircle(r.GetCenter() + new Vector2(0, -h * 0.06f), w * 0.10f, accent);
                canvas.DrawRect(new Rect2(cx - w * 0.16f, r.GetCenter().Y + h * 0.06f, w * 0.32f, h * 0.16f), accent);
                break;
        }
    }
}
