using System;
using System.Collections.Generic;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3C 감정 해금 클라이맥스(「기쁨」 작은 생일 파티) 무대 연출. 컷신 카드 양옆에 그린다(GDD 5.3).
/// - 1막(조율): 왼쪽 무대의 조율 장치로 재료 조각 4개가 모여 호박빛으로 녹아들고, 오른쪽은 닫힌 객차 문 틈으로 빛이 샌다.
/// - 2막(파티): 대본의 두 번째 해설 줄(문을 여는 장면)부터 문이 열리며 종이 장식·황동 촛대·초가 켜진 케이크가 드러난다.
///   두 번째 해설 줄이 없으면 대사 절반 지점에서 연다(대본 문구는 건드리지 않고 구조로만 박자를 잡는다).
/// - 마지막 줄: 따뜻한 빛 알갱이가 떠오른다.
/// 창이 좁아 양옆 공간이 모자라면 카드 위쪽 테두리에 종이 장식만 건다.
/// </summary>
public sealed class CelebrationStage
{
    private static readonly Color Amber = new(1.0f, 0.74f, 0.36f);
    private static readonly Color[] BuntingColors =
    {
        new(0.93f, 0.42f, 0.38f), new(0.98f, 0.84f, 0.48f), new(0.46f, 0.72f, 0.86f), new(0.56f, 0.88f, 0.68f),
    };

    private IReadOnlySet<string> _eventIds = new HashSet<string>();
    private string? _activeEntryId;
    private double _time;
    private double _revealAt = -1;

    public void SetEventIds(IReadOnlySet<string> ids) => _eventIds = ids ?? new HashSet<string>();

    public bool Applies(NarrativePresentation? p) => p is not null && _eventIds.Contains(p.SourceId);

    /// <summary>새 컷신을 시작할 때 무대를 1막으로 되돌린다(같은 장면을 다시 열어도 2막에 머물지 않게, 교차 검토 H2).</summary>
    public void Reset()
    {
        _activeEntryId = null;
        _time = 0;
        _revealAt = -1;
    }

    public void Update(NarrativePresentation? current, int lineIndex, float dt)
    {
        if (!Applies(current))
        {
            _activeEntryId = null;
            return;
        }
        if (_activeEntryId != current!.EntryId)
        {
            _activeEntryId = current.EntryId;
            _time = 0;
            _revealAt = -1;
        }
        _time += Math.Max(0f, dt);
        if (_revealAt < 0 && lineIndex >= EmotionTunerPanel.CelebrationRevealLineIndex(current.Lines))
            _revealAt = _time;
    }

    /// <summary>
    /// 카드 양옆 무대 영역. 창이 좁아 양옆 공간이 모자라면 false(카드 위 종이 장식만 건다).
    /// 그리기와 클릭 차단 판정(교차 검토 L5)이 같은 영역을 쓰도록 한곳에서 계산한다.
    /// </summary>
    public static bool TryGetStageRects(Rect2 panel, float scale, out Rect2 left, out Rect2 right)
    {
        float margin = 16f * scale;
        float room = panel.Position.X - margin * 2f;
        if (room < 150f * scale)
        {
            left = right = new Rect2();
            return false;
        }
        float w = MathF.Min(250f * scale, room);
        left = new Rect2(panel.Position.X - margin - w, panel.Position.Y, w, panel.Size.Y);
        right = new Rect2(panel.End.X + margin, panel.Position.Y, w, panel.Size.Y);
        return true;
    }

    private BiomeTheme _theme = BiomeTheme.TwilightDefault;

    public void Draw(CanvasItem canvas, Vector2 winSize, Rect2 panel, NarrativePresentation current, int lineIndex, float scale, BiomeTheme? theme = null)
    {
        _theme = theme ?? BiomeTheme.TwilightDefault;
        bool isLast = lineIndex >= current.Lines.Count - 1;
        float reveal = _revealAt < 0 ? 0f : Mathf.Clamp((float)(_time - _revealAt) / 1.2f, 0f, 1f);
        float tune = Mathf.Clamp((float)_time / 2.4f, 0f, 1f);

        if (!TryGetStageRects(panel, scale, out var left, out var right))
        {
            DrawBunting(canvas, new Vector2(panel.Position.X + 8f * scale, panel.Position.Y + 2f * scale),
                new Vector2(panel.End.X - 8f * scale, panel.Position.Y + 2f * scale), 5f * scale, scale, reveal);
            return;
        }

        DrawStageFrame(canvas, left, scale);
        DrawStageFrame(canvas, right, scale);
        DrawTuner(canvas, left, tune, reveal, scale);
        DrawCarriage(canvas, right, reveal, scale);

        if (isLast && reveal >= 1f)
        {
            DrawSparkles(canvas, left, scale);
            DrawSparkles(canvas, right, scale);
        }
    }

    private static void DrawStageFrame(CanvasItem canvas, Rect2 r, float scale)
    {
        canvas.DrawRect(new Rect2(r.Position + new Vector2(3f * scale, 4f * scale), r.Size), new Color(0f, 0f, 0f, 0.4f));
        canvas.DrawRect(r, new Color(0.10f, 0.08f, 0.10f, 0.96f));
        canvas.DrawRect(r, UiStyle.Brass, filled: false, width: Mathf.Max(1f, 1.5f * scale));
    }

    private void DrawTuner(CanvasItem canvas, Rect2 r, float tune, float reveal, float scale)
    {
        float t = (float)_time;
        float glow = Mathf.Clamp(tune * 1.2f - 0.2f, 0f, 1f);
        var inner = r.Grow(-2f * scale);
        var tunerTex = ArtAssets.LoadWorldSprite(_theme.CelebrationTunerSprite);
        Vector2 c;
        float ring;

        if (tunerTex is not null)
        {
            DrawAspectCover(canvas, tunerTex, inner, Colors.White);
            // stage_tuner.png 기준 황동 톱니 링 코어 중심
            c = new Vector2(inner.Position.X + inner.Size.X * 0.50f, inner.Position.Y + inner.Size.Y * 0.39f);
            ring = MathF.Min(inner.Size.X, inner.Size.Y) * 0.24f;

            // 코어 내부 맥동 글로우 + 재료 조각 흡수 애니메이션
            float pulse = 0.88f + 0.12f * MathF.Sin(t * 3.5f);
            canvas.DrawCircle(c, ring * (0.48f + 0.26f * glow) * pulse, new Color(Amber.R, Amber.G, Amber.B, 0.16f + 0.38f * glow + 0.14f * reveal));
            canvas.DrawCircle(c, ring * 0.25f * pulse, new Color(1.0f, 0.88f, 0.56f, 0.35f + 0.55f * glow));
        }
        else
        {
            c = r.GetCenter() + new Vector2(0f, -6f * scale);
            ring = MathF.Min(r.Size.X, r.Size.Y) * 0.30f;

            // 바깥 톱니 링(천천히 회전) + 받침대
            canvas.DrawRect(new Rect2(c.X - ring * 0.6f, c.Y + ring + 6f * scale, ring * 1.2f, 10f * scale), new Color(0.30f, 0.24f, 0.18f));
            int teeth = 14;
            for (int i = 0; i < teeth; i++)
            {
                float a = t * 0.4f + i * Mathf.Tau / teeth;
                var p = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (ring + 4f * scale);
                canvas.DrawRect(new Rect2(p - new Vector2(3f, 3f) * scale, new Vector2(6f, 6f) * scale), UiStyle.Brass);
            }
            canvas.DrawArc(c, ring, 0f, Mathf.Tau, 32, UiStyle.BrassBright, Mathf.Max(1.5f, 2f * scale));
            canvas.DrawCircle(c, ring * (0.35f + 0.25f * glow), new Color(Amber.R, Amber.G, Amber.B, 0.15f + 0.45f * glow + 0.15f * reveal));
            canvas.DrawCircle(c, ring * 0.22f, new Color(Amber.R, Amber.G, Amber.B, 0.4f + 0.6f * glow));
        }

        // 재료 조각 4개가 가운데로 모여 녹아든다
        Color[] shard = { new(0.98f, 0.62f, 0.30f), new(0.92f, 0.90f, 0.80f), new(0.62f, 0.80f, 0.98f), new(1.0f, 0.86f, 0.52f) };
        for (int i = 0; i < 4; i++)
        {
            float a = -Mathf.Pi / 2f + i * Mathf.Tau / 4f + t * 0.8f * (1f - tune);
            float dist = ring * 0.85f * (1f - tune);
            var p = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * dist;
            float s = 6f * scale * (1f - 0.6f * tune);
            if (tune < 1f)
                canvas.DrawRect(new Rect2(p - new Vector2(s, s) * 0.5f, new Vector2(s, s)), shard[i]);
        }

        var font = ArtAssets.LoadUiFont();
        var labelBand = new Rect2(inner.Position.X, inner.End.Y - 22f * scale, inner.Size.X, 22f * scale);
        canvas.DrawRect(labelBand, new Color(0.08f, 0.06f, 0.09f, 0.72f));
        canvas.DrawString(font, new Vector2(r.Position.X, r.End.Y - 8f * scale), tune >= 1f ? "조율 완료" : "조율 중…",
            HorizontalAlignment.Center, r.Size.X, UiStyle.FontPx(9.5f, scale), tune >= 1f ? Amber : UiStyle.TextSecondary);
    }

    private void DrawCarriage(CanvasItem canvas, Rect2 r, float reveal, float scale)
    {
        float t = (float)_time;
        float floorY = r.End.Y - 26f * scale;
        var inner = r.Grow(-2f * scale);
        var partyTex = ArtAssets.LoadWorldSprite(_theme.CelebrationPartySprite);

        if (partyTex is not null)
        {
            canvas.DrawRect(inner, new Color(0.16f, 0.11f, 0.10f, 1f));
            if (reveal > 0f)
            {
                DrawAspectCover(canvas, partyTex, inner, new Color(1f, 1f, 1f, reveal));
                // 촛불 흔들림(케이크 3개 + 좌우 황동 촛대 2개) 오버레이
                float[] cakeCandleU = { 0.456f, 0.499f, 0.542f };
                for (int i = 0; i < cakeCandleU.Length; i++)
                {
                    var flamePos = new Vector2(inner.Position.X + inner.Size.X * cakeCandleU[i], inner.Position.Y + inner.Size.Y * 0.552f);
                    DrawFlame(canvas, flamePos, t + i * 0.7f, scale, reveal);
                }
                foreach (float cu in new[] { 0.289f, 0.713f })
                {
                    var flamePos = new Vector2(inner.Position.X + inner.Size.X * cu, inner.Position.Y + inner.Size.Y * 0.482f);
                    DrawFlame(canvas, flamePos, t * 1.1f + cu * 10f, scale * 1.15f, reveal);
                }
                canvas.DrawRect(inner, new Color(Amber.R, Amber.G, Amber.B, 0.08f * reveal));
            }
        }
        else
        {
            // 객차 벽·바닥
            canvas.DrawRect(new Rect2(r.Position.X + 2f, r.Position.Y + 2f, r.Size.X - 4f, floorY - r.Position.Y), new Color(0.22f, 0.14f, 0.12f));
            canvas.DrawRect(new Rect2(r.Position.X + 2f, floorY, r.Size.X - 4f, r.End.Y - floorY - 2f), new Color(0.30f, 0.20f, 0.14f));
            for (float x = r.Position.X + 14f * scale; x < r.End.X; x += 22f * scale)
                canvas.DrawLine(new Vector2(x, floorY - 30f * scale), new Vector2(x, floorY), new Color(0.17f, 0.10f, 0.09f), Mathf.Max(1f, scale));
            canvas.DrawRect(new Rect2(r.Position.X + 2f, r.Position.Y + 2f, r.Size.X - 4f, r.Size.Y - 4f), new Color(Amber.R, Amber.G, Amber.B, 0.10f * reveal));

            if (reveal > 0f)
            {
                DrawBunting(canvas, new Vector2(r.Position.X + 8f * scale, r.Position.Y + 14f * scale),
                    new Vector2(r.End.X - 8f * scale, r.Position.Y + 14f * scale), 6f * scale, scale, reveal);

                var cx = r.GetCenter().X;
                var table = new Rect2(cx - 62f * scale, floorY - 34f * scale, 124f * scale, 8f * scale);
                canvas.DrawRect(table, new Color(0.45f, 0.30f, 0.18f, reveal));
                canvas.DrawRect(new Rect2(table.Position.X + 8f * scale, table.End.Y, 6f * scale, 26f * scale), new Color(0.36f, 0.24f, 0.15f, reveal));
                canvas.DrawRect(new Rect2(table.End.X - 14f * scale, table.End.Y, 6f * scale, 26f * scale), new Color(0.36f, 0.24f, 0.15f, reveal));
                canvas.DrawRect(new Rect2(table.Position.X - 4f * scale, table.Position.Y - 3f * scale, table.Size.X + 8f * scale, 4f * scale), new Color(0.94f, 0.92f, 0.86f, reveal));

                var cake = new Rect2(cx - 24f * scale, table.Position.Y - 26f * scale, 48f * scale, 24f * scale);
                canvas.DrawRect(cake, new Color(0.96f, 0.90f, 0.80f, reveal));
                canvas.DrawRect(new Rect2(cake.Position.X, cake.Position.Y + 9f * scale, cake.Size.X, 5f * scale), new Color(0.90f, 0.48f, 0.46f, reveal));
                canvas.DrawRect(new Rect2(cake.Position.X - 3f * scale, cake.End.Y - 2f * scale, cake.Size.X + 6f * scale, 3f * scale), new Color(0.80f, 0.78f, 0.74f, reveal));
                for (int i = 0; i < 3; i++)
                {
                    float x = cake.Position.X + 10f * scale + i * 14f * scale;
                    canvas.DrawRect(new Rect2(x, cake.Position.Y - 10f * scale, 3f * scale, 10f * scale), new Color(0.62f, 0.80f, 0.98f, reveal));
                    DrawFlame(canvas, new Vector2(x + 1.5f * scale, cake.Position.Y - 13f * scale), t + i * 0.7f, scale, reveal);
                }

                foreach (float sx in new[] { table.Position.X + 6f * scale, table.End.X - 6f * scale })
                {
                    canvas.DrawRect(new Rect2(sx - 6f * scale, table.Position.Y - 4f * scale, 12f * scale, 3f * scale), new Color(UiStyle.BrassBright, reveal));
                    canvas.DrawRect(new Rect2(sx - 1.5f * scale, table.Position.Y - 22f * scale, 3f * scale, 18f * scale), new Color(UiStyle.Brass, reveal));
                    canvas.DrawRect(new Rect2(sx - 2f * scale, table.Position.Y - 30f * scale, 4f * scale, 8f * scale), new Color(0.96f, 0.94f, 0.88f, reveal));
                    DrawFlame(canvas, new Vector2(sx, table.Position.Y - 33f * scale), t * 1.1f + sx, scale, reveal);
                }
            }
        }

        // 객차 문: 1막에는 닫힌 채 틈으로 빛이 새고, 2막에서 양쪽으로 열린다
        float doorW = r.Size.X * 0.5f - 6f * scale;
        float open = reveal;
        float doorH = floorY - r.Position.Y - 8f * scale;
        var doorL = new Rect2(r.Position.X + 6f * scale - open * doorW, r.Position.Y + 6f * scale, doorW, doorH);
        var doorR = new Rect2(r.GetCenter().X + open * doorW, r.Position.Y + 6f * scale, doorW, doorH);
        var clip = r.Grow(-3f * scale);
        foreach (var d in new[] { doorL, doorR })
        {
            var vis = d.Intersection(clip);
            if (vis.Size.X < 1f) continue;
            canvas.DrawRect(vis, new Color(0.34f, 0.22f, 0.16f));
            canvas.DrawRect(vis, UiStyle.Brass, filled: false, width: Mathf.Max(1f, scale));
            var win = new Rect2(d.Position.X + d.Size.X * 0.25f, d.Position.Y + 14f * scale, d.Size.X * 0.5f, d.Size.Y * 0.3f).Intersection(clip);
            if (win.Size.X > 1f)
                canvas.DrawRect(win, new Color(0.98f, 0.80f, 0.50f, 0.35f + 0.15f * MathF.Sin(t * 2f)));
        }
        if (open <= 0f)
        {
            float gapX = r.GetCenter().X;
            canvas.DrawLine(new Vector2(gapX, r.Position.Y + 6f * scale), new Vector2(gapX, floorY - 2f * scale),
                new Color(Amber.R, Amber.G, Amber.B, 0.6f + 0.3f * MathF.Sin(t * 3f)), Mathf.Max(1.5f, 2f * scale));
        }
    }

    private static void DrawAspectCover(CanvasItem canvas, Texture2D tex, Rect2 dest, Color modulate)
    {
        Vector2 ts = tex.GetSize();
        if (ts.X <= 0f || ts.Y <= 0f || dest.Size.X <= 0f || dest.Size.Y <= 0f)
            return;
        float destAspect = dest.Size.X / dest.Size.Y;
        float texAspect = ts.X / ts.Y;
        Rect2 src;
        if (texAspect > destAspect)
        {
            float sw = ts.Y * destAspect;
            src = new Rect2((ts.X - sw) * 0.5f, 0f, sw, ts.Y);
        }
        else
        {
            float sh = ts.X / destAspect;
            src = new Rect2(0f, (ts.Y - sh) * 0.5f, ts.X, sh);
        }
        canvas.DrawTextureRectRegion(tex, dest, src, modulate);
    }

    private static void DrawFlame(CanvasItem canvas, Vector2 baseP, float t, float scale, float alpha)
    {
        float flick = 0.8f + 0.2f * MathF.Sin(t * 9f) + 0.1f * MathF.Sin(t * 23f);
        canvas.DrawCircle(baseP, 7f * scale * flick, new Color(Amber.R, Amber.G, Amber.B, 0.18f * alpha));
        canvas.DrawRect(new Rect2(baseP.X - 1.5f * scale, baseP.Y - 4f * scale * flick, 3f * scale, 4f * scale * flick), new Color(1.0f, 0.86f, 0.40f, alpha));
    }

    private static void DrawBunting(CanvasItem canvas, Vector2 a, Vector2 b, float flag, float scale, float alpha)
    {
        if (alpha <= 0f) return;
        canvas.DrawLine(a, b, new Color(0.85f, 0.80f, 0.70f, alpha), Mathf.Max(1f, scale));
        float len = b.X - a.X;
        int n = Math.Max(2, (int)(len / (flag * 2.6f)));
        for (int i = 0; i < n; i++)
        {
            float x = a.X + (i + 0.5f) * len / n;
            float sag = MathF.Sin((i + 0.5f) / n * Mathf.Pi) * 6f * scale;
            var top = new Vector2(x, a.Y + sag);
            var c = BuntingColors[i % BuntingColors.Length];
            canvas.DrawColoredPolygon(new[] { top + new Vector2(-flag, 0f), top + new Vector2(flag, 0f), top + new Vector2(0f, flag * 1.6f) },
                new Color(c, alpha));
        }
    }

    private void DrawSparkles(CanvasItem canvas, Rect2 r, float scale)
    {
        for (int i = 0; i < 10; i++)
        {
            float speed = 18f + (i * 7 % 11);
            float y = r.End.Y - (float)((_time * speed * scale + i * 37f * scale) % (r.Size.Y - 10f * scale)) - 6f * scale;
            float x = r.Position.X + 12f * scale + (i * 53 % 100) / 100f * (r.Size.X - 24f * scale) + MathF.Sin((float)_time * 2f + i) * 4f * scale;
            float s = (2f + i % 3) * scale;
            canvas.DrawRect(new Rect2(x, y, s, s), new Color(Amber.R, Amber.G, Amber.B, 0.75f));
        }
    }
}
