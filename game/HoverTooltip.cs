using System;
using Godot;

namespace DesktopRail.Game;

public readonly record struct TooltipContent(
    string Key,
    string Title,
    string Tag,
    string Body,
    string? Meta = null,
    string? LiveLine = null);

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

     public void Hide()
    {
        _visible = false;
        _candidateKey = null;
        _hoverElapsed = 0f;
    }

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
