using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 2D 차량 단면 제목([?]) 호버 툴팁 판정(하단 관리 버튼·푸터 헤더 툴팁은 InteriorPanel Control이 전담).
/// </summary>
public sealed partial class InteriorView
{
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

        // 구역 경계 칸 전체(_carHitboxes)를 기준으로 호버 툴팁을 판정한다.
        for (int i = 0; i < _carHitboxes.Count; i++)
        {
            var hit = _carHitboxes[i];
            if (hit.Rect.HasPoint(localMouse))
            {
                content = BuildZoneGlossaryTooltip(hit.Zone, sim, buffs, glossary, now);
                return true;
            }
        }
        return false;
    }

    public static TooltipContent BuildZoneGlossaryTooltip(ZoneType zone, TrainSimulation sim, BuffSet buffs, UiGlossary glossary, double now)
    {
        double buff = buffs[EconomyRules.ToKeyGroup(zone)].Multiplier(now);
        var look = TrainSkin.Active[zone];
        string live = zone switch
        {
            ZoneType.Fuel => $"현재 구역 생산 {sim.FuelProductionPerMin(buff):0.00}/분 (버프 ×{buff:0.00}) · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0}",
            ZoneType.Engine => $"현재 속도 ×{sim.SpeedMultiplier(buff):0.00} (버프 ×{buff:0.00}) · 소비 {sim.FuelBurnPerMin(buff):0.00}/분 · 하중 ×{sim.LoadMultiplier:0.00}",
            ZoneType.Inn => $"선실 {sim.ZoneOf(ZoneType.Inn).Cabins}개 ({sim.ZoneOf(ZoneType.Inn).VisualCarCount}칸) · 현재 버프 ×{buff:0.00} · 역 정차 시 운임 정산",
            _ => $"현재 톱니 생산 {sim.GearProductionPerMin(buff):0.00}/분 (버프 ×{buff:0.00}) · 창고 {sim.Gears:0}/{sim.GearStorageCapacity:0}",
        };
        return glossary.GetTooltip(look.GlossaryKey, live, look.Name);
    }
}
