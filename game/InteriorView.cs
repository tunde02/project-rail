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
    private Rect2 _viewportRect;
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

    private ZoneType _selectedZone = ZoneType.Workshop;
    private int _selectedIndex;
    private string? _feedbackText;
    private double _feedbackUntil;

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

    public void Draw(CanvasItem canvas, Rect2 panelRect, TrainSimulation sim, BuffSet buffs, double now, float scale)
    {
        EnsureValidSelection(sim);
        var font = ThemeDB.FallbackFont;
        var brass = new Color(0.75f, 0.58f, 0.30f);
        var dark = new Color(0.08f, 0.07f, 0.12f, 0.94f);
        float pad = 12f * scale;
        float footerH = 82f * scale;

        _viewportRect = new Rect2(
            panelRect.Position.X + pad,
            panelRect.Position.Y + 42f * scale,
            panelRect.Size.X - pad * 2f,
            Mathf.Max(120f * scale, panelRect.Size.Y - 42f * scale - footerH - pad));

        // 단면 뷰포트 배경
        canvas.DrawRect(_viewportRect, new Color(0.06f, 0.05f, 0.09f, 0.94f));
        canvas.DrawRect(_viewportRect, new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1f, scale));

        // Pan 범위 제한 및 각 칸 단면 그리기
        var cars = new List<(ZoneType Zone, int IndexInZone, TrainCar Car)>(sim.OrderedCars());
        float carW = 190f * scale * _zoom;
        float carH = Mathf.Min(_viewportRect.Size.Y - 36f * scale, 148f * scale * _zoom);
        float gap = 12f * scale * _zoom;
        float totalW = cars.Count * carW + Math.Max(0, cars.Count - 1) * gap;
        float maxPan = Mathf.Max(0f, (totalW - _viewportRect.Size.X) * 0.5f + 40f * scale);
        _panX = Mathf.Clamp(_panX, -maxPan, maxPan);

        float startX = _viewportRect.GetCenter().X - totalW * 0.5f + _panX;
        float carY = _viewportRect.GetCenter().Y - carH * 0.5f + 4f * scale;

        _carHitboxes.Clear();
        for (int i = 0; i < cars.Count; i++)
        {
            var (zone, idx, car) = cars[i];
            var rect = new Rect2(startX + i * (carW + gap), carY, carW, carH);
            if (rect.End.X < _viewportRect.Position.X || rect.Position.X > _viewportRect.End.X)
                continue;

            // 뷰포트 영역 안으로 클리핑 근사(넘어가는 끝부분만 숨김)
            var visibleRect = rect.Intersection(_viewportRect);
            _carHitboxes.Add((visibleRect, zone, idx));

            bool selected = zone == _selectedZone && idx == _selectedIndex;
            float buffLvl = (float)buffs[EconomyRules.ToKeyGroup(zone)].Level(now);
            DrawCarCutaway(canvas, rect, _viewportRect, zone, idx, car, buffLvl, selected, sim, scale, _zoom, font, brass);
        }

        // Pan/Zoom 안내 + 리셋 버튼
        canvas.DrawString(font, _viewportRect.Position + new Vector2(8f * scale, 15f * scale),
            $"드래그: 이동  |  휠: 확대/축소 ({_zoom:0.00}×)  |  칸 클릭: 선택",
            HorizontalAlignment.Left, _viewportRect.Size.X - 90f * scale, Mathf.RoundToInt(10 * scale), new Color(0.74f, 0.72f, 0.80f));

        _resetViewBtnRect = new Rect2(_viewportRect.End.X - 66f * scale, _viewportRect.Position.Y + 4f * scale, 60f * scale, 18f * scale);
        canvas.DrawRect(_resetViewBtnRect, new Color(0.20f, 0.18f, 0.26f, 0.92f));
        canvas.DrawRect(_resetViewBtnRect, brass, filled: false, width: Mathf.Max(1f, scale));
        canvas.DrawString(font, _resetViewBtnRect.Position + new Vector2(4f * scale, 13f * scale), "뷰 리셋",
            HorizontalAlignment.Center, _resetViewBtnRect.Size.X - 8f * scale, Mathf.RoundToInt(9.5f * scale), Colors.White);

        // 하단 관리 액션 바
        var footer = new Rect2(panelRect.Position.X + pad, _viewportRect.End.Y + 8f * scale, panelRect.Size.X - pad * 2f, footerH - 8f * scale);
        DrawManagementFooter(canvas, footer, sim, buffs, now, scale, font, brass, dark);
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

        // 구역별 내부 설비: 잘린 사각형(r)이 아니라 원본 rect + zoom 좌표로 배치하고, 뷰포트 안에 들어온 요소만 그린다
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

        // 칸 제목 + 레벨 + 배치 승무원 표시(Phase 3B, L-E: 무할당 루프)
        if (r.Size.X >= 48f * scale)
        {
            string title = $"{ZoneTitles[(int)zone]} #{idx + 1}  Lv.{car.Level}";
            canvas.DrawString(font, r.Position + new Vector2(8f * scale, 22f * scale), title,
                HorizontalAlignment.Left, r.Size.X - 16f * scale, Mathf.RoundToInt(11 * scale), Colors.White);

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

                float pillH = 16f * scale;
                float pillW = Mathf.Min(r.Size.X - 14f * scale, 132f * scale);
                var pillRect = new Rect2(r.Position.X + 7f * scale, r.Position.Y + 26f * scale, pillW, pillH);
                canvas.DrawRect(pillRect, new Color(0.10f, 0.16f, 0.15f, 0.90f));
                canvas.DrawRect(pillRect, new Color(0.56f, 0.88f, 0.68f, 0.85f), filled: false, width: Mathf.Max(1f, scale));
                canvas.DrawString(font, pillRect.Position + new Vector2(4f * scale, 12f * scale), crewTag,
                    HorizontalAlignment.Left, pillRect.Size.X - 8f * scale, Mathf.RoundToInt(8.8f * scale), new Color(0.76f, 0.96f, 0.82f));
            }
        }
    }

    private void DrawManagementFooter(CanvasItem canvas, Rect2 footer, TrainSimulation sim, BuffSet buffs, double now, float scale, Font font, Color brass, Color dark)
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

        canvas.DrawString(font, footer.Position + new Vector2(10f * scale, 20f * scale),
            $"{ZoneTitles[(int)_selectedZone]} #{_selectedIndex + 1}  Lv.{car.Level}/{maxLv}   —   {stat}{crewSuffix}",
            HorizontalAlignment.Left, footer.Size.X - 20f * scale, Mathf.RoundToInt(11 * scale), ZoneAccents[(int)_selectedZone].Lightened(0.3f));

        // 액션 버튼 3개
        float btnY = footer.Position.Y + 30f * scale;
        float btnH = 34f * scale;
        float btnGap = 8f * scale;
        float btnW = (footer.Size.X - 20f * scale - btnGap * 2f) / 3f;

        // 1) 업그레이드 버튼
        _upgradeBtnRect = new Rect2(footer.Position.X + 10f * scale, btnY, btnW, btnH);
        bool canUp = sim.CanUpgrade(_selectedZone, _selectedIndex);
        string upText;
        if (car.Level >= maxLv)
        {
            upText = "구간 최대 레벨";
        }
        else
        {
            var (uc, ug) = EconomyRules.UpgradeCost(_selectedZone, _selectedIndex, car.Level);
            upText = ug > 0 ? $"업그레이드 ({uc:0}G, {ug:0}톱니)" : $"업그레이드 ({uc:0}G)";
        }
        DrawActionButton(canvas, _upgradeBtnRect, upText, canUp, brass, dark, font, scale);

        // 2) 칸 증설 버튼
        _addCarBtnRect = new Rect2(_upgradeBtnRect.End.X + btnGap, btnY, btnW, btnH);
        bool canAdd = sim.CanAddCar(_selectedZone);
        string addText;
        int maxCars = EconomyRules.MaxCars(_selectedZone, sim.MaxUnlockedSection);
        if (_selectedZone == ZoneType.Engine)
        {
            addText = "기관실 1칸 고정";
        }
        else if (sim.CarsOf(_selectedZone).Count >= maxCars)
        {
            addText = $"칸 상한 ({maxCars}칸)";
        }
        else if (!sim.CarsOf(_selectedZone).Any(c => c.Level >= EconomyRules.CarUnlockLevel))
        {
            addText = $"칸 증설 (Lv.{EconomyRules.CarUnlockLevel} 해금)";
        }
        else
        {
            var (ac, ag) = EconomyRules.AddCarCost(sim.CarsOf(_selectedZone).Count);
            addText = $"칸 증설 ({ac:0}G, {ag:0}톱니)";
        }
        DrawActionButton(canvas, _addCarBtnRect, addText, canAdd, brass, dark, font, scale);

        // 3) 역 연료 구매 버튼
        _buyFuelBtnRect = new Rect2(_addCarBtnRect.End.X + btnGap, btnY, btnW, btnH);
        bool atStation = sim.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation;
        bool canBuyFuel = atStation && sim.FuelTank < sim.TankCapacity - 0.1 && sim.Coins >= sim.CurrentFuelBuyPrice;
        string fuelText = atStation
            ? $"연료 +20 구매 ({sim.CurrentFuelBuyPrice * 20:0}G)"
            : $"연료 구매 (역 정차 시, {sim.CurrentFuelBuyPrice:0.0}G/연료)";
        DrawActionButton(canvas, _buyFuelBtnRect, fuelText, canBuyFuel, brass, dark, font, scale);

        if (_feedbackText != null && now <= _feedbackUntil)
        {
            canvas.DrawString(font, footer.Position + new Vector2(10f * scale, -6f * scale), _feedbackText,
                HorizontalAlignment.Left, footer.Size.X - 20f * scale, Mathf.RoundToInt(10 * scale), new Color(1.0f, 0.90f, 0.55f));
        }
    }

    private static void DrawActionButton(CanvasItem canvas, Rect2 r, string text, bool enabled, Color brass, Color dark, Font font, float scale)
    {
        Color bg = enabled ? new Color(0.28f, 0.22f, 0.14f, 0.96f) : new Color(0.14f, 0.13f, 0.18f, 0.78f);
        Color border = enabled ? brass : new Color(0.35f, 0.34f, 0.42f, 0.6f);
        Color fg = enabled ? new Color(0.98f, 0.94f, 0.84f) : new Color(0.55f, 0.55f, 0.62f);

        canvas.DrawRect(r, bg);
        canvas.DrawRect(r, border, filled: false, width: Mathf.Max(1f, 1.5f * scale));
        canvas.DrawString(font, r.Position + new Vector2(6f * scale, r.Size.Y * 0.64f), text,
            HorizontalAlignment.Center, r.Size.X - 12f * scale, Mathf.RoundToInt(10 * scale), fg);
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

    private void ShowFeedback(string text, double now)
    {
        _feedbackText = text;
        _feedbackUntil = now + 3.0;
    }
}
