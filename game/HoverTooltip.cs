using System;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 호버 툴팁에 표시할 최대 4단 콘텐츠(제목+태그, 핵심 설명, 획득·사용 메타, 런타임 수치).
/// </summary>
public readonly record struct TooltipContent(
    string Key,
    string Title,
    string Tag,
    string Body,
    string? Meta = null,
    string? LiveLine = null);

/// <summary>
/// Phase 3B-2 공통 호버 툴팁 상태 컨트롤러(docs/PHASE3B2_TECH.md 4.1절).
/// 실제 렌더링은 Control 장면(game/ui/HoverTooltip.tscn + HoverTooltipPanel.cs, UI-07)이 전담한다.
/// </summary>
public sealed class HoverTooltip
{
    private const float HoverDelaySeconds = 0.10f;

    private string? _candidateKey;
    private float _hoverElapsed;
    private bool _visible;
    private Vector2 _cursorPos;
    private TooltipContent _content;

    public bool IsVisible => _visible;
    public Vector2 CursorPos => _cursorPos;
    public TooltipContent Content => _content;

    /// <summary>즉시 툴팁을 숨기고 호버 타이머를 초기화한다(클릭·드래그·뷰 전환 시 호출).</summary>
    public void Hide()
    {
        _visible = false;
        _candidateKey = null;
        _hoverElapsed = 0f;
    }

    /// <summary>매 프레임 커서 폴링 결과를 반영한다.</summary>
    public void Update(float dt, Vector2 localMouse, bool hasTarget, TooltipContent content)
    {
        if (!hasTarget || string.IsNullOrEmpty(content.Key))
        {
            Hide();
            return;
        }

        _cursorPos = localMouse;
        _content = content;

        if (!string.Equals(_candidateKey, content.Key, StringComparison.Ordinal))
        {
            _candidateKey = content.Key;
            _hoverElapsed = 0f;
            _visible = false;
            return;
        }

        _hoverElapsed += MathF.Max(0f, dt);
        if (_hoverElapsed >= HoverDelaySeconds)
            _visible = true;
    }
}
