using System;
using System.Collections.Generic;
using System.Linq;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 구역 상세 뷰의 호버 툴팁(구역 설명, 업그레이드·칸 증설·연료 구매 Before/After).
/// </summary>
public sealed partial class InteriorView
{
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

        // 1) 효율 업그레이드 버튼 호버 (기본치 기준 Primary + SecondaryEffects, 버프 > 1.01이면 Primary 한정 병기 — L8)
        if (_upgradeBtnRect.Size.X > 1f && _upgradeBtnRect.HasPoint(localMouse))
        {
            var basePrev = GetCachedUpgradePreview(sim, _selectedZone);
            double zoneBuff = buffs[EconomyRules.ToKeyGroup(_selectedZone)].Multiplier(now);

            _tooltipSb.Clear();
            if (basePrev.IsAtMaxLevel)
            {
                _tooltipSb.Append($"현재 구간의 최대 레벨(Lv.{basePrev.MaxLevel})에 도달했습니다. 감정을 해금해 다음 구간을 열면 레벨 상한이 확장됩니다.");
                content = new TooltipContent(
                    $"up_{_selectedZone}_max",
                    $"{TrainSkin.Active[_selectedZone].Name} 효율 업그레이드",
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
                var buffedPrev = sim.GetUpgradePreview(_selectedZone, zoneBuff);
                liveLine = $"현재 버프(×{zoneBuff:0.00}) 반영 시(주 지표): {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.Before)} → {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.After)}";
            }

            content = new TooltipContent(
                $"up_{_selectedZone}_{basePrev.CurrentLevel}",
                $"{TrainSkin.Active[_selectedZone].Name} 효율 Lv.{basePrev.CurrentLevel} → Lv.{basePrev.NextLevel}",
                basePrev.IsMilestoneLevel ? "★ 마일스톤" : "효율 업그레이드",
                body,
                costMeta,
                liveLine);
            return true;
        }

        // 2) 선실 증설 버튼 호버 (정차 중에만 가능, 선실 5개마다 그림 칸 +1 및 승무원 자리 +2)
        if (_addCabinBtnRect.Size.X > 1f && _addCabinBtnRect.HasPoint(localMouse))
        {
            var basePrev = GetCachedAddCabinPreview(sim, _selectedZone);
            if (basePrev.IsEngineFixed)
            {
                content = new TooltipContent(
                    "add_engine_fixed",
                    "기관실 선실 증설 불가",
                    "1칸 고정",
                    "기관실은 열차 선두 1칸으로 고정되어 있으며 선실 증설 대신 효율 업그레이드와 승무원 배치로 속도를 높입니다.");
                return true;
            }

            _tooltipSb.Clear();
            _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.Primary));
            for (int i = 0; i < basePrev.SecondaryEffects.Count; i++)
            {
                _tooltipSb.Append('\n');
                _tooltipSb.Append(MetricFormatter.FormatDetailLine(basePrev.SecondaryEffects[i]));
            }
            _tooltipSb.Append("\n선실 5개마다 열차 칸 +1 (승무원 자리 +2)");
            string body = _tooltipSb.ToString();

            string meta = basePrev.IsAtMaxCabins
                ? $"현재 구간 선실 상한({basePrev.MaxCabins}개)에 도달했습니다."
                : !basePrev.IsDocked
                    ? $"정차 중에만 증설 가능  |  비용: 금화 {basePrev.CoinCost:0}G, 톱니 {basePrev.GearCost:0}"
                    : $"비용: 금화 {basePrev.CoinCost:0}G, 톱니 {basePrev.GearCost:0}  |  정차 중 즉시 증설 가능";

            string? liveLine = null;
            double zoneBuff = buffs[EconomyRules.ToKeyGroup(_selectedZone)].Multiplier(now);
            if (!basePrev.IsAtMaxCabins && zoneBuff > 1.01)
            {
                var buffedPrev = sim.GetAddCabinPreview(_selectedZone, zoneBuff, engineBuff: 1.0);
                liveLine = $"현재 버프(×{zoneBuff:0.00}) 반영 시(주 지표): {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.Before)} → {MetricFormatter.FormatValue(buffedPrev.Primary.Id, buffedPrev.Primary.After)}";
            }

            content = new TooltipContent(
                $"add_{_selectedZone}_{basePrev.CurrentCabins}_{basePrev.IsDocked}",
                $"{TrainSkin.Active[_selectedZone].Name} 선실 증설 ({basePrev.CurrentCabins} → {basePrev.NextCabins})",
                basePrev.IsDocked ? "선실 증설" : "정차 중 가능",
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

        // 3-b) 역 톱니 판매 버튼 호버
        if (_sellGearBtnRect.Size.X > 1f && _sellGearBtnRect.HasPoint(localMouse))
        {
            string live = $"현재 역 매입가 {sim.CurrentGearSellPrice:0.0}G/톱니 · 보유 {sim.Gears:0}/{sim.GearStorageCapacity:0} · 일반 1개 / Shift 5개 / Ctrl 전량 판매";
            content = glossary.GetTooltip("res_gears", live, "톱니 판매");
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
}
