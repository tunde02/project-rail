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
}
