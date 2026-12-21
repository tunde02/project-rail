using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 컷신·튜토리얼 상태·레이아웃 컨트롤러(docs/PHASE3_TECH.md 3.2·4.1절).
/// 카드 UI와 버튼 입력은 Control 장면(game/ui/CutsceneOverlay.tscn + CutscenePanel.cs, UI-06)이 전담하며,
/// 이 클래스는 상태·타이핑 연출·레이아웃 계산·해금 클라이맥스 2D 무대(CelebrationStage) 그리기를 관리한다.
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
    private readonly CelebrationStage _stage = new();

    /// <summary>Phase 3C: 감정 해금 클라이맥스 무대 연출(대상 이벤트 ID는 Main이 로드된 장에서 넣는다).</summary>
    public CelebrationStage Stage => _stage;

    public bool IsActive => _current is not null;
    public NarrativePresentation? Current => _current;
    public bool IsReplay => _isReplay;
    public int LineIndex => _lineIndex;
    public bool IsForcedActive => _current is { DisplayMode: CutsceneDisplayMode.Forced } && !_isReplay;
    public Rect2 PanelRect => _panelRect;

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

    /// <summary>컷신 카드 및 양옆 2D 무대 배치 기준 사각형(PanelRect)을 계산한다.</summary>
    public void UpdateLayout(Vector2 winSize, Rect2 hudRect, float scale, float offsetY = 0f)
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
        float bottomLimit = hudRect.Size.X > 1f && offsetY == 0f ? (hudRect.Position.Y - 12f * scale) : (winSize.Y - 14f * scale);
        float availableH = Mathf.Max(140f * scale, bottomLimit - topPad);
        float panelH = Mathf.Min(270f * scale, availableH);

        float panelX = (winSize.X - panelW) * 0.5f;
        float panelY = offsetY + topPad + (availableH - panelH) * 0.5f;
        _panelRect = new Rect2(panelX, panelY, panelW, panelH);
    }

    public string GetVisibleText(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        int visibleLen = Math.Clamp((int)(_lineElapsed * CharsPerSecond) + 1, 1, text.Length);
        return visibleLen >= text.Length ? text : text[..visibleLen];
    }

    /// <summary>타이핑 연출 중이면 문장 완성, 완성 상태면 다음 줄, 마지막 줄이면 컷신 완료.</summary>
    public void AdvanceOrComplete(out NarrativePresentation? completedCutscene, out bool wasReplay)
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
        int visibleChars = string.IsNullOrEmpty(line.Text)
            ? 0
            : Math.Clamp((int)(_lineElapsed * CharsPerSecond) + 1, 1, line.Text.Length);
        if (visibleChars < line.Text.Length)
        {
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

    public void Skip(out NarrativePresentation? completedCutscene, out bool wasReplay)
    {
        completedCutscene = _current;
        wasReplay = _isReplay;
        CloseWithoutComplete();
    }

    public bool DismissLater()
    {
        if (_current is null || IsForcedActive) return false;
        CloseWithoutComplete();
        return true;
    }

    /// <summary>해금 클라이맥스 양옆 2D 무대(CelebrationStage)만 그린다. 카드 UI는 CutscenePanel(Control)이 그린다.</summary>
    public void DrawStage(CanvasItem canvas, Vector2 winSize, Rect2 hudRect, float scale, BiomeTheme? theme = null)
    {
        if (_current is null || _panelRect.Size.X <= 1f) return;
        if (_stage.Applies(_current))
            _stage.Draw(canvas, winSize, _panelRect, _current, _lineIndex, scale, theme);
    }
}
