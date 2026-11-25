using System;
using System.Collections.Generic;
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
/// Phase 3B-2 공통 호버 툴팁 렌더러(docs/PHASE3B2_TECH.md 4.1절).
/// WS_EX_NOACTIVATE 비포커스 창에서 커서 폴링 기반으로 동작하며,
/// 동일 대상 위에 0.10초 이상 머무를 때 표시하고 줄바꿈 결과를 캐싱해 프레임당 할당을 최소화한다.
/// </summary>
public sealed class HoverTooltip
{
    private const float HoverDelaySeconds = 0.10f;
    private const float MaxWidthDp = 320f;

    private string? _candidateKey;
    private float _hoverElapsed;
    private bool _visible;
    private Vector2 _cursorPos;
    private TooltipContent _content;

    // 줄바꿈 캐시(L-6: 정적 본문·메타 캐시와 매 프레임 변하는 LiveLine 캐시를 분리)
    private string? _cacheKey;
    private string? _cacheBody;
    private string? _cacheMeta;
    private float _cacheMaxWidth;
    private int _cacheBodyFontSize;
    private int _cacheMetaFontSize;
    private string? _cacheLive;
    private float _cacheLiveMaxWidth;
    private int _cacheLiveFontSize;
    private List<string> _wrappedBody = new();
    private List<string> _wrappedMeta = new();
    private List<string> _wrappedLive = new();

    public bool IsVisible => _visible;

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

    /// <summary>패널 최상단에 툴팁을 그린다. 창 우측·하단 경계를 벗어나면 좌측·상단으로 자동 반전·클램핑한다.</summary>
    public void Draw(CanvasItem canvas, Vector2 winSize, float scale)
    {
        if (!_visible || winSize.X < 40f || winSize.Y < 40f)
            return;

        var font = ThemeDB.FallbackFont;
        float padX = 12f * scale;
        float padY = 9f * scale;
        float maxBoxW = MathF.Min(MaxWidthDp * scale, winSize.X - 16f * scale);
        if (maxBoxW < 96f * scale)
            return;
        float innerMaxW = maxBoxW - padX * 2f;

        // 오너 실기 피드백 1차 반영: 기존(11 / 9 / 9.5 / 8.8pt) 대비 전 구간 +2pt 확대
        int titleFontSize = Mathf.Max(11, Mathf.RoundToInt(13f * scale));
        int tagFontSize = Mathf.Max(10, Mathf.RoundToInt(11f * scale));
        int bodyFontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * scale));
        int metaFontSize = Mathf.Max(10, Mathf.RoundToInt(10.8f * scale));

        EnsureWrapCache(font, innerMaxW, bodyFontSize, metaFontSize);

        float titleW = UiStyle.MeasureWidth(font, _content.Title, titleFontSize);
        float tagW = string.IsNullOrEmpty(_content.Tag) ? 0f : UiStyle.MeasureWidth(font, _content.Tag, tagFontSize) + 12f * scale;
        float neededW = MathF.Min(innerMaxW, titleW + tagW);

        for (int i = 0; i < _wrappedBody.Count; i++)
            neededW = MathF.Max(neededW, UiStyle.MeasureWidth(font, _wrappedBody[i], bodyFontSize));
        for (int i = 0; i < _wrappedMeta.Count; i++)
            neededW = MathF.Max(neededW, UiStyle.MeasureWidth(font, _wrappedMeta[i], metaFontSize));
        for (int i = 0; i < _wrappedLive.Count; i++)
            neededW = MathF.Max(neededW, UiStyle.MeasureWidth(font, _wrappedLive[i], metaFontSize));

        float boxW = MathF.Min(maxBoxW, MathF.Max(160f * scale, neededW + padX * 2f));
        float lineHBody = bodyFontSize * 1.42f;
        float lineHMeta = metaFontSize * 1.40f;
        float headerH = titleFontSize * 1.45f;

        float totalH = padY * 2f + headerH;
        if (_wrappedBody.Count > 0)
            totalH += 5f * scale + _wrappedBody.Count * lineHBody;
        if (_wrappedMeta.Count > 0)
            totalH += 6f * scale + _wrappedMeta.Count * lineHMeta;
        if (_wrappedLive.Count > 0)
            totalH += 6f * scale + _wrappedLive.Count * lineHMeta;

        // 기본 앵커: 커서 우측 하단 (14dp, 16dp) → 창 밖으로 넘치면 좌측/상단 자동 반전 후 클램핑
        float offX = 14f * scale;
        float offY = 16f * scale;
        float margin = 6f * scale;

        float x = _cursorPos.X + offX;
        if (x + boxW > winSize.X - margin)
            x = _cursorPos.X - offX - boxW;
        x = Mathf.Clamp(x, margin, MathF.Max(margin, winSize.X - boxW - margin));

        float y = _cursorPos.Y + offY;
        if (y + totalH > winSize.Y - margin)
            y = _cursorPos.Y - offY - totalH;
        y = Mathf.Clamp(y, margin, MathF.Max(margin, winSize.Y - totalH - margin));

        var box = new Rect2(x, y, boxW, totalH);
        var bg = new Color(UiStyle.PanelBg.R, UiStyle.PanelBg.G, UiStyle.PanelBg.B, 0.97f);

        // 미세 그림자 + 본체 + 밝은 황동 테두리
        canvas.DrawRect(new Rect2(box.Position + new Vector2(2f * scale, 2f * scale), box.Size), new Color(0f, 0f, 0f, 0.42f));
        canvas.DrawRect(box, bg);
        canvas.DrawRect(box, UiStyle.BrassBright, filled: false, width: Mathf.Max(1.2f, 1.5f * scale));

        float curY = box.Position.Y + padY;
        float leftX = box.Position.X + padX;
        float textW = box.Size.X - padX * 2f;

        // 1단: 제목 + 짧은 태그 (겹침 방지를 위해 제목 최대 폭에서 태그 폭 제외)
        float titleBaseline = curY + titleFontSize * 0.92f;
        float titleMaxW = tagW > 0f ? MathF.Max(24f * scale, textW - tagW) : textW;
        canvas.DrawString(font, new Vector2(leftX, titleBaseline), _content.Title,
            HorizontalAlignment.Left, titleMaxW, titleFontSize, UiStyle.BrassBright);

        if (!string.IsNullOrEmpty(_content.Tag))
        {
            canvas.DrawString(font, new Vector2(leftX, titleBaseline), _content.Tag,
                HorizontalAlignment.Right, textW, tagFontSize, UiStyle.TextMuted);
        }

        curY += headerH;
        canvas.DrawLine(
            new Vector2(leftX, curY),
            new Vector2(box.End.X - padX, curY),
            UiStyle.BrassDim,
            Mathf.Max(1f, scale * 0.8f));

        // 2단: 핵심 설명
        if (_wrappedBody.Count > 0)
        {
            curY += 4f * scale;
            for (int i = 0; i < _wrappedBody.Count; i++)
            {
                canvas.DrawString(font, new Vector2(leftX, curY + bodyFontSize * 0.92f), _wrappedBody[i],
                    HorizontalAlignment.Left, textW, bodyFontSize, UiStyle.TextPrimary);
                curY += lineHBody;
            }
        }

        // 3단: 획득·사용/키보드 연동 메타
        if (_wrappedMeta.Count > 0)
        {
            curY += 5f * scale;
            for (int i = 0; i < _wrappedMeta.Count; i++)
            {
                canvas.DrawString(font, new Vector2(leftX, curY + metaFontSize * 0.92f), _wrappedMeta[i],
                    HorizontalAlignment.Left, textW, metaFontSize, UiStyle.TextSecondary);
                curY += lineHMeta;
            }
        }

        // 4단: 현재 런타임 수치
        if (_wrappedLive.Count > 0)
        {
            curY += 5f * scale;
            canvas.DrawLine(
                new Vector2(leftX, curY - 2f * scale),
                new Vector2(box.End.X - padX, curY - 2f * scale),
                new Color(UiStyle.Brass.R, UiStyle.Brass.G, UiStyle.Brass.B, 0.30f),
                Mathf.Max(1f, scale * 0.7f));
            for (int i = 0; i < _wrappedLive.Count; i++)
            {
                canvas.DrawString(font, new Vector2(leftX, curY + metaFontSize * 0.92f), _wrappedLive[i],
                    HorizontalAlignment.Left, textW, metaFontSize, UiStyle.SuccessMint);
                curY += lineHMeta;
            }
        }
    }

    private void EnsureWrapCache(Font font, float innerMaxW, int bodyFontSize, int metaFontSize)
    {
        bool staticValid = string.Equals(_cacheKey, _content.Key, StringComparison.Ordinal)
            && string.Equals(_cacheBody, _content.Body, StringComparison.Ordinal)
            && string.Equals(_cacheMeta, _content.Meta, StringComparison.Ordinal)
            && MathF.Abs(_cacheMaxWidth - innerMaxW) < 0.5f
            && _cacheBodyFontSize == bodyFontSize
            && _cacheMetaFontSize == metaFontSize;

        if (!staticValid)
        {
            _cacheKey = _content.Key;
            _cacheBody = _content.Body;
            _cacheMeta = _content.Meta;
            _cacheMaxWidth = innerMaxW;
            _cacheBodyFontSize = bodyFontSize;
            _cacheMetaFontSize = metaFontSize;

            _wrappedBody = string.IsNullOrWhiteSpace(_content.Body)
                ? new List<string>()
                : UiStyle.WrapText(font, _content.Body, bodyFontSize, innerMaxW);
            _wrappedMeta = string.IsNullOrWhiteSpace(_content.Meta)
                ? new List<string>()
                : UiStyle.WrapText(font, _content.Meta, metaFontSize, innerMaxW);
        }

        bool liveValid = string.Equals(_cacheLive, _content.LiveLine, StringComparison.Ordinal)
            && MathF.Abs(_cacheLiveMaxWidth - innerMaxW) < 0.5f
            && _cacheLiveFontSize == metaFontSize;

        if (!liveValid)
        {
            _cacheLive = _content.LiveLine;
            _cacheLiveMaxWidth = innerMaxW;
            _cacheLiveFontSize = metaFontSize;

            _wrappedLive = string.IsNullOrWhiteSpace(_content.LiveLine)
                ? new List<string>()
                : UiStyle.WrapText(font, _content.LiveLine, metaFontSize, innerMaxW);
        }
    }
}
