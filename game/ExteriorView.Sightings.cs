using System;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 희귀 풍경 4종 렌더러(COMPANION_CONTENT_TECH.md 2.5절). 그림은 pixelfx 시트(game/assets/fx/)이고
/// 여기서는 편대 배치·이동 경로·불꽃 일정표만 정한다.
/// - 좌표는 railY + worldOriginX + refW에 고정해 일반 뷰 ↔ 확대 뷰 ↔ 중간 뷰 전환 때 튀지 않는다.
/// - 불꽃놀이는 도시 실루엣 뒤(DrawSkyBackdropSighting), 나머지는 실루엣 앞(DrawRareSighting)에 그린다.
/// - 진행률 t(0..1)에 엽서의 DurationSeconds를 곱해 실제 경과 초로 쓴다(표시 시간은 PostcardCatalog 그대로).
/// </summary>
public sealed partial class ExteriorView
{
    public Rect2 RareSightingBounds { get; private set; }

    private static float SightHash01(uint a, uint b, uint c = 0u)
    {
        uint h = a * 2654435761u ^ b * 2246822519u ^ c * 3266489917u ^ 0x5BD1E995u;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }

    private Color NearModulate(float a = 1f) => new(_nearTint.R, _nearTint.G, _nearTint.B, a);

    /// <summary>도시 실루엣 앞 희귀 풍경(비행선·철새·급행열차).</summary>
    private void DrawRareSighting(
        CanvasItem canvas,
        Rect2 viewport,
        float worldOriginX,
        float refW,
        float railY,
        float scale,
        PostcardDefinition? sighting,
        double progress)
    {
        if (sighting is null)
        {
            RareSightingBounds = new Rect2();
            return;
        }

        float t = (float)Math.Clamp(progress, 0.0, 1.0);
        float elapsed = t * (float)sighting.DurationSeconds;
        switch (sighting.Id)
        {
            case PostcardCatalog.AirshipFleetId:
                DrawAirshipFleet(canvas, worldOriginX, refW, railY, scale, t);
                break;
            case PostcardCatalog.SunsetBirdsId:
                DrawSunsetBirds(canvas, worldOriginX, refW, railY, scale, t);
                break;
            case PostcardCatalog.ExpressPassId:
                DrawExpressPass(canvas, worldOriginX, refW, railY, scale, t, elapsed);
                break;
            case PostcardCatalog.ClocktowerFireworksId:
                break; // 클릭 영역은 앞서 DrawSkyBackdropSighting이 정했다.
            default:
                // 그림이 없는 엽서 ID는 이전 풍경의 클릭 영역이 남아 빈 하늘 클릭으로 수집되지 않게 비운다.
                RareSightingBounds = new Rect2();
                break;
        }
    }

    /// <summary>도시 실루엣 뒤 희귀 풍경(시계탑 너머 불꽃놀이). SkyLayerRenderer의 afterFarRidge 시점에 그린다.</summary>
    private void DrawSkyBackdropSighting(
        CanvasItem canvas,
        float worldOriginX,
        float refW,
        float railY,
        float scale,
        PostcardDefinition? sighting,
        double progress)
    {
        if (sighting?.Id != PostcardCatalog.ClocktowerFireworksId) return;
        float elapsed = (float)Math.Clamp(progress, 0.0, 1.0) * (float)sighting.DurationSeconds;
        DrawClocktowerFireworks(canvas, worldOriginX, refW, railY, scale, elapsed);
    }

    // -------------------------------------------------------------------------
    // 1. 황동 비행선 3척 편대: 왼쪽에서 오른쪽으로 천천히 유영(선두 큰 배 + 호위 작은 배 2척, 각자 상하로 출렁임)
    // -------------------------------------------------------------------------
    private void DrawAirshipFleet(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        var lead = PixelFxSheet.Get("airship");
        var escort = PixelFxSheet.Get("airship_small");
        if (lead is null) { RareSightingBounds = new Rect2(); return; }
        float px = FxPx(scale);
        float w = MathF.Max(320f * scale, refW);
        float fleetW = 330f * px;
        float leadX = worldOriginX - fleetW * 0.30f + (w + fleetW * 1.30f) * t;

        // (선두 기준 가로·세로 어긋남[도트], 작은 배 여부, 출렁임 위상). 선두는 레일 위 84도트(일반 뷰 지붕 위 띠).
        ReadOnlySpan<(float dx, float dy, bool small, float phase)> ships =
            stackalloc (float, float, bool, float)[]
            {
                (-150f, -34f, true, 1.4f),
                (-176f, 30f, true, 2.8f),
                (0f, 0f, false, 0f),
            };

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (var s in ships)
        {
            var sheet = s.small && escort is not null ? escort : lead;
            float bob = MathF.Round(MathF.Sin(_animTime * 0.9f + s.phase) * 2.5f) * px;
            var pos = new Vector2(leadX + s.dx * px, railY - (84f - s.dy) * px + bob);
            // 호위함은 한 걸음 뒤 대기층이라 장면 색을 조금 더 받는다.
            sheet.Draw(canvas, sheet.FrameAt(_animTime + s.phase), pos, px, s.small ? NearModulate(0.96f) : Colors.White);
            float left = pos.X - sheet.Pivot.X * px, top = pos.Y - sheet.Pivot.Y * px;
            minX = MathF.Min(minX, left);
            minY = MathF.Min(minY, top);
            maxX = MathF.Max(maxX, left + sheet.FrameW * px);
            maxY = MathF.Max(maxY, top + sheet.FrameH * px);
        }
        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    // -------------------------------------------------------------------------
    // 2. 노을빛 철새 떼: 15마리 V자 편대가 오른쪽에서 왼쪽으로(날갯짓 위상과 고도가 조금씩 다름)
    // -------------------------------------------------------------------------
    private void DrawSunsetBirds(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t)
    {
        var bird = PixelFxSheet.Get("sunset_bird");
        if (bird is null) { RareSightingBounds = new Rect2(); return; }
        float px = FxPx(scale);
        float w = MathF.Max(320f * scale, refW);
        float flockW = 240f * px;
        float leadX = worldOriginX + w + flockW * 0.2f - (w + flockW * 1.4f) * t;
        float baseY = railY - 76f * px;

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < 15; i++)
        {
            int rank = (i + 1) / 2;
            int side = (i % 2 == 0) ? 1 : -1;
            float jitterX = (SightHash01(31u, (uint)i, 1u) - 0.5f) * 6f;
            float bx = leadX + (rank * 26f + (i == 0 ? 0f : jitterX)) * px;
            float drift = MathF.Round(MathF.Sin(_animTime * 1.1f + i * 0.9f) * 2f);
            float by = baseY + ((i == 0 ? 0f : side * rank * 5f) + drift) * px;
            float phase = SightHash01(31u, (uint)i, 2u) * bird.Duration;
            var pos = new Vector2(bx, by);
            bird.Draw(canvas, bird.FrameAt(_animTime + phase), pos, px, NearModulate());
            minX = MathF.Min(minX, bx - bird.Pivot.X * px);
            minY = MathF.Min(minY, by - bird.Pivot.Y * px);
            maxX = MathF.Max(maxX, bx + (bird.FrameW - bird.Pivot.X) * px);
            maxY = MathF.Max(maxY, by + (bird.FrameH - bird.Pivot.Y) * px);
        }
        RareSightingBounds = new Rect2(minX, minY, MathF.Max(1f, maxX - minX), MathF.Max(1f, maxY - minY));
    }

    // -------------------------------------------------------------------------
    // 3. 시계탑 너머 불꽃놀이: 20초 13발 일정표를 엽서 표시 시간 동안 반복(회차마다 색·위치·좌우가 바뀜).
    //    확대 뷰에서는 낮은 무리(레일 위 82~92도트)와 높은 무리(190~250도트)로 하늘을 채우고,
    //    하늘이 좁은 일반 뷰에서는 FitSkyAlt로 모두 지붕선 위 띠에 모아 터뜨린다.
    // -------------------------------------------------------------------------
    private static readonly string[] FireworkShellSheets = { "firework_magenta", "firework_cyan", "firework_rose" };
    private static readonly string[] FireworkPrewarmSheets = { "firework_magenta", "firework_cyan", "firework_rose", "firework_palm" };
    private const float PalmBurstArt = 192f; // pixelfx explosions/firework-rocket.js의 HIGH

    private void DrawClocktowerFireworks(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float elapsed)
    {
        const float cycleDur = 20.0f;
        float px = FxPx(scale);
        float w = MathF.Max(320f * scale, refW);
        int cycleIdx = (int)(elapsed / cycleDur);
        float curSec = elapsed % cycleDur;
        float cycleShift = ((cycleIdx % 3) - 1) * 0.05f;

        // (시작 초, 가로 위치 비율, 터지는 고도[도트], 셸 색 번호 또는 -1=황금 야자수)
        ReadOnlySpan<(float t0, float xFrac, float altArt, int shell)> shots =
            stackalloc (float, float, float, int)[]
            {
                (0.2f,  0.18f,  86f, 0),
                (1.6f,  0.74f, 236f, 1),
                (2.9f,  0.46f,  84f, -1),
                (4.4f,  0.88f,  90f, 2),
                (5.6f,  0.30f, 218f, 1),
                (7.0f,  0.62f,  82f, 0),
                (8.5f,  0.08f,  92f, 1),
                (9.6f,  0.12f, 200f, -1),
                (11.0f, 0.36f,  88f, 2),
                (12.6f, 0.80f, 190f, 2),
                (14.0f, 0.70f,  84f, -1),
                (15.2f, 0.52f, 250f, 0),
                (15.7f, 0.24f,  90f, 1),
            };

        // 셸 시트를 첫 발이 아니라 풍경 시작 직후 프레임마다 한 장씩 올려, 불꽃이 터지는 순간에 PNG 디코드 끊김이 없게 한다.
        PixelFxSheet.Prewarm(FireworkPrewarmSheets);
        for (int i = 0; i < shots.Length; i++)
        {
            var s = shots[i];
            float age = curSec - s.t0;
            if (age < 0f) continue;
            float x = worldOriginX + w * Math.Clamp(s.xFrac + cycleShift, 0.06f, 0.94f);
            bool flip = ((cycleIdx + i) & 1) == 1;
            // 일반 뷰에서는 13발 모두 창 위 끝 6~26도트 아래(지붕선 바로 위)에서 터져 꽃이 지붕 위 하늘을 채운다.
            float alt = FitSkyAlt(s.altArt, 82f, 250f, -26f, -6f);
            if (s.shell < 0)
            {
                var palm = PixelFxSheet.Get("firework_palm");
                if (palm is null) continue;
                // 야자수 시트의 기준점은 발사 지점(바닥)이고 기준점 위 PalmBurstArt에서 터진다.
                // 발사 지점을 '터질 고도 - PalmBurstArt'에 두면 상승 꼬리는 도시 실루엣·고가선 뒤에 가려진다.
                palm.Draw(canvas, palm.FrameAt(age), new Vector2(x, railY - (alt - PalmBurstArt) * px), px, Colors.White, flip);
                continue;
            }
            var sheet = PixelFxSheet.Get(FireworkShellSheets[(s.shell + cycleIdx) % FireworkShellSheets.Length]);
            sheet?.Draw(canvas, sheet.FrameAt(age), new Vector2(x, railY - alt * px), px, Colors.White, flip);
        }

        // 클릭 영역: 가장 낮게 터지는 꽃 중심 아래 10도트 ~ 가장 높은 꽃 위 80도트(FitSkyAlt로 창 높이에 맞춘 고도 기준).
        float lowAlt = FitSkyAlt(82f, 82f, 250f, -26f, -6f) - 10f;
        float highAlt = FitSkyAlt(250f, 82f, 250f, -26f, -6f) + 80f;
        RareSightingBounds = new Rect2(worldOriginX + w * 0.04f, railY - highAlt * px, w * 0.92f, (highAlt - lowAlt) * px);
    }

    // -------------------------------------------------------------------------
    // 4. 반대편 급행열차 교차: 표시 시간을 2구간으로 나눠 기관차 + 객차 5량 편성이 오른쪽에서 왼쪽으로 2회 통과
    // -------------------------------------------------------------------------
    private void DrawExpressPass(CanvasItem canvas, float worldOriginX, float refW, float railY, float scale, float t, float elapsed)
    {
        var loco = PixelFxSheet.Get("express_loco");
        var coach = PixelFxSheet.Get("express_coach");
        if (loco is null || coach is null) { RareSightingBounds = new Rect2(); return; }
        const int carCount = 5;
        float px = FxPx(scale);
        float w = MathF.Max(320f * scale, refW);
        // 기관차 기준점 = 앞코 아래(레일), 객차 기준점 = 왼쪽 아래(레일).
        // 첫 객차는 기준점 +95도트(운전실 뒤 연결판), 객차끼리는 62도트 간격(express-coach.js 차체 외곽선 폭).
        const float locoBodyArt = 95f;
        const float coachArt = 62f;
        float trainW = (locoBodyArt + carCount * coachArt) * px;
        float lead = loco.Pivot.X * px;
        float passT = (t * 2f) % 1f;
        float x = worldOriginX + w + lead - (w + trainW + lead * 2f) * passT;
        var tint = NearModulate();

        // 객차를 먼저(뒤에서 앞으로) 그리고 기관차를 마지막에 얹어 증기가 객차 위로 흐르게 한다.
        for (int car = carCount - 1; car >= 0; car--)
        {
            float cx = x + (locoBodyArt + car * coachArt) * px;
            coach.Draw(canvas, coach.FrameAt(elapsed + car * 0.13f), new Vector2(cx, railY), px, tint);
        }
        loco.Draw(canvas, loco.FrameAt(elapsed), new Vector2(x, railY), px, tint);

        float h = MathF.Max(loco.Pivot.Y, coach.Pivot.Y) * px;
        RareSightingBounds = new Rect2(x, railY - h, trainW, h);
    }
}
