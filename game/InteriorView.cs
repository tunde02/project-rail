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
public sealed partial class InteriorView
{
    private readonly List<(Rect2 Rect, ZoneType Zone)> _carHitboxes = new();
    private readonly List<(Rect2 Rect, ZoneType Zone)> _carHeaderHitboxes = new();
    private readonly List<(ZoneType Zone, int VisualIndex, ZoneState State)> _orderedCarsScratch = new();
    private readonly System.Text.StringBuilder _tooltipSb = new(256);
    private Rect2 _lastContentRect;
    private Rect2 _viewportRect;
    private Rect2 _footerZoneHeaderRect;
    private Rect2 _upgradeBtnRect;
    private Rect2 _addCabinBtnRect;
    private Rect2 _buyFuelBtnRect;
    private Rect2 _sellGearBtnRect;
    private Rect2 _resetViewBtnRect;

    private float _panX;
    private float _zoom = 1.0f;
    private bool _dragging;
    private Vector2 _lastDragPos;
    private float _dragDistance;

    public bool IsDragging => _dragging;

    /// <summary>Phase 3C: 공방 선택 시 감정 조율 장치 카드를 단면 뷰포트 위에 겹쳐 그린다.</summary>
    public ZoneType SelectedZone => _selectedZone;
    public Rect2 ViewportRect => _viewportRect;

    private ZoneType _selectedZone = ZoneType.Workshop;
    private string? _feedbackText;
    private double _feedbackUntil;

    // L-6: 패널 열림 동안 매 프레임 GetUpgradePreview/GetAddCabinPreview 재할당 방지용 캐시(구역 단위, PHASE3E_TECH 5.3절)
    private readonly record struct UpgradePreviewCacheKey(
        ZoneType Zone,
        int Level,
        int Cabins,
        int TotalCabins,
        int MaxUnlockedSection,
        int EngineLevel,
        double EngineCrewMult,
        double ZoneCrewMult);

    private readonly record struct AddCabinPreviewCacheKey(
        ZoneType Zone,
        int Level,
        int Cabins,
        int TotalCabins,
        int MaxUnlockedSection,
        int EngineLevel,
        double EngineCrewMult,
        double ZoneCrewMult,
        bool IsDocked);

    private UpgradePreviewCacheKey _upgradeCacheKey;
    private UpgradePreview? _cachedUpgradePreview;
    private AddCabinPreviewCacheKey _addCabinCacheKey;
    private AddCabinPreview? _cachedAddCabinPreview;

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
                        if (sim.TryUpgrade(_selectedZone))
                            ShowFeedback($"{TrainSkin.Active[_selectedZone].Name} 효율 Lv.{sim.ZoneOf(_selectedZone).Level} 업그레이드!", now);
                        else
                            ShowFeedback("금화가 부족하거나 구간 최대 레벨입니다.", now);
                        return true;
                    }
                    if (_addCabinBtnRect.Size.X > 1f && _addCabinBtnRect.HasPoint(mb.Position))
                    {
                        var zs = sim.ZoneOf(_selectedZone);
                        if (sim.IsDockedAtStation)
                        {
                            int prevVisual = zs.VisualCarCount;
                            if (sim.TryAddCabin(_selectedZone))
                            {
                                string carNote = zs.VisualCarCount > prevVisual ? $" (열차 칸 +1 → 총 {sim.TotalVisualCarCount}칸!)" : "";
                                ShowFeedback($"{TrainSkin.Active[_selectedZone].Name} 선실 {zs.Cabins}개로 증설 완료!{carNote}", now);
                            }
                            else if (sim.IsCabinQueued(_selectedZone) && sim.CancelCabinQueue(_selectedZone))
                            {
                                // 교차 검토 #1: 정차 중 자원 부족으로 남은 예약은 클릭으로 취소 가능
                                ShowFeedback($"{TrainSkin.Active[_selectedZone].Name} 선실 증설 예약을 취소했습니다.", now);
                            }
                            else
                            {
                                ShowFeedback("금화·톱니가 부족하거나 구간 최대 선실 수입니다.", now);
                            }
                        }
                        else if (sim.ToggleCabinQueue(_selectedZone))
                        {
                            ShowFeedback(sim.IsCabinQueued(_selectedZone)
                                ? $"{TrainSkin.Active[_selectedZone].Name} 선실 증설 예약됨 — 다음 역 도착 시 자동 증설!"
                                : $"{TrainSkin.Active[_selectedZone].Name} 선실 증설 예약을 취소했습니다.", now);
                        }
                        else
                        {
                            ShowFeedback("현재 구간의 최대 선실 수에 도달했습니다.", now);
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
                    if (_sellGearBtnRect.Size.X > 1f && _sellGearBtnRect.HasPoint(mb.Position))
                    {
                        if (!sim.IsDockedAtStation || sim.Gears < 1.0)
                        {
                            ShowFeedback("정류장 정차 중이고 톱니 1개 이상 보유 시 판매할 수 있습니다.", now);
                            return true;
                        }
                        double reqAmount = mb.CtrlPressed ? sim.Gears : (mb.ShiftPressed ? 5.0 : 1.0);
                        var (sold, earned) = sim.TrySellGears(reqAmount);
                        ShowFeedback(sold > 0.01
                            ? $"톱니 {sold:0.0}개 판매 완료 (+{earned:0}G, 단가 {sim.CurrentGearSellPrice:0.0}G)"
                            : "정류장 정차 중이고 보유 톱니가 있어야 판매할 수 있습니다.", now);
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
                    // 짧은 클릭은 구역 선택으로 처리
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

    public void Draw(CanvasItem canvas, Rect2 contentRect, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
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
            var (zone, idx, zs) = _orderedCarsScratch[i];
            var rect = new Rect2(startX + i * (carW + gap), carY, carW, carH);
            if (rect.End.X < _viewportRect.Position.X || rect.Position.X > _viewportRect.End.X)
                continue;

            var visibleRect = rect.Intersection(_viewportRect);
            _carHitboxes.Add((visibleRect, zone));

            // 4.3절: 각 칸 단면 상단 제목 영역(높이 24dp)만 구역 설명 호버 트리거로 등록(하단 본체는 Pan·선택 전용)
            var headerRect = new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X, MathF.Min(24f * scale, rect.Size.Y)).Intersection(_viewportRect);
            if (headerRect.Size.X >= 24f * scale && headerRect.Size.Y >= 10f * scale)
                _carHeaderHitboxes.Add((headerRect, zone));

            bool selected = zone == _selectedZone;
            float buffLvl = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);
            DrawCarCutaway(canvas, rect, _viewportRect, zone, idx, zs, buffLvl, selected, sim, scale, _zoom, font, brass);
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
                    var cm = allCrew[c];
                    if (cm.AssignedZone == zone)
                    {
                        firstCrewName ??= cm.Name;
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

    private void DrawManagementFooter(CanvasItem canvas, Rect2 footer, TrainSimulation sim, BuffSet buffs, double now, float scale, Font font, Color brass)
    {
        canvas.DrawRect(footer, new Color(0.11f, 0.10f, 0.16f, 0.94f));
        canvas.DrawRect(footer, new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1f, scale));

        var zs = sim.ZoneOf(_selectedZone);
        int maxLv = EconomyRules.MaxLevel(_selectedZone, sim.MaxUnlockedSection);
        int maxCabins = EconomyRules.MaxCabins(_selectedZone, sim.MaxUnlockedSection);
        double buff = buffs[EconomyRules.ToKeyGroup(_selectedZone)].Multiplier(now);

        string stat = _selectedZone switch
        {
            ZoneType.Fuel => $"연료 생산 {sim.FuelProductionPerMin(buff):0.00}/분 (탱크 {sim.FuelTank:0}/{sim.TankCapacity:0})",
            ZoneType.Engine => $"주행 속도 ×{sim.SpeedMultiplier(buff):0.00} (소비 {sim.FuelBurnPerMin(buff):0.00}/분, 하중 ×{sim.LoadMultiplier:0.00})",
            ZoneType.Inn => $"총 좌석 {EconomyRules.BaseSeats * zs.OutputFactor:0.0}석 (구간 버프 ×{buff:0.00})",
            _ => $"톱니 생산 {sim.GearProductionPerMin(buff):0.00}/분 (창고 {sim.Gears:0}/{sim.GearStorageCapacity:0})",
        };

        string? crewNamesJoined = FormatAssignedCrewNames(sim.Crew, _selectedZone);
        string crewSuffix = crewNamesJoined is not null
            ? $"  |  승무원: {crewNamesJoined} (×{zs.CrewMultiplier:0.00})"
            : "";

        var selectedLook = TrainSkin.Active[_selectedZone];
        string cabinPart = _selectedZone == ZoneType.Engine ? "" : $" · 선실 {zs.Cabins}/{maxCabins}";
        string headerPrefix = $"{selectedLook.Name}  Lv.{zs.Level}/{maxLv}{cabinPart} [?]";
        canvas.DrawString(font, footer.Position + new Vector2(10f * scale, 21f * scale),
            $"{headerPrefix}   —   {stat}{crewSuffix}",
            HorizontalAlignment.Left, footer.Size.X - 20f * scale, UiStyle.FontPx(10.5f, scale), selectedLook.Accent.Lightened(0.3f));

        // 4.3절: 푸터 좌측 선택 구역 헤더 호버 트리거
        float headerHoverW = MathF.Min(footer.Size.X - 20f * scale, 240f * scale);
        _footerZoneHeaderRect = new Rect2(footer.Position.X + 8f * scale, footer.Position.Y + 4f * scale, headerHoverW, 24f * scale);

        // 5.1절 & M6: 액션 버튼 (기관실은 선실 증설 버튼 숨김 → 3개, 나머지 구역은 4개)
        bool showAddCabin = _selectedZone != ZoneType.Engine;
        int btnCount = showAddCabin ? 4 : 3;
        float btnY = footer.Position.Y + 32f * scale;
        float btnH = MathF.Min(46f * scale, MathF.Max(34f * scale, footer.Size.Y - 36f * scale));
        float btnGap = 8f * scale;
        float btnW = (footer.Size.X - 20f * scale - btnGap * (btnCount - 1)) / btnCount;
        float cursorBtnX = footer.Position.X + 10f * scale;

        // 1) 효율 업그레이드 버튼 (금화 전용, L-6 캐시 재사용)
        _upgradeBtnRect = new Rect2(cursorBtnX, btnY, btnW, btnH);
        cursorBtnX += btnW + btnGap;
        var upPreview = GetCachedUpgradePreview(sim, _selectedZone);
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
            upLine1 = $"효율 Lv.{upPreview.CurrentLevel}→{upPreview.NextLevel}{star} ({cost})";
            upLine2 = upPreview.IsMilestoneLevel
                ? $"{MetricFormatter.FormatCompactChange(upPreview.Primary)} · ★×{EconomyRules.MilestoneMultiplier:0.#}"
                : MetricFormatter.FormatCompactChange(upPreview.Primary);
            upSubCol = upPreview.CanAfford
                ? (upPreview.IsMilestoneLevel ? UiStyle.BrassBright : UiStyle.SuccessMint)
                : UiStyle.TextSecondary;
        }
        DrawTwoLineActionButton(canvas, _upgradeBtnRect, upLine1, upLine2, upPreview.CanAfford, upSubCol, brass, font, scale);

        // 2) 선실 증설 버튼 (기관실 선택 시 아예 숨김, 2026-11-27 오너 피드백)
        if (showAddCabin)
        {
            _addCabinBtnRect = new Rect2(cursorBtnX, btnY, btnW, btnH);
            cursorBtnX += btnW + btnGap;
            var addPreview = GetCachedAddCabinPreview(sim, _selectedZone);
            string addLine1;
            string addLine2;
            Color addSubCol;
            if (addPreview.IsAtMaxCabins)
            {
                addLine1 = $"선실 상한 ({addPreview.MaxCabins}개)";
                addLine2 = "다음 감정 해금 시 증설 상한 확장";
                addSubCol = UiStyle.TextMuted;
                DrawTwoLineActionButton(canvas, _addCabinBtnRect, addLine1, addLine2, enabled: false, addSubCol, brass, font, scale);
            }
            else if (!addPreview.IsDocked)
            {
                bool queued = sim.IsCabinQueued(_selectedZone);
                addLine1 = queued
                    ? $"★ 증설 예약됨 ✓ ({addPreview.CurrentCabins}→{addPreview.NextCabins})"
                    : $"증설 예약 {addPreview.CurrentCabins}→{addPreview.NextCabins} ({addPreview.CoinCost:0}G, {addPreview.GearCost:0}톱니)";
                addLine2 = queued
                    ? "다음 역 도착 시 자동 증설 (클릭: 취소)"
                    : $"다음 역 자동 증설 · {MetricFormatter.FormatExpectedDeltaOnly(addPreview.Primary)}";
                addSubCol = queued ? UiStyle.BrassBright : UiStyle.SuccessMint;
                DrawTwoLineActionButton(canvas, _addCabinBtnRect, addLine1, addLine2, enabled: true, addSubCol, brass, font, scale);
            }
            else
            {
                bool queuedAndShort = sim.IsCabinQueued(_selectedZone) && !addPreview.CanAfford;
                if (queuedAndShort)
                {
                    addLine1 = $"★ 증설 예약 보류 ({addPreview.CoinCost:0}G, {addPreview.GearCost:0}톱니)";
                    addLine2 = "자원 부족 · 클릭하면 예약을 취소합니다";
                    addSubCol = UiStyle.AlertAmber;
                    DrawTwoLineActionButton(canvas, _addCabinBtnRect, addLine1, addLine2, enabled: true, addSubCol, brass, font, scale);
                }
                else
                {
                    string visualBonus = addPreview.NextVisualCars > addPreview.CurrentVisualCars ? " ★칸+1" : "";
                    addLine1 = $"선실 증설 {addPreview.CurrentCabins}→{addPreview.NextCabins}{visualBonus} ({addPreview.CoinCost:0}G, {addPreview.GearCost:0}톱니)";
                    string loadText = TryFindSecondary(addPreview.SecondaryEffects, MetricId.LoadMultiplier, out var loadSec)
                        ? $" · 하중 ×{loadSec.Before:0.00}→×{loadSec.After:0.00}"
                        : "";
                    addLine2 = $"{MetricFormatter.FormatCompactChange(addPreview.Primary)}{loadText}";
                    addSubCol = addPreview.CanAfford
                        ? (addPreview.NextVisualCars > addPreview.CurrentVisualCars ? UiStyle.BrassBright : UiStyle.SuccessMint)
                        : UiStyle.TextSecondary;
                    DrawTwoLineActionButton(canvas, _addCabinBtnRect, addLine1, addLine2, addPreview.CanAfford, addSubCol, brass, font, scale);
                }
            }
        }
        else
        {
            _addCabinBtnRect = default;
        }

        // 3) 역 연료 구매 버튼 (2줄 레이아웃 통일)
        _buyFuelBtnRect = new Rect2(cursorBtnX, btnY, btnW, btnH);
        cursorBtnX += btnW + btnGap;
        bool atStation = sim.IsDockedAtStation;
        bool canBuyFuel = atStation && sim.FuelTank < sim.TankCapacity - 0.1 && sim.Coins >= sim.CurrentFuelBuyPrice;
        string fuelLine1 = atStation
            ? $"연료 +20 구매 ({sim.CurrentFuelBuyPrice * 20:0}G)"
            : "연료 구매 (역 정차 시)";
        string fuelLine2 = $"단가 {sim.CurrentFuelBuyPrice:0.0}G/연료 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0}";
        DrawTwoLineActionButton(canvas, _buyFuelBtnRect, fuelLine1, fuelLine2, canBuyFuel,
            canBuyFuel ? UiStyle.SuccessMint : UiStyle.TextMuted, brass, font, scale);

        // 4) 역 톱니 판매 버튼 (일반 1개 / Shift 5개 / Ctrl 전량, 2026-11-28 오너 결정)
        _sellGearBtnRect = new Rect2(cursorBtnX, btnY, btnW, btnH);
        bool canSellGear = atStation && sim.Gears >= 1.0;
        string gearLine1 = !atStation
            ? "톱니 판매 (역 정차 시)"
            : canSellGear
                ? "톱니 판매 (1 / Shift:5 / Ctrl:전량)"
                : "톱니 판매 (보유 부족)";
        string gearLine2 = $"단가 {sim.CurrentGearSellPrice:0.0}G/톱니 · 보유 {sim.Gears:0}/{sim.GearStorageCapacity:0}";
        DrawTwoLineActionButton(canvas, _sellGearBtnRect, gearLine1, gearLine2, canSellGear,
            canSellGear ? UiStyle.BrassBright : UiStyle.TextMuted, brass, font, scale);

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

    private static string? FormatAssignedCrewNames(IReadOnlyList<CrewMember> crew, ZoneType zone)
    {
        string? first = null;
        System.Text.StringBuilder? sb = null;
        for (int i = 0; i < crew.Count; i++)
        {
            var cm = crew[i];
            if (cm.AssignedZone != zone) continue;
            if (first is null)
            {
                first = cm.Name;
            }
            else
            {
                if (sb is null)
                    sb = new System.Text.StringBuilder(first);
                sb.Append(", ").Append(cm.Name);
            }
        }
        return sb is not null ? sb.ToString() : first;
    }

    private UpgradePreview GetCachedUpgradePreview(TrainSimulation sim, ZoneType zone)
    {
        var zs = sim.ZoneOf(zone);
        var engine = sim.ZoneOf(ZoneType.Engine);
        var key = new UpgradePreviewCacheKey(
            zone,
            zs.Level,
            zs.Cabins,
            sim.TotalCabinCount,
            sim.MaxUnlockedSection,
            engine.Level,
            engine.CrewMultiplier,
            zs.CrewMultiplier);

        if (_cachedUpgradePreview is { } cached && key == _upgradeCacheKey)
        {
            bool canAffordNow = !cached.IsAtMaxLevel
                && sim.Coins + 1e-9 >= cached.CoinCost
                && sim.Gears + 1e-9 >= cached.GearCost;
            if (canAffordNow == cached.CanAfford)
                return cached;
        }

        var computed = sim.GetUpgradePreview(zone);
        _cachedUpgradePreview = computed;
        _upgradeCacheKey = key;
        return computed;
    }

    private AddCabinPreview GetCachedAddCabinPreview(TrainSimulation sim, ZoneType zone)
    {
        var zs = sim.ZoneOf(zone);
        var engine = sim.ZoneOf(ZoneType.Engine);
        bool isDocked = sim.IsDockedAtStation;

        var key = new AddCabinPreviewCacheKey(
            zone,
            zs.Level,
            zs.Cabins,
            sim.TotalCabinCount,
            sim.MaxUnlockedSection,
            engine.Level,
            engine.CrewMultiplier,
            zs.CrewMultiplier,
            isDocked);

        if (_cachedAddCabinPreview is { } cached && key == _addCabinCacheKey)
        {
            bool hasResNow = !cached.IsEngineFixed
                && !cached.IsAtMaxCabins
                && sim.Coins + 1e-9 >= cached.CoinCost
                && sim.Gears + 1e-9 >= cached.GearCost;
            bool canAffordNow = hasResNow && isDocked;
            if (canAffordNow == cached.CanAfford && hasResNow == cached.HasEnoughResources)
                return cached;
        }

        var computed = sim.GetAddCabinPreview(zone);
        _cachedAddCabinPreview = computed;
        _addCabinCacheKey = key;
        return computed;
    }

    private void ShowFeedback(string text, double now)
    {
        _feedbackText = text;
        _feedbackUntil = now + 3.0;
    }
}

