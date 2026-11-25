using System;
using System.Collections.Generic;
using System.Linq;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 2 구역 상세 뷰 렌더러 & 입력 컨트롤러(docs/PHASE2_TECH.md 5절).
/// 확장(Expanded) 상태에서 보유한 모든 칸을 인형의 집 단면으로 나란히 보여 주고,
/// 드래그 Pan / 마우스 휠 Zoom / 칸 선택 / 시설 업그레이드·칸 증설·역 연료 구매를 처리한다.
/// </summary>
public sealed class InteriorView
{
    private readonly List<(Rect2 Rect, ZoneType Zone, int IndexInZone)> _carHitboxes = new();
    private readonly List<(Rect2 Rect, ZoneType Zone, int IndexInZone)> _carHeaderHitboxes = new();
    private readonly List<(ZoneType Zone, int IndexInZone, TrainCar Car)> _orderedCarsScratch = new();
    private readonly System.Text.StringBuilder _tooltipSb = new(256);
    private Rect2 _lastContentRect;
    private Rect2 _viewportRect;
    private Rect2 _footerZoneHeaderRect;
    private Rect2 _upgradeBtnRect;
    private Rect2 _addCarBtnRect;
    private Rect2 _buyFuelBtnRect;
    private Rect2 _resetViewBtnRect;

    private float _panX;
    private float _zoom = 1.0f;
    private bool _dragging;
    private Vector2 _lastDragPos;
    private float _dragDistance;

    public bool IsDragging => _dragging;

    /// <summary>Phase 3C: 공방 칸 선택 시 감정 조율 장치 카드를 단면 뷰포트 위에 겹쳐 그린다.</summary>
    public ZoneType SelectedZone => _selectedZone;
    public Rect2 ViewportRect => _viewportRect;

    private ZoneType _selectedZone = ZoneType.Workshop;
    private int _selectedIndex;
    private string? _feedbackText;
    private double _feedbackUntil;

    // L-6: 패널 열림 동안 매 프레임 GetUpgradePreview/GetAddCarPreview 재할당 방지용 캐시
    private readonly record struct UpgradePreviewCacheKey(
        ZoneType Zone,
        int CarIndex,
        int CarLevel,
        int CarCount,
        int TotalCars,
        int MaxUnlockedSection,
        int EngineLevel,
        double EngineCrewMult,
        double CarCrewMult,
        int ZoneLevelSum,
        double ZoneCrewSum);

    private readonly record struct AddCarPreviewCacheKey(
        ZoneType Zone,
        int CarCount,
        int TotalCars,
        int MaxZoneLevel,
        int MaxUnlockedSection,
        int EngineLevel,
        double EngineCrewMult,
        int ZoneLevelSum,
        double ZoneCrewSum);

    private UpgradePreviewCacheKey _upgradeCacheKey;
    private UpgradePreview? _cachedUpgradePreview;
    private AddCarPreviewCacheKey _addCarCacheKey;
    private AddCarPreview? _cachedAddCarPreview;

    private static readonly string[] ZoneTitles = { "연료실", "기관실", "여관/객차", "공방" };
    private static readonly Color[] ZoneAccents =
    {
        new(0.85f, 0.45f, 0.20f), new(0.85f, 0.70f, 0.30f), new(0.55f, 0.75f, 0.85f), new(0.70f, 0.55f, 0.85f),
    };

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
                    if (_upgradeBtnRect.HasPoint(mb.Position))
                    {
                        EnsureValidSelection(sim);
                        if (sim.TryUpgrade(_selectedZone, _selectedIndex))
                            ShowFeedback($"{ZoneTitles[(int)_selectedZone]} {_selectedIndex + 1}칸 Lv.{sim.CarsOf(_selectedZone)[_selectedIndex].Level} 업그레이드!", now);
                        else
                            ShowFeedback("금화·톱니가 부족하거나 구간 최대 레벨입니다.", now);
                        return true;
                    }
                    if (_addCarBtnRect.HasPoint(mb.Position))
                    {
                        if (sim.TryAddCar(_selectedZone))
                        {
                            _selectedIndex = sim.CarsOf(_selectedZone).Count - 1;
                            ShowFeedback($"{ZoneTitles[(int)_selectedZone]} 새 칸 증설 완료! (총 {sim.TotalCarCount}칸)", now);
                        }
                        else
                        {
                            ShowFeedback(_selectedZone == ZoneType.Engine
                                ? "기관실은 1칸 고정입니다."
                                : $"증설 조건(Lv.{EconomyRules.CarUnlockLevel}+, 칸 상한, 자원)을 확인하세요.", now);
                        }
                        return true;
                    }
                    if (_buyFuelBtnRect.HasPoint(mb.Position))
                    {
                        double bought = sim.TryBuyFuel(20.0);
                        ShowFeedback(bought > 0.01
                            ? $"연료 {bought:0.0} 구매 완료 (단가 {sim.CurrentFuelBuyPrice:0.0}G)"
                            : "정류장 정차 중이고 탱크 여유·금화가 있어야 구매할 수 있습니다.", now);
                        return true;
                    }
                    if (_resetViewBtnRect.HasPoint(mb.Position))
                    {
                        _panX = 0f;
                        _zoom = 1.0f;
                        return true;
                    }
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
                    // 짧은 클릭은 칸 선택으로 처리
                    if (_dragDistance < 6f * scale)
                    {
                        foreach (var hit in _carHitboxes)
                        {
                            if (hit.Rect.HasPoint(mb.Position))
                            {
                                _selectedZone = hit.Zone;
                                _selectedIndex = hit.IndexInZone;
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

    public void Draw(CanvasItem canvas, Rect2 contentRect, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        EnsureValidSelection(sim);
        _lastContentRect = contentRect;
        var font = ThemeDB.FallbackFont;
        var brass = UiStyle.Brass;
        float pad = 12f * scale;
        float footerH = 104f * scale; // M6: 82dp → 96dp, 피드백 2차 글자 +2pt: 96dp → 104dp

        _viewportRect = new Rect2(
            contentRect.Position.X + pad,
            contentRect.Position.Y,
            contentRect.Size.X - pad * 2f,
            Mathf.Max(80f * scale, contentRect.Size.Y - footerH - pad));

        // 단면 뷰포트 배경
        canvas.DrawRect(_viewportRect, new Color(0.06f, 0.05f, 0.09f, 0.94f));
        canvas.DrawRect(_viewportRect, new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1f, scale));

        // Pan 범위 제한 및 각 칸 단면 그리기
        _orderedCarsScratch.Clear();
        foreach (var entry in sim.OrderedCars())
            _orderedCarsScratch.Add(entry);

        float carW = 190f * scale * _zoom;
        float carH = Mathf.Min(_viewportRect.Size.Y - 34f * scale, 148f * scale * _zoom);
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
            var (zone, idx, car) = _orderedCarsScratch[i];
            var rect = new Rect2(startX + i * (carW + gap), carY, carW, carH);
            if (rect.End.X < _viewportRect.Position.X || rect.Position.X > _viewportRect.End.X)
                continue;

            var visibleRect = rect.Intersection(_viewportRect);
            _carHitboxes.Add((visibleRect, zone, idx));

            // 4.3절: 각 칸 단면 상단 제목 영역(높이 24dp)만 구역 설명 호버 트리거로 등록(하단 본체는 Pan·선택 전용)
            var headerRect = new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X, MathF.Min(24f * scale, rect.Size.Y)).Intersection(_viewportRect);
            if (headerRect.Size.X >= 24f * scale && headerRect.Size.Y >= 10f * scale)
                _carHeaderHitboxes.Add((headerRect, zone, idx));

            bool selected = zone == _selectedZone && idx == _selectedIndex;
            float buffLvl = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);
            DrawCarCutaway(canvas, rect, _viewportRect, zone, idx, car, buffLvl, selected, sim, scale, _zoom, font, brass);
        }

        // Pan/Zoom 안내 + 리셋 버튼
        canvas.DrawString(font, _viewportRect.Position + new Vector2(8f * scale, 16f * scale),
            $"드래그: 이동  |  휠: 확대/축소 ({_zoom:0.00}×)  |  칸 클릭: 선택  |  제목 [?] 호버: 구역 설명",
            HorizontalAlignment.Left, _viewportRect.Size.X - 94f * scale, UiStyle.FontPx(9.5f, scale), new Color(0.74f, 0.72f, 0.80f));

        _resetViewBtnRect = new Rect2(_viewportRect.End.X - 70f * scale, _viewportRect.Position.Y + 4f * scale, 64f * scale, 20f * scale);
        canvas.DrawRect(_resetViewBtnRect, new Color(0.20f, 0.18f, 0.26f, 0.92f));
        canvas.DrawRect(_resetViewBtnRect, brass, filled: false, width: Mathf.Max(1f, scale));
        canvas.DrawString(font, _resetViewBtnRect.Position + new Vector2(4f * scale, 14.5f * scale), "뷰 리셋",
            HorizontalAlignment.Center, _resetViewBtnRect.Size.X - 8f * scale, UiStyle.FontPx(9.5f, scale), Colors.White);

        // 하단 관리 액션 바 (96dp 영역)
        var footer = new Rect2(contentRect.Position.X + pad, _viewportRect.End.Y + 6f * scale, contentRect.Size.X - pad * 2f, footerH - 6f * scale);
        DrawManagementFooter(canvas, footer, sim, buffs, now, scale, font, brass);
    }

    private static void DrawCarCutaway(CanvasItem canvas, Rect2 rect, Rect2 clip, ZoneType zone, int idx, TrainCar car,
        float buffLvl, bool selected, TrainSimulation sim, float scale, float zoom, Font font, Color brass)
    {
        var r = rect.Intersection(clip);
        if (r.Size.X < 10f || r.Size.Y < 10f) return;

        float zs = scale * zoom;
        (Color wall, Color lightTint, Color exteriorShell) = zone switch
        {
            ZoneType.Workshop => (new Color(0.10f, 0.22f, 0.24f, 0.96f), new Color(0.35f, 0.90f, 0.88f, 0.20f + buffLvl * 0.15f), new Color(0.20f, 0.45f, 0.45f)),
            ZoneType.Inn => (new Color(0.24f, 0.15f, 0.12f, 0.96f), new Color(0.98f, 0.76f, 0.36f, 0.20f + buffLvl * 0.15f), new Color(0.52f, 0.29f, 0.21f)),
            ZoneType.Fuel => (new Color(0.22f, 0.11f, 0.10f, 0.96f), new Color(0.98f, 0.42f, 0.18f, 0.22f + buffLvl * 0.18f), new Color(0.38f, 0.22f, 0.18f)),
            _ => (new Color(0.15f, 0.14f, 0.18f, 0.96f), new Color(0.88f, 0.62f, 0.30f, 0.20f + buffLvl * 0.15f), new Color(0.25f, 0.27f, 0.33f)),
        };

        // 외벽 단면 두께(인형의 집 프레임)
        canvas.DrawRect(r, wall);
        canvas.DrawRect(new Rect2(r.Position.X, r.Position.Y, r.Size.X, 7f * scale), exteriorShell);
        canvas.DrawRect(new Rect2(r.Position.X, r.End.Y - 7f * scale, r.Size.X, 7f * scale), exteriorShell);

        // 실내 조명 글로우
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

        // 테두리 (선택된 칸은 밝은 황동 강조)
        Color border = selected ? new Color(1.0f, 0.86f, 0.45f) : new Color(brass.R, brass.G, brass.B, 0.55f);
        canvas.DrawRect(r, border, filled: false, width: selected ? Mathf.Max(2f, 2.5f * scale) : Mathf.Max(1f, scale));

        // 칸 제목 + 레벨 + [?] 정보 배지 + 배치 승무원 표시
        if (r.Size.X >= 48f * scale)
        {
            float badgeSize = 16f * scale;
            bool showInfoBadge = r.Size.X >= 84f * scale;
            float titleMaxW = showInfoBadge ? r.Size.X - badgeSize - 18f * scale : r.Size.X - 16f * scale;

            string title = $"{ZoneTitles[(int)zone]} #{idx + 1}  Lv.{car.Level}";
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

            int crewCount = 0;
            string? firstCrewName = null;
            var allCrew = sim.Crew;
            for (int c = 0; c < allCrew.Count; c++)
            {
                var cm = allCrew[c];
                if (cm.AssignedZone == zone && cm.AssignedCarIndex == idx)
                {
                    firstCrewName ??= cm.Name;
                    crewCount++;
                }
            }

            if (crewCount > 0 && r.Size.X >= 76f * scale)
            {
                int bonusPct = Mathf.RoundToInt((float)((car.CrewMultiplier - 1.0) * 100.0));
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

    private void DrawManagementFooter(CanvasItem canvas, Rect2 footer, TrainSimulation sim, BuffSet buffs, double now, float scale, Font font, Color brass)
    {
        canvas.DrawRect(footer, new Color(0.11f, 0.10f, 0.16f, 0.94f));
        canvas.DrawRect(footer, new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1f, scale));

        var car = sim.CarsOf(_selectedZone)[_selectedIndex];
        int maxLv = EconomyRules.MaxLevel(_selectedZone, sim.MaxUnlockedSection);
        double buff = buffs[EconomyRules.ToKeyGroup(_selectedZone)].Multiplier(now);

        string stat = _selectedZone switch
        {
            ZoneType.Fuel => $"연료 생산 {sim.FuelProductionPerMin(buff):0.00}/분 (탱크 {sim.FuelTank:0}/{sim.TankCapacity:0})",
            ZoneType.Engine => $"주행 속도 ×{sim.SpeedMultiplier(buff):0.00} (소비 {sim.FuelBurnPerMin(buff):0.00}/분, 하중 ×{sim.LoadMultiplier:0.0})",
            ZoneType.Inn => $"이 칸 좌석 {EconomyRules.BaseSeats * EconomyRules.FacilityMultiplier(ZoneType.Inn, car.Level) * car.CrewMultiplier:0.0}석 (구간 버프 ×{buff:0.00})",
            _ => $"톱니 생산 {sim.GearProductionPerMin(buff):0.00}/분 (창고 {sim.Gears:0}/{sim.GearStorageCapacity:0})",
        };

        string? crewNamesJoined = FormatAssignedCrewNames(sim.Crew, _selectedZone, _selectedIndex);
        string crewSuffix = crewNamesJoined is not null
            ? $"  |  승무원: {crewNamesJoined} (×{car.CrewMultiplier:0.00})"
            : "";

        string headerPrefix = $"{ZoneTitles[(int)_selectedZone]} #{_selectedIndex + 1}  Lv.{car.Level}/{maxLv} [?]";
        canvas.DrawString(font, footer.Position + new Vector2(10f * scale, 21f * scale),
            $"{headerPrefix}   —   {stat}{crewSuffix}",
            HorizontalAlignment.Left, footer.Size.X - 20f * scale, UiStyle.FontPx(10.5f, scale), ZoneAccents[(int)_selectedZone].Lightened(0.3f));

        // 4.3절: 푸터 좌측 선택 구역 헤더 호버 트리거
        float headerHoverW = MathF.Min(footer.Size.X - 20f * scale, 220f * scale);
        _footerZoneHeaderRect = new Rect2(footer.Position.X + 8f * scale, footer.Position.Y + 4f * scale, headerHoverW, 24f * scale);

        // 5.1절 & M6: 액션 버튼 3개 (높이 46dp, 2줄 레이아웃)
        float btnY = footer.Position.Y + 32f * scale;
        float btnH = MathF.Min(46f * scale, MathF.Max(34f * scale, footer.Size.Y - 36f * scale));
        float btnGap = 8f * scale;
        float btnW = (footer.Size.X - 20f * scale - btnGap * 2f) / 3f;

        // 1) 업그레이드 버튼 (기본치 buff = 1.0 기준, L-6 캐시 재사용)
        _upgradeBtnRect = new Rect2(footer.Position.X + 10f * scale, btnY, btnW, btnH);
        var upPreview = GetCachedUpgradePreview(sim, _selectedZone, _selectedIndex);
        string upLine1;
        string upLine2;
        Color upSubCol;
        if (upPreview.IsAtMaxLevel)
        {
            upLine1 = $"구간 최대 레벨 (Lv.{upPreview.MaxLevel}/{upPreview.MaxLevel})";
            upLine2 = "다음 감정 해금 시 상한 확장";
            upSubCol = UiStyle.TextMuted;
        }
        else
        {
            string star = upPreview.IsMilestoneLevel ? " ★" : "";
            string cost = upPreview.GearCost > 0
                ? $"{upPreview.CoinCost:0}G, {upPreview.GearCost:0}톱니"
                : $"{upPreview.CoinCost:0}G";
            upLine1 = $"업그레이드 Lv.{upPreview.CurrentLevel}→{upPreview.NextLevel}{star} ({cost})";
            upLine2 = upPreview.IsMilestoneLevel
                ? $"{MetricFormatter.FormatCompactChange(upPreview.Primary)} · ★×{EconomyRules.MilestoneMultiplier:0.#}"
                : MetricFormatter.FormatCompactChange(upPreview.Primary);
            upSubCol = upPreview.CanAfford
                ? (upPreview.IsMilestoneLevel ? UiStyle.BrassBright : UiStyle.SuccessMint)
                : UiStyle.TextSecondary;
        }
        DrawTwoLineActionButton(canvas, _upgradeBtnRect, upLine1, upLine2, upPreview.CanAfford, upSubCol, brass, font, scale);

        // 2) 칸 증설 버튼 (기본치 buff = 1.0 기준, L-6 캐시 재사용)
        _addCarBtnRect = new Rect2(_upgradeBtnRect.End.X + btnGap, btnY, btnW, btnH);
        var addPreview = GetCachedAddCarPreview(sim, _selectedZone);
        string addLine1;
        string addLine2;
        Color addSubCol;
        if (addPreview.IsEngineFixed)
        {
            addLine1 = "기관실 1칸 고정";
            addLine2 = "레벨업으로 속도와 증기압 강화";
            addSubCol = UiStyle.TextMuted;
        }
        else if (addPreview.IsAtMaxCars)
        {
            addLine1 = $"칸 상한 ({addPreview.MaxCars}칸)";
            addLine2 = "다음 감정 해금 시 증설 상한 확장";
            addSubCol = UiStyle.TextMuted;
        }
        else if (!addPreview.IsLevelUnlocked)
        {
            addLine1 = $"칸 증설 (Lv.{EconomyRules.CarUnlockLevel} 해금)";
            string loadDeltaText = TryFindSecondary(addPreview.SecondaryEffects, MetricId.LoadMultiplier, out var loadSec)
                ? $" · 하중 +{loadSec.Delta:0.0}"
                : "";
            addLine2 = $"예상 {MetricFormatter.FormatExpectedDeltaOnly(addPreview.Primary)}{loadDeltaText}";
            addSubCol = UiStyle.TextMuted;
        }
        else
        {
            addLine1 = $"칸 증설 {addPreview.CurrentCarCount}→{addPreview.NextCarCount}칸 ({addPreview.CoinCost:0}G, {addPreview.GearCost:0}톱니)";
            string loadText = TryFindSecondary(addPreview.SecondaryEffects, MetricId.LoadMultiplier, out var loadSec)
                ? $" · 하중 ×{loadSec.Before:0.0}→×{loadSec.After:0.0}"
                : "";
            addLine2 = $"{MetricFormatter.FormatCompactChange(addPreview.Primary)}{loadText}";
            addSubCol = addPreview.CanAfford ? UiStyle.SuccessMint : UiStyle.TextSecondary;
        }
        DrawTwoLineActionButton(canvas, _addCarBtnRect, addLine1, addLine2, addPreview.CanAfford, addSubCol, brass, font, scale);

        // 3) 역 연료 구매 버튼 (2줄 레이아웃 통일)
        _buyFuelBtnRect = new Rect2(_addCarBtnRect.End.X + btnGap, btnY, btnW, btnH);
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        bool canBuyFuel = atStation && sim.FuelTank < sim.TankCapacity - 0.1 && sim.Coins >= sim.CurrentFuelBuyPrice;
        string fuelLine1 = atStation
            ? $"연료 +20 구매 ({sim.CurrentFuelBuyPrice * 20:0}G)"
            : "연료 구매 (역 정차 시)";
        string fuelLine2 = $"단가 {sim.CurrentFuelBuyPrice:0.0}G/연료 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0}";
        DrawTwoLineActionButton(canvas, _buyFuelBtnRect, fuelLine1, fuelLine2, canBuyFuel,
            canBuyFuel ? UiStyle.SuccessMint : UiStyle.TextMuted, brass, font, scale);

        if (_feedbackText != null && now <= _feedbackUntil)
        {
            canvas.DrawString(font, footer.Position + new Vector2(10f * scale, -6f * scale), _feedbackText,
                HorizontalAlignment.Left, footer.Size.X - 20f * scale, UiStyle.FontPx(10f, scale), new Color(1.0f, 0.90f, 0.55f));
        }
    }

    private static void DrawTwoLineActionButton(
        CanvasItem canvas,
        Rect2 r,
        string line1,
        string line2,
        bool enabled,
        Color line2Color,
        Color brass,
        Font font,
        float scale)
    {
        Color bg = enabled ? new Color(0.28f, 0.22f, 0.14f, 0.96f) : new Color(0.14f, 0.13f, 0.18f, 0.78f);
        Color border = enabled ? brass : new Color(0.35f, 0.34f, 0.42f, 0.6f);
        Color fg1 = enabled ? new Color(0.98f, 0.94f, 0.84f) : new Color(0.60f, 0.59f, 0.66f);

        canvas.DrawRect(r, bg);
        canvas.DrawRect(r, border, filled: false, width: Mathf.Max(1f, 1.4f * scale));

        float padX = 6f * scale;
        float textW = MathF.Max(10f, r.Size.X - padX * 2f);
        int f1 = UiStyle.FontPx(9.8f, scale, 8);
        int f2 = UiStyle.FontPx(8.6f, scale, 7);

        float y1 = r.Position.Y + r.Size.Y * 0.40f;
        float y2 = r.Position.Y + r.Size.Y * 0.80f;

        canvas.DrawString(font, new Vector2(r.Position.X + padX, y1), line1,
            HorizontalAlignment.Center, textW, f1, fg1);
        canvas.DrawString(font, new Vector2(r.Position.X + padX, y2), line2,
            HorizontalAlignment.Center, textW, f2, line2Color);
    }

    /// <summary>
    /// 4.3절 + 5.1절 + L8: 구역 헤더([?]) 및 업그레이드·칸 증설·연료 구매 버튼 호버 툴팁을 반환한다.
    /// </summary>
    public bool TryGetHoverTooltip(
        Vector2 localMouse,
        TrainSimulation sim,
        BuffSet buffs,
        UiGlossary glossary,
        double now,
        out TooltipContent content)
    {
        content = default;
        if (_dragging || !_lastContentRect.HasPoint(localMouse))
            return false;

        EnsureValidSelection(sim);

        // 1) 업그레이드 버튼 호버 (기본치 기준 Primary + SecondaryEffects, 버프 > 1.01이면 Primary 한정 병기 — L8)
        if (_upgradeBtnRect.Size.X > 1f && _upgradeBtnRect.HasPoint(localMouse))
        {
            var basePrev = GetCachedUpgradePreview(sim, _selectedZone, _selectedIndex);
            double zoneBuff = buffs[EconomyRules.ToKeyGroup(_selectedZone)].Multiplier(now);

            _tooltipSb.Clear();
            if (basePrev.IsAtMaxLevel)
            {
                _tooltipSb.Append($"현재 구간의 최대 레벨(Lv.{basePrev.MaxLevel})에 도달했습니다. 감정을 해금해 다음 구간을 열면 레벨 상한이 확장됩니다.");
                content = new TooltipContent(
                    $"up_{_selectedZone}_{_selectedIndex}_max",
                    $"{ZoneTitles[(int)_selectedZone]} #{_selectedIndex + 1} 업그레이드",
                    "상한 도달",
                    _tooltipSb.ToString());
                return true;
            }

            _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.Primary));
            for (int i = 0; i < basePrev.SecondaryEffects.Count; i++)
            {
                _tooltipSb.Append('\n');
                _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.SecondaryEffects[i]));
            }
            string body = _tooltipSb.ToString();

            string costMeta = basePrev.GearCost > 0
                ? $"비용: 금화 {basePrev.CoinCost:0}G, 톱니 {basePrev.GearCost:0}  |  기본치(승무원 포함) 기준"
                : $"비용: 금화 {basePrev.CoinCost:0}G  |  기본치(승무원 포함) 기준";
            if (basePrev.IsMilestoneLevel)
                costMeta += $"  |  ★ 5레벨 마일스톤(×{EconomyRules.MilestoneMultiplier:0.#})";

            string? liveLine = null;
            if (zoneBuff > 1.01)
            {
                // L8: 버프 반영 표시는 Primary 지표에만 한정해 SecondaryEffects와 혼동을 방지
                var buffedPrev = sim.GetUpgradePreview(_selectedZone, _selectedIndex, zoneBuff);
                liveLine = $"현재 버프(×{zoneBuff:0.00}) 반영 시(주 지표): {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.Before)} → {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.After)}";
            }

            content = new TooltipContent(
                $"up_{_selectedZone}_{_selectedIndex}_{basePrev.CurrentLevel}",
                $"{ZoneTitles[(int)_selectedZone]} Lv.{basePrev.CurrentLevel} → Lv.{basePrev.NextLevel}",
                basePrev.IsMilestoneLevel ? "★ 마일스톤" : "시설 업그레이드",
                body,
                costMeta,
                liveLine);
            return true;
        }

        // 2) 칸 증설 버튼 호버 (기본치 기준 Primary + 하중·소비·탱크·창고, 버프 > 1.01이면 Primary 한정 병기 — L8)
        if (_addCarBtnRect.Size.X > 1f && _addCarBtnRect.HasPoint(localMouse))
        {
            var basePrev = GetCachedAddCarPreview(sim, _selectedZone);
            if (basePrev.IsEngineFixed)
            {
                content = new TooltipContent(
                    "add_engine_fixed",
                    "기관실 칸 증설 불가",
                    "1칸 고정",
                    "기관실은 열차 선두 1칸으로 고정되어 있으며 칸 증설 대신 레벨업과 승무원 배치로 속도를 높입니다.");
                return true;
            }

            _tooltipSb.Clear();
            _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.Primary));
            for (int i = 0; i < basePrev.SecondaryEffects.Count; i++)
            {
                _tooltipSb.Append('\n');
                _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.SecondaryEffects[i]));
            }
            string body = _tooltipSb.ToString();

            string meta = basePrev.IsAtMaxCars
                ? $"현재 구간 칸 상한({basePrev.MaxCars}칸)에 도달했습니다."
                : !basePrev.IsLevelUnlocked
                    ? $"해금 조건: 같은 구역 칸 하나 이상 Lv.{EconomyRules.CarUnlockLevel} 도달  |  예상 비용 {basePrev.CoinCost:0}G, {basePrev.GearCost:0}톱니"
                    : $"비용: 금화 {basePrev.CoinCost:0}G, 톱니 {basePrev.GearCost:0}  |  새 Lv.1 칸 추가 기준";

            string? liveLine = null;
            double zoneBuff = buffs[EconomyRules.ToKeyGroup(_selectedZone)].Multiplier(now);
            if (!basePrev.IsAtMaxCars && zoneBuff > 1.01)
            {
                // L8: 버프 반영 표시는 주 지표(Primary)에만 한정
                var buffedPrev = sim.GetAddCarPreview(_selectedZone, zoneBuff, engineBuff: 1.0);
                liveLine = $"현재 버프(×{zoneBuff:0.00}) 반영 시(주 지표): {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.Before)} → {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.After)}";
            }

            content = new TooltipContent(
                $"add_{_selectedZone}_{basePrev.CurrentCarCount}_{basePrev.IsLevelUnlocked}",
                $"{ZoneTitles[(int)_selectedZone]} 칸 증설 ({basePrev.CurrentCarCount} → {basePrev.NextCarCount}칸)",
                basePrev.IsLevelUnlocked ? "칸 증설" : $"Lv.{EconomyRules.CarUnlockLevel} 해금",
                body,
                meta,
                liveLine);
            return true;
        }

        // 3) 역 연료 구매 버튼 호버
        if (_buyFuelBtnRect.Size.X > 1f && _buyFuelBtnRect.HasPoint(localMouse))
        {
            string live = $"현재 역 단가 {sim.CurrentFuelBuyPrice:0.0}G/연료 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0} (여유 {Math.Max(0, sim.TankCapacity - sim.FuelTank):0})";
            content = glossary.GetTooltip("res_fuel", live, "연료 (석탄)");
            return true;
        }

        // 4) 푸터 선택 구역 헤더 호버
        if (_footerZoneHeaderRect.Size.X > 1f && _footerZoneHeaderRect.HasPoint(localMouse))
        {
            content = BuildZoneGlossaryTooltip(_selectedZone, sim, buffs, glossary, now);
            return true;
        }

        // 5) 각 칸 단면 제목/[?] 영역 호버 (하단 본체는 Pan/클릭 전용이므로 제외)
        for (int i = 0; i < _carHeaderHitboxes.Count; i++)
        {
            var hit = _carHeaderHitboxes[i];
            if (hit.Rect.HasPoint(localMouse))
            {
                content = BuildZoneGlossaryTooltip(hit.Zone, sim, buffs, glossary, now);
                return true;
            }
        }

        return false;
    }

    private static TooltipContent BuildZoneGlossaryTooltip(ZoneType zone, TrainSimulation sim, BuffSet buffs, UiGlossary glossary, double now)
    {
        double buff = buffs[EconomyRules.ToKeyGroup(zone)].Multiplier(now);
        string key = zone switch
        {
            ZoneType.Fuel => "zone_fuel",
            ZoneType.Engine => "zone_engine",
            ZoneType.Inn => "zone_inn",
            _ => "zone_workshop",
        };
        string live = zone switch
        {
            ZoneType.Fuel => $"현재 구역 생산 {sim.FuelProductionPerMin(buff):0.00}/분 (버프 ×{buff:0.00}) · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0}",
            ZoneType.Engine => $"현재 속도 ×{sim.SpeedMultiplier(buff):0.00} (버프 ×{buff:0.00}) · 소비 {sim.FuelBurnPerMin(buff):0.00}/분 · 하중 ×{sim.LoadMultiplier:0.0}",
            ZoneType.Inn => $"보유 {sim.CarsOf(ZoneType.Inn).Count}칸 · 현재 버프 ×{buff:0.00} · 역 정차 시 운임 정산",
            _ => $"현재 톱니 생산 {sim.GearProductionPerMin(buff):0.00}/분 (버프 ×{buff:0.00}) · 창고 {sim.Gears:0}/{sim.GearStorageCapacity:0}",
        };
        return glossary.GetTooltip(key, live, ZoneTitles[(int)zone]);
    }

    private static bool TryFindSecondary(IReadOnlyList<MetricDelta> list, MetricId id, out MetricDelta found)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Id == id)
            {
                found = list[i];
                return true;
            }
        }
        found = default;
        return false;
    }

    private void EnsureValidSelection(TrainSimulation sim)
    {
        var list = sim.CarsOf(_selectedZone);
        if (_selectedIndex < 0 || _selectedIndex >= list.Count)
            _selectedIndex = 0;
    }

    private static string? FormatAssignedCrewNames(IReadOnlyList<CrewMember> crew, ZoneType zone, int carIndex)
    {
        string? first = null;
        System.Text.StringBuilder? sb = null;
        for (int i = 0; i < crew.Count; i++)
        {
            var cm = crew[i];
            if (cm.AssignedZone != zone || cm.AssignedCarIndex != carIndex) continue;
            if (first is null)
            {
                first = cm.Name;
            }
            else
            {
                if (sb is null)
                {
                    sb = new System.Text.StringBuilder(first);
                }
                sb.Append(", ").Append(cm.Name);
            }
        }
        return sb is not null ? sb.ToString() : first;
    }

    private UpgradePreview GetCachedUpgradePreview(TrainSimulation sim, ZoneType zone, int carIndex)
    {
        var zoneCars = sim.CarsOf(zone);
        var car = zoneCars[carIndex];
        var engineCar = sim.CarsOf(ZoneType.Engine)[0];
        int levelSum = 0;
        double crewSum = 0.0;
        for (int i = 0; i < zoneCars.Count; i++)
        {
            levelSum += zoneCars[i].Level;
            crewSum += zoneCars[i].CrewMultiplier;
        }

        var key = new UpgradePreviewCacheKey(
            zone,
            carIndex,
            car.Level,
            zoneCars.Count,
            sim.TotalCarCount,
            sim.MaxUnlockedSection,
            engineCar.Level,
            engineCar.CrewMultiplier,
            car.CrewMultiplier,
            levelSum,
            crewSum);

        if (_cachedUpgradePreview is { } cached && key == _upgradeCacheKey)
        {
            bool canAffordNow = !cached.IsAtMaxLevel
                && sim.Coins >= cached.CoinCost
                && sim.Gears >= cached.GearCost;
            if (canAffordNow == cached.CanAfford)
                return cached;
        }

        var computed = sim.GetUpgradePreview(zone, carIndex);
        _cachedUpgradePreview = computed;
        _upgradeCacheKey = key;
        return computed;
    }

    private AddCarPreview GetCachedAddCarPreview(TrainSimulation sim, ZoneType zone)
    {
        var zoneCars = sim.CarsOf(zone);
        var engineCar = sim.CarsOf(ZoneType.Engine)[0];
        int maxZoneLv = 0;
        int levelSum = 0;
        double crewSum = 0.0;
        for (int i = 0; i < zoneCars.Count; i++)
        {
            int lv = zoneCars[i].Level;
            if (lv > maxZoneLv) maxZoneLv = lv;
            levelSum += lv;
            crewSum += zoneCars[i].CrewMultiplier;
        }

        var key = new AddCarPreviewCacheKey(
            zone,
            zoneCars.Count,
            sim.TotalCarCount,
            maxZoneLv,
            sim.MaxUnlockedSection,
            engineCar.Level,
            engineCar.CrewMultiplier,
            levelSum,
            crewSum);

        if (_cachedAddCarPreview is { } cached && key == _addCarCacheKey)
        {
            bool canAffordNow = !cached.IsEngineFixed
                && !cached.IsAtMaxCars
                && cached.IsLevelUnlocked
                && sim.Coins >= cached.CoinCost
                && sim.Gears >= cached.GearCost;
            if (canAffordNow == cached.CanAfford)
                return cached;
        }

        var computed = sim.GetAddCarPreview(zone);
        _cachedAddCarPreview = computed;
        _addCarCacheKey = key;
        return computed;
    }

    private void ShowFeedback(string text, double now)
    {
        _feedbackText = text;
        _feedbackUntil = now + 3.0;
    }
}

