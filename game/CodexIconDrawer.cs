using System;
using System.Collections.Generic;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B-2 도감 아이콘 단일 렌더러(docs/PHASE3B2_TECH.md 6.3절).
/// 추후 res://assets/icons/{iconKey}.png 리소스가 추가되면 DrawTextureRect로 자동 교체되며,
/// 없을 때는 iconKey별 스팀펑크 벡터 아이콘을 CanvasItem으로 직접 그린다.
/// </summary>
public static class CodexIconDrawer
{
    private static readonly Dictionary<string, Texture2D?> TextureCache = new(StringComparer.Ordinal);

    public static void DrawIcon(CanvasItem canvas, Rect2 rect, string iconKey, bool locked, float scale)
    {
        if (rect.Size.X < 6f || rect.Size.Y < 6f) return;

        // 배경 프레임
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

        // 외부 도트 아이콘 PNG가 준비되면 코드 수정 없이 자동 교체
        if (!string.IsNullOrWhiteSpace(iconKey) && TryGetIconTexture(iconKey) is { } tex)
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

    private static Texture2D? TryGetIconTexture(string iconKey)
    {
        if (TextureCache.TryGetValue(iconKey, out var cached))
            return cached;

        string resPath = $"res://assets/icons/{iconKey}.png";
        Texture2D? loaded = ResourceLoader.Exists(resPath) ? ResourceLoader.Load<Texture2D>(resPath) : null;
        TextureCache[iconKey] = loaded;
        return loaded;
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

    // 1) 태엽 소녀의 등 태엽 (황동 나비 손잡이 태엽 키)
    private static void DrawGirlClockworkKey(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var brass = UiStyle.BrassBright;
        var brassDark = UiStyle.Brass;
        var halo = new Color(0.98f, 0.84f, 0.48f, 0.16f);
        canvas.DrawCircle(c, r * 1.02f, halo);

        // 좌우 태엽 손잡이 고리
        canvas.DrawArc(c + new Vector2(-r * 0.42f, -r * 0.32f), r * 0.36f, 0f, Mathf.Tau, 18, brass, lw * 1.4f);
        canvas.DrawArc(c + new Vector2(r * 0.42f, -r * 0.32f), r * 0.36f, 0f, Mathf.Tau, 18, brass, lw * 1.4f);
        // 중앙 연결 브리지 + 세로 축
        canvas.DrawLine(c + new Vector2(-r * 0.22f, -r * 0.32f), c + new Vector2(r * 0.22f, -r * 0.32f), brassDark, lw * 1.5f);
        canvas.DrawLine(c + new Vector2(0f, -r * 0.30f), c + new Vector2(0f, r * 0.78f), brass, lw * 1.8f);
        // 하단 열쇠 홈 + 중심 리벳
        canvas.DrawRect(new Rect2(c.X - r * 0.16f, c.Y + r * 0.50f, r * 0.32f, r * 0.28f), brassDark);
        canvas.DrawCircle(c + new Vector2(0f, -r * 0.30f), r * 0.14f, new Color(0.68f, 0.88f, 0.96f));
    }

    // 2) 베르너의 회중시계 (황동 케이스 + 크라운 + 다이얼 + 시침/분침)
    private static void DrawPocketWatch(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var bodyCenter = c + new Vector2(0f, r * 0.10f);
        float br = r * 0.80f;
        // 상단 고리와 크라운
        canvas.DrawArc(bodyCenter + new Vector2(0f, -br - r * 0.22f), r * 0.20f, 0f, Mathf.Tau, 14, UiStyle.BrassBright, lw * 1.1f);
        canvas.DrawRect(new Rect2(bodyCenter.X - r * 0.14f, bodyCenter.Y - br - r * 0.14f, r * 0.28f, r * 0.16f), UiStyle.Brass);
        // 외곽 & 다이얼
        canvas.DrawCircle(bodyCenter, br, UiStyle.Brass);
        canvas.DrawCircle(bodyCenter, br * 0.84f, new Color(0.95f, 0.91f, 0.80f));
        canvas.DrawArc(bodyCenter, br, 0f, Mathf.Tau, 24, UiStyle.BrassBright, lw * 1.1f);
        // 12·3·6·9 눈금
        for (int i = 0; i < 4; i++)
        {
            float ang = i * Mathf.Pi * 0.5f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            canvas.DrawLine(bodyCenter + dir * (br * 0.62f), bodyCenter + dir * (br * 0.78f), new Color(0.24f, 0.18f, 0.14f), lw);
        }
        // 시침·분침
        canvas.DrawLine(bodyCenter, bodyCenter + new Vector2(-br * 0.38f, -br * 0.26f), new Color(0.18f, 0.14f, 0.16f), lw * 1.3f);
        canvas.DrawLine(bodyCenter, bodyCenter + new Vector2(br * 0.44f, -br * 0.40f), new Color(0.72f, 0.22f, 0.18f), lw);
        canvas.DrawCircle(bodyCenter, lw * 1.1f, UiStyle.Brass);
    }

    // 3) 태엽 불꽃 (황동 톱니 + 주황-금빛 불꽃)
    private static void DrawJoySpark(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        canvas.DrawCircle(c, r * 1.05f, new Color(0.98f, 0.54f, 0.18f, 0.18f));
        // 톱니 이빨 8개
        for (int i = 0; i < 8; i++)
        {
            float ang = i * Mathf.Tau / 8f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            canvas.DrawLine(c + dir * (r * 0.55f), c + dir * (r * 0.92f), UiStyle.Brass, lw * 2.1f);
        }
        canvas.DrawCircle(c, r * 0.66f, BrassDarker());
        canvas.DrawArc(c, r * 0.66f, 0f, Mathf.Tau, 20, UiStyle.BrassBright, lw * 1.2f);
        // 내부 불꽃 코어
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

    // 4) 미배달 우편 꾸러미 (겹친 봉투 + 십자 끈 + 붉은 봉인)
    private static void DrawMailBundle(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var backEnv = new Rect2(c.X - r * 0.78f, c.Y - r * 0.62f, r * 1.48f, r * 1.02f);
        var frontEnv = new Rect2(c.X - r * 0.70f, c.Y - r * 0.44f, r * 1.48f, r * 1.02f);
        canvas.DrawRect(backEnv, new Color(0.76f, 0.70f, 0.58f));
        canvas.DrawRect(backEnv, new Color(0.45f, 0.36f, 0.26f), filled: false, width: lw);

        canvas.DrawRect(frontEnv, new Color(0.93f, 0.87f, 0.75f));
        canvas.DrawRect(frontEnv, new Color(0.55f, 0.42f, 0.28f), filled: false, width: lw);

        // 봉투 플랩 선
        var flapTip = new Vector2(frontEnv.GetCenter().X, frontEnv.Position.Y + frontEnv.Size.Y * 0.48f);
        canvas.DrawLine(frontEnv.Position, flapTip, new Color(0.60f, 0.46f, 0.30f), lw);
        canvas.DrawLine(new Vector2(frontEnv.End.X, frontEnv.Position.Y), flapTip, new Color(0.60f, 0.46f, 0.30f), lw);

        // 십자 묶음 끈 + 붉은 왁스 봉인
        var twine = new Color(0.52f, 0.36f, 0.20f);
        canvas.DrawLine(new Vector2(frontEnv.GetCenter().X, frontEnv.Position.Y), new Vector2(frontEnv.GetCenter().X, frontEnv.End.Y), twine, lw * 1.2f);
        canvas.DrawLine(new Vector2(frontEnv.Position.X, frontEnv.GetCenter().Y), new Vector2(frontEnv.End.X, frontEnv.GetCenter().Y), twine, lw * 1.2f);
        canvas.DrawCircle(frontEnv.GetCenter(), r * 0.20f, new Color(0.80f, 0.20f, 0.22f));
    }

    // 5) 봉인 왁스 조각 (붉은 왁스 메달리온)
    private static void DrawWaxSeal(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var redDark = new Color(0.62f, 0.13f, 0.17f);
        var redMain = new Color(0.84f, 0.20f, 0.24f);
        var redHi = new Color(0.96f, 0.46f, 0.44f);
        canvas.DrawCircle(c, r * 0.96f, new Color(0.86f, 0.24f, 0.26f, 0.16f));

        // 왁스 번짐 외곽(여러 원 조합)
        canvas.DrawCircle(c + new Vector2(-r * 0.22f, -r * 0.10f), r * 0.62f, redDark);
        canvas.DrawCircle(c + new Vector2(r * 0.22f, r * 0.12f), r * 0.60f, redDark);
        canvas.DrawCircle(c + new Vector2(r * 0.10f, -r * 0.22f), r * 0.56f, redDark);
        canvas.DrawCircle(c, r * 0.72f, redMain);
        canvas.DrawArc(c, r * 0.50f, 0f, Mathf.Tau, 18, redHi, lw * 1.2f);
        // 중앙 깃펜/별 문양
        canvas.DrawLine(c + new Vector2(-r * 0.22f, r * 0.16f), c + new Vector2(r * 0.24f, -r * 0.20f), UiStyle.BrassBright, lw * 1.2f);
        canvas.DrawCircle(c, r * 0.12f, UiStyle.BrassBright);
    }

    // 6) 미노의 작은 오르골 (호두나무 상자 + 열린 뚜껑 + 황동 실린더)
    private static void DrawMusicBox(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var woodDark = new Color(0.36f, 0.22f, 0.14f);
        var woodLight = new Color(0.52f, 0.34f, 0.22f);
        // 열린 뚜껑
        var lid = new[]
        {
            c + new Vector2(-r * 0.76f, -r * 0.08f),
            c + new Vector2(-r * 0.56f, -r * 0.78f),
            c + new Vector2(r * 0.76f, -r * 0.78f),
            c + new Vector2(r * 0.56f, -r * 0.08f),
        };
        canvas.DrawPolygon(lid, new[] { woodLight });
        // 하단 본체 상자
        var box = new Rect2(c.X - r * 0.78f, c.Y - r * 0.08f, r * 1.56f, r * 0.78f);
        canvas.DrawRect(box, woodDark);
        canvas.DrawRect(box, UiStyle.Brass, filled: false, width: lw * 1.1f);
        // 내부 황동 실린더
        var cyl = new Rect2(c.X - r * 0.52f, c.Y + r * 0.06f, r * 1.04f, r * 0.28f);
        canvas.DrawRect(cyl, UiStyle.BrassBright);
        canvas.DrawRect(cyl, woodDark, filled: false, width: lw * 0.9f);
        // 떠오르는 음표 장식
        var notePos = c + new Vector2(r * 0.12f, -r * 0.36f);
        canvas.DrawCircle(notePos, r * 0.11f, new Color(0.68f, 0.90f, 0.98f));
        canvas.DrawLine(notePos + new Vector2(r * 0.09f, 0f), notePos + new Vector2(r * 0.09f, -r * 0.34f), new Color(0.68f, 0.90f, 0.98f), lw);
        canvas.DrawLine(notePos + new Vector2(r * 0.09f, -r * 0.34f), notePos + new Vector2(r * 0.32f, -r * 0.26f), new Color(0.68f, 0.90f, 0.98f), lw * 1.2f);
    }

    // 7) 오르골 빗살 (황동 베이스 + 계단식 진동 핀)
    private static void DrawMusicBoxComb(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        canvas.DrawCircle(c, r * 0.98f, new Color(0.62f, 0.86f, 0.96f, 0.15f));
        // 하단 베이스 바
        var baseBar = new Rect2(c.X - r * 0.80f, c.Y + r * 0.32f, r * 1.60f, r * 0.32f);
        canvas.DrawRect(baseBar, UiStyle.Brass);
        canvas.DrawRect(baseBar, UiStyle.BrassBright, filled: false, width: lw);
        // 7개 계단식 빗살 핀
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

    // 8) 마르타의 생일 케이크 (접시 + 크림 케이크 + 작은 촛불)
    private static void DrawBirthdayCake(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        // 접시
        canvas.DrawRect(new Rect2(c.X - r * 0.84f, c.Y + r * 0.54f, r * 1.68f, r * 0.16f), new Color(0.76f, 0.78f, 0.84f));
        // 케이크 스펀지
        var cake = new Rect2(c.X - r * 0.66f, c.Y - r * 0.04f, r * 1.32f, r * 0.58f);
        canvas.DrawRect(cake, new Color(0.88f, 0.68f, 0.44f));
        // 상단 크림 아이싱
        canvas.DrawRect(new Rect2(cake.Position.X - r * 0.04f, cake.Position.Y - r * 0.10f, cake.Size.X + r * 0.08f, r * 0.24f), new Color(0.98f, 0.95f, 0.88f));
        // 붉은 딸기/장식 점 3개
        for (int i = -1; i <= 1; i++)
            canvas.DrawCircle(new Vector2(c.X + i * r * 0.34f, cake.Position.Y - r * 0.06f), r * 0.09f, new Color(0.88f, 0.24f, 0.28f));
        // 중앙 촛불 + 불꽃
        canvas.DrawRect(new Rect2(c.X - r * 0.08f, c.Y - r * 0.48f, r * 0.16f, r * 0.36f), new Color(0.96f, 0.84f, 0.58f));
        canvas.DrawCircle(new Vector2(c.X, c.Y - r * 0.66f), r * 0.22f, new Color(1.0f, 0.78f, 0.32f, 0.35f));
        canvas.DrawCircle(new Vector2(c.X, c.Y - r * 0.64f), r * 0.11f, new Color(1.0f, 0.90f, 0.45f));
    }

    // 9) 밀랍 초 조각 (녹아내린 밀랍 초 + 따뜻한 불꽃)
    private static void DrawWaxCandle(CanvasItem canvas, Vector2 c, float r, float lw)
    {
        var flameCenter = c + new Vector2(0f, -r * 0.48f);
        canvas.DrawCircle(flameCenter, r * 0.56f, new Color(1.0f, 0.76f, 0.28f, 0.22f));
        // 초 몸통 + 녹은 촛농
        var body = new Rect2(c.X - r * 0.28f, c.Y - r * 0.10f, r * 0.56f, r * 0.86f);
        canvas.DrawRect(body, new Color(0.95f, 0.88f, 0.70f));
        canvas.DrawRect(new Rect2(c.X - r * 0.32f, c.Y - r * 0.12f, r * 0.18f, r * 0.34f), new Color(0.98f, 0.93f, 0.80f));
        canvas.DrawRect(body, UiStyle.Brass, filled: false, width: lw * 0.9f);
        // 심지 + 2중 불꽃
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
