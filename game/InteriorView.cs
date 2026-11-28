using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 구역 상세 뷰 2D 차량 단면 렌더러 & Pan/Zoom/칸 선택 컨트롤러.
/// 하단 관리 푸터·버튼·안내 라벨·리셋 버튼은 Control 장면(game/ui/InteriorPanel.tscn, UI-09a)이,
/// 공방 감정 조율 장치는 Control 장면(game/ui/EmotionTunerCard.tscn, UI-09b)이 전담한다.
/// </summary>
public sealed partial class InteriorView
{
    private readonly List<(Rect2 Rect, ZoneType Zone)> _carHitboxes = new();
    private readonly List<(Rect2 Rect, ZoneType Zone)> _carHeaderHitboxes = new();
    private readonly List<(ZoneType Zone, int VisualIndex, ZoneState State)> _orderedCarsScratch = new();
    private Rect2 _lastContentRect;
    private Rect2 _viewportRect;

    private float _panX;
    private float _zoom = 1.0f;
    private bool _dragging;
    private Vector2 _lastDragPos;
    private float _dragDistance;

    public bool IsDragging => _dragging;
    public float Zoom => _zoom;
    public ZoneType SelectedZone => _selectedZone;
    public Rect2 ViewportRect => _viewportRect;

    private ZoneType _selectedZone = ZoneType.Workshop;

    private readonly record struct UpgradePreviewCacheKey(
        ZoneType Zone, int Level, int Cabins, int TotalCabins, int MaxUnlockedSection,
        int EngineLevel, double EngineCrewMult, double ZoneCrewMult);

    private readonly record struct AddCabinPreviewCacheKey(
        ZoneType Zone, int Level, int Cabins, int TotalCabins, int MaxUnlockedSection,
        int EngineLevel, double EngineCrewMult, double ZoneCrewMult, bool IsDocked);

    private UpgradePreviewCacheKey _upgradeCacheKey;
    private UpgradePreview? _cachedUpgradePreview;
    private AddCabinPreviewCacheKey _addCabinCacheKey;
    private AddCabinPreview? _cachedAddCabinPreview;

    public void ResetView()
    {
        _panX = 0f;
        _zoom = 1.0f;
    }

    public bool HandleInput(InputEvent e, Rect2 panelRect, TrainSimulation sim, double now, float scale)
    {
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed && _viewportRect.HasPoint(mb.Position))
            {
                ApplyZoom(_zoom * 1.12f, mb.Position.X);
                return true;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed && _viewportRect.HasPoint(mb.Position))
            {
                ApplyZoom(_zoom / 1.12f, mb.Position.X);
                return true;
            }
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    if (_viewportRect.HasPoint(mb.Position))
                    {
                        _dragging = true;
                        _lastDragPos = mb.Position;
                        _dragDistance = 0f;
                        return true;
                    }
                }
                else if (_dragging)
                {
                    _dragging = false;
                    if (_dragDistance < 6f * scale)
                    {
                        foreach (var hit in _carHitboxes)
                        {
                            if (hit.Rect.HasPoint(mb.Position))
                            {
                                _selectedZone = hit.Zone;
                                break;
                            }
                        }
                    }
                    return true;
                }
            }
        }
        else if (e is InputEventMouseMotion mm && _dragging)
        {
            if ((mm.ButtonMask & MouseButtonMask.Left) == 0)
            {
                _dragging = false;
                return false;
            }
            Vector2 delta = mm.Position - _lastDragPos;
            _lastDragPos = mm.Position;
            _dragDistance += delta.Length();
            _panX += delta.X;
            return true;
        }
        return false;
    }

    private void ApplyZoom(float newZoom, float cursorX)
    {
        float clamped = Mathf.Clamp(newZoom, 0.65f, 1.85f);
        float ratio = clamped / _zoom;
        float relX = cursorX - _viewportRect.GetCenter().X;
        _panX = relX - (relX - _panX) * ratio;
        _zoom = clamped;
    }

    public void UpdateViewportRect(Rect2 contentRect, float scale)
    {
        _lastContentRect = contentRect;
        float pad = 12f * scale;
        float footerH = 104f * scale;
        _viewportRect = new Rect2(
            contentRect.Position.X + pad,
            contentRect.Position.Y,
            contentRect.Size.X - pad * 2f,
            Mathf.Max(80f * scale, contentRect.Size.Y - footerH - pad));
    }

    public void Draw(CanvasItem canvas, Rect2 contentRect, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        UpdateViewportRect(contentRect, scale);
        var font = ThemeDB.FallbackFont;
        var brass = UiStyle.Brass;

        // 단면 뷰포트 배경
        canvas.DrawRect(_viewportRect, new Color(0.06f, 0.05f, 0.09f, 0.94f));
        canvas.DrawRect(_viewportRect, new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1f, scale));

        // Pan 범위 제한 및 각 칸 단면 그리기
        _orderedCarsScratch.Clear();
        foreach (var entry in sim.OrderedCars())
            _orderedCarsScratch.Add(entry);

        float carW = 248f * scale * _zoom;
        float carH = Mathf.Min(_viewportRect.Size.Y - 30f * scale, 136f * scale * _zoom);
        float gap = 12f * scale * _zoom;
        float totalW = _orderedCarsScratch.Count * carW + Math.Max(0, _orderedCarsScratch.Count - 1) * gap;
        float maxPan = Mathf.Max(0f, (totalW - _viewportRect.Size.X) * 0.5f + 40f * scale);
        _panX = Mathf.Clamp(_panX, -maxPan, maxPan);

        float startX = _viewportRect.GetCenter().X - totalW * 0.5f + _panX;
        float carY = _viewportRect.GetCenter().Y - carH * 0.5f + 6f * scale;

        _carHitboxes.Clear();
        _carHeaderHitboxes.Clear();
        for (int i = 0; i < _orderedCarsScratch.Count; i++)
        {
            var (zone, idx, zs) = _orderedCarsScratch[i];
            var rect = new Rect2(startX + i * (carW + gap), carY, carW, carH);
            if (rect.End.X < _viewportRect.Position.X || rect.Position.X > _viewportRect.End.X)
                continue;

            var visibleRect = rect.Intersection(_viewportRect);
            _carHitboxes.Add((visibleRect, zone));

            var headerRect = new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X, MathF.Min(24f * scale, rect.Size.Y)).Intersection(_viewportRect);
            if (headerRect.Size.X >= 24f * scale && headerRect.Size.Y >= 10f * scale)
                _carHeaderHitboxes.Add((headerRect, zone));

            bool selected = zone == _selectedZone;
            float buffLvl = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);
            DrawCarCutaway(canvas, rect, _viewportRect, zone, idx, zs, buffLvl, selected, sim, scale, _zoom, font, brass);
        }
    }

    private static void DrawCarCutaway(CanvasItem canvas, Rect2 rect, Rect2 clip, ZoneType zone, int idx, ZoneState zoneState,
        float buffLvl, bool selected, TrainSimulation sim, float scale, float zoom, Font font, Color brass)
    {
        var r = rect.Intersection(clip);
        if (r.Size.X < 10f || r.Size.Y < 10f) return;

        float zs = scale * zoom;
        var look = TrainSkin.Active[zone];
        Color wall = look.InteriorWall;
        Color lightTint = look.InteriorLightWithBuff(buffLvl);
        Color exteriorShell = look.Shell;

        var interiorTex = ArtAssets.LoadInteriorCar(zone);
        if (interiorTex is not null)
        {
            // 뷰포트 클리핑에 맞춰 소스 텍스처 영역도 비율 계산해 그린다(Pan/Zoom 시 뷰포트 밖으로 넘치지 않게).
            Vector2 texSize = interiorTex.GetSize();
            float u0 = (r.Position.X - rect.Position.X) / MathF.Max(1f, rect.Size.X);
            float v0 = (r.Position.Y - rect.Position.Y) / MathF.Max(1f, rect.Size.Y);
            float u1 = (r.End.X - rect.Position.X) / MathF.Max(1f, rect.Size.X);
            float v1 = (r.End.Y - rect.Position.Y) / MathF.Max(1f, rect.Size.Y);
            var srcRect = new Rect2(u0 * texSize.X, v0 * texSize.Y, (u1 - u0) * texSize.X, (v1 - v0) * texSize.Y);

            // 버프가 켜지면 은은하게 따뜻/밝은 발광 틴트를 얹는다.
            float glowBoost = 1f + MathF.Min(0.22f, buffLvl * 0.14f);
            Color tint = selected
                ? new Color(MathF.Min(1.15f, glowBoost + 0.06f), MathF.Min(1.12f, glowBoost + 0.04f), MathF.Min(1.06f, glowBoost), 1f)
                : new Color(glowBoost, glowBoost, glowBoost, 0.96f);
            canvas.DrawTextureRectRegion(interiorTex, r, srcRect, tint);

            // 상단 제목 가독성용 얇은 반투명 헤더 바
            float headerH = MathF.Min(24f * scale, r.Size.Y);
            canvas.DrawRect(new Rect2(r.Position.X, r.Position.Y, r.Size.X, headerH), new Color(0.06f, 0.05f, 0.10f, 0.72f));
        }
        else
        {
            canvas.DrawRect(r, wall);
            canvas.DrawRect(new Rect2(r.Position.X, r.Position.Y, r.Size.X, 7f * scale), exteriorShell);
            canvas.DrawRect(new Rect2(r.Position.X, r.End.Y - 7f * scale, r.Size.X, 7f * scale), exteriorShell);
            canvas.DrawRect(new Rect2(r.Position.X + 4f * scale, r.Position.Y + 8f * scale, Math.Max(0f, r.Size.X - 8f * scale), Math.Max(0f, r.Size.Y - 16f * scale)), lightTint);

            float floorY = rect.End.Y - 10f * scale;
            void DrawClippedRect(Rect2 item, Color col, bool filled = true, float width = -1f)
            {
                var clipped = item.Intersection(clip);
                if (clipped.Size.X >= 1f && clipped.Size.Y >= 1f)
                    canvas.DrawRect(clipped, col, filled, width);
            }

            switch (zone)
            {
                case ZoneType.Workshop:
                    DrawClippedRect(new Rect2(rect.Position.X + 12f * zs, floorY - 22f * zs, rect.Size.X * 0.36f, 22f * zs), new Color(0.36f, 0.24f, 0.16f));
                    var dome = new Vector2(rect.End.X - rect.Size.X * 0.26f, floorY - 26f * zs);
                    float domeR = 16f * zs;
                    if (dome.X - domeR >= clip.Position.X && dome.X + domeR <= clip.End.X)
                    {
                        canvas.DrawCircle(dome, domeR, new Color(0.45f, 0.88f, 0.92f, 0.28f));
                        canvas.DrawCircle(dome, 6f * zs, new Color(0.98f, 0.72f, 0.35f, 0.85f));
                        canvas.DrawArc(dome, domeR, 0, Mathf.Tau, 16, brass, Mathf.Max(1f, 1.5f * scale));
                    }
                    break;
                case ZoneType.Inn:
                    for (int k = 0; k < 2; k++)
                    {
                        float wx = rect.Position.X + 16f * zs + k * (rect.Size.X * 0.44f);
                        DrawClippedRect(new Rect2(wx, rect.Position.Y + 28f * zs, rect.Size.X * 0.32f, 26f * zs), new Color(0.28f, 0.22f, 0.36f, 0.85f));
                        DrawClippedRect(new Rect2(wx, floorY - 16f * zs, rect.Size.X * 0.32f, 16f * zs), new Color(0.62f, 0.28f, 0.22f));
                    }
                    break;
                case ZoneType.Fuel:
                    DrawClippedRect(new Rect2(rect.Position.X + 12f * zs, floorY - 28f * zs, rect.Size.X * 0.38f, 28f * zs), new Color(0.18f, 0.12f, 0.12f));
                    DrawClippedRect(new Rect2(rect.Position.X + 18f * zs, floorY - 18f * zs, rect.Size.X * 0.26f, 14f * zs), new Color(0.98f, 0.50f, 0.18f));
                    var tank = new Rect2(rect.End.X - rect.Size.X * 0.34f, rect.Position.Y + 28f * zs, rect.Size.X * 0.24f, Math.Max(12f * scale, floorY - (rect.Position.Y + 28f * zs)));
                    DrawClippedRect(tank, new Color(0.12f, 0.10f, 0.12f));
                    float fillH = tank.Size.Y * (float)sim.TankRatio;
                    DrawClippedRect(new Rect2(tank.Position.X, tank.End.Y - fillH, tank.Size.X, fillH), new Color(0.86f, 0.44f, 0.18f));
                    DrawClippedRect(tank, brass, filled: false, width: Mathf.Max(1f, scale));
                    break;
                case ZoneType.Engine:
                    DrawClippedRect(new Rect2(rect.Position.X + 14f * zs, floorY - 34f * zs, rect.Size.X * 0.52f, 34f * zs), new Color(0.26f, 0.24f, 0.28f));
                    var dial = new Vector2(rect.End.X - rect.Size.X * 0.22f, rect.Position.Y + 42f * zs);
                    float dialR = 12f * zs;
                    if (dial.X - dialR >= clip.Position.X && dial.X + dialR <= clip.End.X)
                    {
                        canvas.DrawCircle(dial, dialR, new Color(0.92f, 0.88f, 0.78f));
                        canvas.DrawArc(dial, dialR, 0, Mathf.Tau, 14, brass, Mathf.Max(1f, 1.5f * scale));
                        float ang = -Mathf.Pi * 0.75f + Mathf.Clamp((float)(sim.CurrentSpeedMultiplier - 1.0) * 0.7f, 0f, 1.5f) * Mathf.Pi;
                        canvas.DrawLine(dial, dial + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (9f * zs), new Color(0.85f, 0.22f, 0.18f), Mathf.Max(1.5f, 1.5f * scale));
                    }
                    break;
            }
        }

        Color border = selected ? new Color(1.0f, 0.86f, 0.45f) : new Color(brass.R, brass.G, brass.B, 0.55f);
        float bw = selected ? Mathf.Max(2f, 2.5f * scale) : Mathf.Max(1f, scale);
        // 뷰포트 경계에 잘린 단면에는 가짜 테두리를 그리지 않고, 원본 rect의 실제 변만 그린다(실기 피드백 A-1).
        const float edgeEps = 1.5f;
        if (MathF.Abs(r.Position.Y - rect.Position.Y) <= edgeEps)
            canvas.DrawLine(new Vector2(r.Position.X, r.Position.Y), new Vector2(r.End.X, r.Position.Y), border, bw);
        if (MathF.Abs(r.End.Y - rect.End.Y) <= edgeEps)
            canvas.DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.End.X, r.End.Y), border, bw);
        if (MathF.Abs(r.Position.X - rect.Position.X) <= edgeEps)
            canvas.DrawLine(new Vector2(r.Position.X, r.Position.Y), new Vector2(r.Position.X, r.End.Y), border, bw);
        if (MathF.Abs(r.End.X - rect.End.X) <= edgeEps)
            canvas.DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.End.X, r.End.Y), border, bw);

        if (r.Size.X >= 48f * scale)
        {
            float badgeSize = 16f * scale;
            bool showInfoBadge = r.Size.X >= 84f * scale;
            float titleMaxW = showInfoBadge ? r.Size.X - badgeSize - 18f * scale : r.Size.X - 16f * scale;

            string title = zone == ZoneType.Engine
                ? $"{look.Name}  Lv.{zoneState.Level}"
                : zoneState.VisualCarCount > 1
                    ? $"{look.Name} ({idx + 1}/{zoneState.VisualCarCount})  Lv.{zoneState.Level}·선실{zoneState.Cabins}"
                    : $"{look.Name}  Lv.{zoneState.Level} · 선실 {zoneState.Cabins}";
            canvas.DrawString(font, r.Position + new Vector2(8f * scale, 21f * scale), title,
                HorizontalAlignment.Left, MathF.Max(10f, titleMaxW), UiStyle.FontPx(10.8f, scale), Colors.White);

            if (showInfoBadge)
            {
                var infoBadge = new Rect2(r.End.X - badgeSize - 6f * scale, r.Position.Y + 9f * scale, badgeSize, 14f * scale);
                canvas.DrawRect(infoBadge, new Color(0.14f, 0.13f, 0.20f, 0.88f));
                canvas.DrawRect(infoBadge, new Color(brass.R, brass.G, brass.B, 0.72f), filled: false, width: Mathf.Max(1f, scale * 0.9f));
                canvas.DrawString(font, infoBadge.Position + new Vector2(1f * scale, 11f * scale), "?",
                    HorizontalAlignment.Center, infoBadge.Size.X - 2f * scale, UiStyle.FontPx(9f, scale, 7), UiStyle.BrassBright);
            }

            if (idx == 0)
            {
                int crewCount = 0;
                string? firstCrewName = null;
                var allCrew = sim.Crew;
                for (int c = 0; c < allCrew.Count; c++)
                {
                    if (allCrew[c].AssignedZone == zone)
                    {
                        firstCrewName ??= allCrew[c].Name;
                        crewCount++;
                    }
                }
                if (crewCount > 0 && r.Size.X >= 76f * scale)
                {
                    int bonusPct = Mathf.RoundToInt((float)((zoneState.CrewMultiplier - 1.0) * 100.0));
                    string crewNames = crewCount == 1 ? firstCrewName! : $"{firstCrewName} 외 {crewCount - 1}";
                    string crewTag = $"★ {crewNames} (+{bonusPct}%)";
                    float pillH = 18f * scale;
                    float pillW = Mathf.Min(r.Size.X - 14f * scale, 132f * scale);
                    var pillRect = new Rect2(r.Position.X + 7f * scale, r.Position.Y + 26f * scale, pillW, pillH);
                    canvas.DrawRect(pillRect, new Color(0.10f, 0.16f, 0.15f, 0.90f));
                    canvas.DrawRect(pillRect, new Color(0.56f, 0.88f, 0.68f, 0.85f), filled: false, width: Mathf.Max(1f, scale));
                    canvas.DrawString(font, pillRect.Position + new Vector2(4f * scale, 13.5f * scale), crewTag,
                        HorizontalAlignment.Left, pillRect.Size.X - 8f * scale, UiStyle.FontPx(8.8f, scale), new Color(0.76f, 0.96f, 0.82f));
                }
            }
        }
    }

    public UpgradePreview GetCachedUpgradePreview(TrainSimulation sim, ZoneType zone)
    {
        var zs = sim.ZoneOf(zone);
        var engine = sim.ZoneOf(ZoneType.Engine);
        var key = new UpgradePreviewCacheKey(zone, zs.Level, zs.Cabins, sim.TotalCabinCount, sim.MaxUnlockedSection, engine.Level, engine.CrewMultiplier, zs.CrewMultiplier);
        if (_cachedUpgradePreview is { } cached && key == _upgradeCacheKey)
        {
            bool canAffordNow = !cached.IsAtMaxLevel && sim.Coins + 1e-9 >= cached.CoinCost && sim.Gears + 1e-9 >= cached.GearCost;
            if (canAffordNow == cached.CanAfford) return cached;
        }
        var computed = sim.GetUpgradePreview(zone);
        _cachedUpgradePreview = computed;
        _upgradeCacheKey = key;
        return computed;
    }

    public AddCabinPreview GetCachedAddCabinPreview(TrainSimulation sim, ZoneType zone)
    {
        var zs = sim.ZoneOf(zone);
        var engine = sim.ZoneOf(ZoneType.Engine);
        bool isDocked = sim.IsDockedAtStation;
        var key = new AddCabinPreviewCacheKey(zone, zs.Level, zs.Cabins, sim.TotalCabinCount, sim.MaxUnlockedSection, engine.Level, engine.CrewMultiplier, zs.CrewMultiplier, isDocked);
        if (_cachedAddCabinPreview is { } cached && key == _addCabinCacheKey)
        {
            bool hasResNow = !cached.IsEngineFixed && !cached.IsAtMaxCabins && sim.Coins + 1e-9 >= cached.CoinCost && sim.Gears + 1e-9 >= cached.GearCost;
            bool canAffordNow = hasResNow && isDocked;
            if (canAffordNow == cached.CanAfford && hasResNow == cached.HasEnoughResources) return cached;
        }
        var computed = sim.GetAddCabinPreview(zone);
        _cachedAddCabinPreview = computed;
        _addCabinCacheKey = key;
        return computed;
    }
}
