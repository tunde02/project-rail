using System;
using Godot;

namespace DesktopRail.Game;

public static class CodexIconDrawer
{
    public static void DrawIcon(CanvasItem canvas, Rect2 rect, string iconKey, bool locked, float scale)
    {
        if (rect.Size.X < 6f || rect.Size.Y < 6f) return;

             Color bg = locked
            ? new Color(0.08f, 0.08f, 0.12f, 0.92f)
            : new Color(0.11f, 0.10f, 0.16f, 0.95f);
        Color frame = locked ? new Color(0.32f, 0.30f, 0.38f, 0.65f) : UiStyle.Brass;
        canvas.DrawRect(rect, bg);
        canvas.DrawRect(rect, frame, filled: false, width: Mathf.Max(1f, 1.2f * scale));

        if (locked)
        {
            DrawLockedSilhouette(canvas, rect, scale);
            return;
        }

             if (!string.IsNullOrWhiteSpace(iconKey) && ArtAssets.LoadIcon(iconKey) is { } tex)
        {
            float pad = MathF.Max(2f, rect.Size.X * 0.08f);
            var texRect = new Rect2(rect.Position.X + pad, rect.Position.Y + pad, rect.Size.X - pad * 2f, rect.Size.Y - pad * 2f);
            canvas.DrawTextureRect(tex, texRect, tile: false);
            return;
        }

        Vector2 c = rect.GetCenter();
        float r = MathF.Min(rect.Size.X, rect.Size.Y) * 0.38f;
        float lw = MathF.Max(1.2f, r * 0.08f);

        switch (iconKey)
        {
            case "art_girl_clockwork":
                DrawGirlClockworkKey(canvas, c, r, lw);
                break;
            case "art_pocket_watch":
                DrawPocketWatch(canvas, c, r, lw);
                break;
            case "mat_joy_spark":
                DrawJoySpark(canvas, c, r, lw);
                break;
            case "art_mail_bundle":
                DrawMailBundle(canvas, c, r, lw);
                break;
            case "mat_joy_letter":
                DrawWaxSeal(canvas, c, r, lw);
                break;
            case "art_music_box":
                DrawMusicBox(canvas, c, r, lw);
                break;
            case "mat_joy_melody":
                DrawMusicBoxComb(canvas, c, r, lw);
                break;
            case "art_birthday_cake":
                DrawBirthdayCake(canvas, c, r, lw);
                break;
            case "mat_joy_candle":
                DrawWaxCandle(canvas, c, r, lw);
                break;
            default:
                DrawFallbackGear(canvas, c, r, lw);
                break;
        }
    }

    private static void DrawLockedSilhouette(CanvasItem canvas, Rect2 rect, float scale)
    {
        Vector2 c = rect.GetCenter();
        float r = MathF.Min(rect.Size.X, rect.Size.Y) * 0.32f;
        var darkRing = new Color(0.24f, 0.23f, 0.30f, 0.72f);
        canvas.DrawCircle(c, r, new Color(0.14f, 0.13f, 0.19f, 0.90f));
        canvas.DrawArc(c, r, 0f, Mathf.Tau, 16, darkRing, MathF.Max(1.2f, 1.5f * scale));

        int fontSize = Mathf.Max(10, Mathf.RoundToInt(rect.Size.Y * 0.44f));
        float textY = rect.Position.Y + (rect.Size.Y + fontSize * 0.70f) * 0.5f;
        canvas.DrawString(ArtAssets.LoadUiFont(), new Vector2(rect.Position.X, textY), "?",
            HorizontalAlignment.Center, rect.Size.X, fontSize, new Color(0.50f, 0.49f, 0.58f));
    }

     private static void DrawGirlClockworkKey(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var brass = UiStyle.BrassBright;
        var brassDark = UiStyle.Brass;
        var halo = new Color(0.98f, 0.84f, 0.48f, 0.16f);
        canvas.DrawCircle(c, r * 1.02f, halo);

             canvas.DrawArc(c + new Vector2(-r * 0.42f, -r * 0.32f), r * 0.36f, 0f, Mathf.Tau, 18, brass, lw * 1.4f);
        canvas.DrawArc(c + new Vector2(r * 0.42f, -r * 0.32f), r * 0.36f, 0f, Mathf.Tau, 18, brass, lw * 1.4f);
             canvas.DrawLine(c + new Vector2(-r * 0.22f, -r * 0.32f), c + new Vector2(r * 0.22f, -r * 0.32f), brassDark, lw * 1.5f);
        canvas.DrawLine(c + new Vector2(0f, -r * 0.30f), c + new Vector2(0f, r * 0.78f), brass, lw * 1.8f);
             canvas.DrawRect(new Rect2(c.X - r * 0.16f, c.Y + r * 0.50f, r * 0.32f, r * 0.28f), brassDark);
        canvas.DrawCircle(c + new Vector2(0f, -r * 0.30f), r * 0.14f, new Color(0.68f, 0.88f, 0.96f));
    }

     private static void DrawPocketWatch(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var bodyCenter = c + new Vector2(0f, r * 0.10f);
        float br = r * 0.80f;
             canvas.DrawArc(bodyCenter + new Vector2(0f, -br - r * 0.22f), r * 0.20f, 0f, Mathf.Tau, 14, UiStyle.BrassBright, lw * 1.1f);
        canvas.DrawRect(new Rect2(bodyCenter.X - r * 0.14f, bodyCenter.Y - br - r * 0.14f, r * 0.28f, r * 0.16f), UiStyle.Brass);
             canvas.DrawCircle(bodyCenter, br, UiStyle.Brass);
        canvas.DrawCircle(bodyCenter, br * 0.84f, new Color(0.95f, 0.91f, 0.80f));
        canvas.DrawArc(bodyCenter, br, 0f, Mathf.Tau, 24, UiStyle.BrassBright, lw * 1.1f);
             for (int i = 0; i < 4; i++)
        {
            float ang = i * Mathf.Pi * 0.5f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            canvas.DrawLine(bodyCenter + dir * (br * 0.62f), bodyCenter + dir * (br * 0.78f), new Color(0.24f, 0.18f, 0.14f), lw);
        }
             canvas.DrawLine(bodyCenter, bodyCenter + new Vector2(-br * 0.38f, -br * 0.26f), new Color(0.18f, 0.14f, 0.16f), lw * 1.3f);
        canvas.DrawLine(bodyCenter, bodyCenter + new Vector2(br * 0.44f, -br * 0.40f), new Color(0.72f, 0.22f, 0.18f), lw);
        canvas.DrawCircle(bodyCenter, lw * 1.1f, UiStyle.Brass);
    }

     private static void DrawJoySpark(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        canvas.DrawCircle(c, r * 1.05f, new Color(0.98f, 0.54f, 0.18f, 0.18f));
             for (int i = 0; i < 8; i++)
        {
            float ang = i * Mathf.Tau / 8f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            canvas.DrawLine(c + dir * (r * 0.55f), c + dir * (r * 0.92f), UiStyle.Brass, lw * 2.1f);
        }
        canvas.DrawCircle(c, r * 0.66f, BrassDarker());
        canvas.DrawArc(c, r * 0.66f, 0f, Mathf.Tau, 20, UiStyle.BrassBright, lw * 1.2f);
             var flameOuter = new[]
        {
            c + new Vector2(0f, -r * 0.52f),
            c + new Vector2(r * 0.36f, r * 0.12f),
            c + new Vector2(0f, r * 0.42f),
            c + new Vector2(-r * 0.36f, r * 0.12f),
        };
        canvas.DrawPolygon(flameOuter, new[] { new Color(0.98f, 0.50f, 0.16f) });
        canvas.DrawCircle(c + new Vector2(0f, r * 0.08f), r * 0.22f, new Color(1.0f, 0.92f, 0.56f));
    }

     private static void DrawMailBundle(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var backEnv = new Rect2(c.X - r * 0.78f, c.Y - r * 0.62f, r * 1.48f, r * 1.02f);
        var frontEnv = new Rect2(c.X - r * 0.70f, c.Y - r * 0.44f, r * 1.48f, r * 1.02f);
        canvas.DrawRect(backEnv, new Color(0.76f, 0.70f, 0.58f));
        canvas.DrawRect(backEnv, new Color(0.45f, 0.36f, 0.26f), filled: false, width: lw);

        canvas.DrawRect(frontEnv, new Color(0.93f, 0.87f, 0.75f));
        canvas.DrawRect(frontEnv, new Color(0.55f, 0.42f, 0.28f), filled: false, width: lw);

             var flapTip = new Vector2(frontEnv.GetCenter().X, frontEnv.Position.Y + frontEnv.Size.Y * 0.48f);
        canvas.DrawLine(frontEnv.Position, flapTip, new Color(0.60f, 0.46f, 0.30f), lw);
        canvas.DrawLine(new Vector2(frontEnv.End.X, frontEnv.Position.Y), flapTip, new Color(0.60f, 0.46f, 0.30f), lw);

             var twine = new Color(0.52f, 0.36f, 0.20f);
        canvas.DrawLine(new Vector2(frontEnv.GetCenter().X, frontEnv.Position.Y), new Vector2(frontEnv.GetCenter().X, frontEnv.End.Y), twine, lw * 1.2f);
        canvas.DrawLine(new Vector2(frontEnv.Position.X, frontEnv.GetCenter().Y), new Vector2(frontEnv.End.X, frontEnv.GetCenter().Y), twine, lw * 1.2f);
        canvas.DrawCircle(frontEnv.GetCenter(), r * 0.20f, new Color(0.80f, 0.20f, 0.22f));
    }

     private static void DrawWaxSeal(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var redDark = new Color(0.62f, 0.13f, 0.17f);
        var redMain = new Color(0.84f, 0.20f, 0.24f);
        var redHi = new Color(0.96f, 0.46f, 0.44f);
        canvas.DrawCircle(c, r * 0.96f, new Color(0.86f, 0.24f, 0.26f, 0.16f));

             canvas.DrawCircle(c + new Vector2(-r * 0.22f, -r * 0.10f), r * 0.62f, redDark);
        canvas.DrawCircle(c + new Vector2(r * 0.22f, r * 0.12f), r * 0.60f, redDark);
        canvas.DrawCircle(c + new Vector2(r * 0.10f, -r * 0.22f), r * 0.56f, redDark);
        canvas.DrawCircle(c, r * 0.72f, redMain);
        canvas.DrawArc(c, r * 0.50f, 0f, Mathf.Tau, 18, redHi, lw * 1.2f);
             canvas.DrawLine(c + new Vector2(-r * 0.22f, r * 0.16f), c + new Vector2(r * 0.24f, -r * 0.20f), UiStyle.BrassBright, lw * 1.2f);
        canvas.DrawCircle(c, r * 0.12f, UiStyle.BrassBright);
    }

     private static void DrawMusicBox(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var woodDark = new Color(0.36f, 0.22f, 0.14f);
        var woodLight = new Color(0.52f, 0.34f, 0.22f);
             var lid = new[]
        {
            c + new Vector2(-r * 0.76f, -r * 0.08f),
            c + new Vector2(-r * 0.56f, -r * 0.78f),
            c + new Vector2(r * 0.76f, -r * 0.78f),
            c + new Vector2(r * 0.56f, -r * 0.08f),
        };
        canvas.DrawPolygon(lid, new[] { woodLight });
             var box = new Rect2(c.X - r * 0.78f, c.Y - r * 0.08f, r * 1.56f, r * 0.78f);
        canvas.DrawRect(box, woodDark);
        canvas.DrawRect(box, UiStyle.Brass, filled: false, width: lw * 1.1f);
             var cyl = new Rect2(c.X - r * 0.52f, c.Y + r * 0.06f, r * 1.04f, r * 0.28f);
        canvas.DrawRect(cyl, UiStyle.BrassBright);
        canvas.DrawRect(cyl, woodDark, filled: false, width: lw * 0.9f);
             var notePos = c + new Vector2(r * 0.12f, -r * 0.36f);
        canvas.DrawCircle(notePos, r * 0.11f, new Color(0.68f, 0.90f, 0.98f));
        canvas.DrawLine(notePos + new Vector2(r * 0.09f, 0f), notePos + new Vector2(r * 0.09f, -r * 0.34f), new Color(0.68f, 0.90f, 0.98f), lw);
        canvas.DrawLine(notePos + new Vector2(r * 0.09f, -r * 0.34f), notePos + new Vector2(r * 0.32f, -r * 0.26f), new Color(0.68f, 0.90f, 0.98f), lw * 1.2f);
    }

     private static void DrawMusicBoxComb(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        canvas.DrawCircle(c, r * 0.98f, new Color(0.62f, 0.86f, 0.96f, 0.15f));
             var baseBar = new Rect2(c.X - r * 0.80f, c.Y + r * 0.32f, r * 1.60f, r * 0.32f);
        canvas.DrawRect(baseBar, UiStyle.Brass);
        canvas.DrawRect(baseBar, UiStyle.BrassBright, filled: false, width: lw);
             const int teeth = 7;
        float span = r * 1.36f;
        for (int i = 0; i < teeth; i++)
        {
            float t = (float)i / (teeth - 1);
            float tx = c.X - span * 0.5f + span * t;
            float topY = c.Y - r * (0.76f - t * 0.46f);
            canvas.DrawLine(new Vector2(tx, baseBar.Position.Y), new Vector2(tx, topY), UiStyle.BrassBright, lw * 1.3f);
            canvas.DrawCircle(new Vector2(tx, topY), lw * 0.9f, new Color(0.84f, 0.96f, 1.0f));
        }
    }

     private static void DrawBirthdayCake(CanvasItem canvas, Vector2 c, float r, float lw)
    {
             canvas.DrawRect(new Rect2(c.X - r * 0.84f, c.Y + r * 0.54f, r * 1.68f, r * 0.16f), new Color(0.76f, 0.78f, 0.84f));
             var cake = new Rect2(c.X - r * 0.66f, c.Y - r * 0.04f, r * 1.32f, r * 0.58f);
        canvas.DrawRect(cake, new Color(0.88f, 0.68f, 0.44f));
             canvas.DrawRect(new Rect2(cake.Position.X - r * 0.04f, cake.Position.Y - r * 0.10f, cake.Size.X + r * 0.08f, r * 0.24f), new Color(0.98f, 0.95f, 0.88f));
             for (int i = -1; i <= 1; i++)
            canvas.DrawCircle(new Vector2(c.X + i * r * 0.34f, cake.Position.Y - r * 0.06f), r * 0.09f, new Color(0.88f, 0.24f, 0.28f));
             canvas.DrawRect(new Rect2(c.X - r * 0.08f, c.Y - r * 0.48f, r * 0.16f, r * 0.36f), new Color(0.96f, 0.84f, 0.58f));
        canvas.DrawCircle(new Vector2(c.X, c.Y - r * 0.66f), r * 0.22f, new Color(1.0f, 0.78f, 0.32f, 0.35f));
        canvas.DrawCircle(new Vector2(c.X, c.Y - r * 0.64f), r * 0.11f, new Color(1.0f, 0.90f, 0.45f));
    }

     private static void DrawWaxCandle(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var flameCenter = c + new Vector2(0f, -r * 0.48f);
        canvas.DrawCircle(flameCenter, r * 0.56f, new Color(1.0f, 0.76f, 0.28f, 0.22f));
             var body = new Rect2(c.X - r * 0.28f, c.Y - r * 0.10f, r * 0.56f, r * 0.86f);
        canvas.DrawRect(body, new Color(0.95f, 0.88f, 0.70f));
        canvas.DrawRect(new Rect2(c.X - r * 0.32f, c.Y - r * 0.12f, r * 0.18f, r * 0.34f), new Color(0.98f, 0.93f, 0.80f));
        canvas.DrawRect(body, UiStyle.Brass, filled: false, width: lw * 0.9f);
             canvas.DrawLine(new Vector2(c.X, body.Position.Y), flameCenter + new Vector2(0f, r * 0.16f), new Color(0.24f, 0.18f, 0.14f), lw);
        var flame = new[]
        {
            flameCenter + new Vector2(0f, -r * 0.34f),
            flameCenter + new Vector2(r * 0.20f, r * 0.08f),
            flameCenter + new Vector2(0f, r * 0.24f),
            flameCenter + new Vector2(-r * 0.20f, r * 0.08f),
        };
        canvas.DrawPolygon(flame, new[] { new Color(0.98f, 0.58f, 0.18f) });
        canvas.DrawCircle(flameCenter + new Vector2(0f, r * 0.05f), r * 0.10f, new Color(1.0f, 0.96f, 0.68f));
    }

    private static void DrawFallbackGear(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        canvas.DrawArc(c, r * 0.62f, 0f, Mathf.Tau, 18, UiStyle.Brass, lw * 1.5f);
        canvas.DrawCircle(c, r * 0.22f, UiStyle.BrassBright);
    }

    private static Color BrassDarker() => new(0.36f, 0.27f, 0.14f, 1.0f);
}
