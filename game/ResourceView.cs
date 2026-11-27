using System;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B-2 '자원 효율' 탭 렌더러(docs/PHASE3B2_TECH.md 4.2절).
/// 상단(약 44%): 4그룹 키보드 버프 스펙트럼(5막대×10세그먼트) + 실시간 배율·산출.
/// 하단(약 56%): 7종 자원 카드 + 8번째 운행 효율 요약 카드(4열×2행) 및 호버 툴팁 트리거.
/// </summary>
public sealed class ResourceView
{
    private const int BarsPerGroup = 5;
    private const int SegmentCount = 10;

    private static readonly string[] GroupSubtitles =
    {
        "무작위 · 연료 생산", "무작위 · 주행 속도", "무작위 · 역 운임", "무작위 · 톱니 제작",
    };

    private static readonly string[] GroupGlossaryKeys =
    {
        "key_group_1", "key_group_2", "key_group_3", "key_group_4",
    };

    private static readonly string[] ResourceGlossaryKeys =
    {
        "res_fuel", "res_steam", "res_distance", "res_coins",
        "res_gears", "res_memory", "res_material",
    };

    // 이름 표기 통일은 오너 확인 항목(docs/PHASE3D_TECH.md 3절). 확인 전까지 기존 공백 표기("여관 / 객차")를 유지한다.
    private static string CardTitle(int zoneIndex) =>
        zoneIndex == (int)ZoneType.Inn ? "여관 / 객차" : TrainSkin.Active[zoneIndex].Name;

    private readonly Rect2[] _keyCardRects = new Rect2[4];
    private readonly Rect2[] _resourceCardRects = new Rect2[8];
    private Rect2 _lastContentRect;

    public void Draw(
        CanvasItem canvas,
        Rect2 contentRect,
        GameSession session,
        BuffSet buffs,
        float[,] barDisplay,
        float[,] barPeak,
        double now,
        float scale)
    {
        _lastContentRect = contentRect;
        var sim = session.Simulation;
        var story = session.Story;
        var font = ThemeDB.FallbackFont;

        float pad = 12f * scale;
        float innerX = contentRect.Position.X + pad;
        float innerY = contentRect.Position.Y;
        float innerW = MathF.Max(120f * scale, contentRect.Size.X - pad * 2f);
        float innerH = MathF.Max(120f * scale, contentRect.Size.Y - pad);

        float sectionGap = 8f * scale;
        float topH = MathF.Max(78f * scale, (innerH - sectionGap) * 0.44f);
        float botH = MathF.Max(92f * scale, innerH - topH - sectionGap);

        DrawKeyboardBuffRow(canvas, new Rect2(innerX, innerY, innerW, topH), sim, buffs, barDisplay, barPeak, now, scale, font);
        DrawResourceGrid(canvas, new Rect2(innerX, innerY + topH + sectionGap, innerW, botH), session, buffs, now, scale, font);
    }

    private void DrawKeyboardBuffRow(
        CanvasItem canvas,
        Rect2 area,
        TrainSimulation sim,
        BuffSet buffs,
        float[,] barDisplay,
        float[,] barPeak,
        double now,
        float scale,
        Font font)
    {
        float headerH = 20f * scale;
        canvas.DrawString(font, new Vector2(area.Position.X + 2f * scale, area.Position.Y + 15f * scale),
            "키보드 리듬 버프 (무작위 1/4 분배 · 게이지당 40타 · 최대 +50% — 카드에 마우스를 올리면 상세 안내)",
            HorizontalAlignment.Left, area.Size.X - 4f * scale, UiStyle.FontPx(9.5f, scale, 8), UiStyle.TextSecondary);

        float cardsY = area.Position.Y + headerH;
        float cardsH = MathF.Max(54f * scale, area.Size.Y - headerH);
        float gap = 8f * scale;
        float cardW = (area.Size.X - gap * 3f) / 4f;

        for (int g = 0; g < 4; g++)
        {
            var rect = new Rect2(area.Position.X + g * (cardW + gap), cardsY, cardW, cardsH);
            _keyCardRects[g] = rect;

            var group = (KeyGroup)(g + 1);
            double level = buffs[group].Level(now);
            double mult = buffs[group].Multiplier(now);
            Color accent = TrainSkin.Active[g].Accent;

            canvas.DrawRect(rect, UiStyle.CardBg);
            Color border = level > 0.05
                ? new Color(accent.R, accent.G, accent.B, 0.85f)
                : UiStyle.BrassDim;
            canvas.DrawRect(rect, border, filled: false, width: Mathf.Max(1f, (level > 0.05 ? 1.4f : 1.0f) * scale));

            float padX = 8f * scale;
            float textW = MathF.Max(10f, rect.Size.X - padX * 2f);
            int titleSize = UiStyle.FontPx(10.5f, scale, 8);
            int smallSize = UiStyle.FontPx(8.8f, scale, 7);

            // 1행: 구역명(좌) + 배율(우)
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.Position.Y + 17f * scale),
                CardTitle(g), HorizontalAlignment.Left, textW, titleSize, accent.Lightened(0.25f));
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.Position.Y + 17f * scale),
                $"×{mult:0.00}", HorizontalAlignment.Right, textW, titleSize,
                level > 0.01 ? UiStyle.BrassBright : UiStyle.TextSecondary);

            // 2행: 키 범위(좌) + 충전률(우)
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.Position.Y + 32f * scale),
                GroupSubtitles[g], HorizontalAlignment.Left, textW, smallSize, UiStyle.TextMuted);
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.Position.Y + 32f * scale),
                $"충전 {level * 100:0}%", HorizontalAlignment.Right, textW, smallSize, UiStyle.TextSecondary);

            // 하단 실시간 산출 1줄
            float footerTextH = 18f * scale;
            string liveOut = g switch
            {
                0 => $"연료 {sim.FuelProductionPerMin(mult):0.00}/분",
                1 => $"속도 ×{sim.SpeedMultiplier(mult):0.00}",
                2 => $"운임 배율 ×{mult:0.00}",
                _ => $"톱니 {sim.GearProductionPerMin(mult):0.00}/분",
            };
            canvas.DrawString(font, new Vector2(rect.Position.X + padX, rect.End.Y - 5f * scale),
                liveOut, HorizontalAlignment.Left, textW, smallSize, UiStyle.TextPrimary);

            // 중앙 스펙트럼 영역 (5막대 × 10세그먼트)
            float specTop = rect.Position.Y + 38f * scale;
            float specBot = rect.End.Y - footerTextH - 4f * scale;
            float specH = MathF.Max(14f * scale, specBot - specTop);
            var specRect = new Rect2(rect.Position.X + padX, specTop, textW, specH);
            DrawSpectrumBars(canvas, specRect, g, accent, barDisplay, barPeak, scale);
        }
    }

    private static void DrawSpectrumBars(
        CanvasItem canvas,
        Rect2 specRect,
        int groupIndex,
        Color accent,
        float[,] barDisplay,
        float[,] barPeak,
        float scale)
    {
        canvas.DrawRect(specRect, new Color(0.05f, 0.04f, 0.08f, 0.90f));
        float innerPad = 3f * scale;
        float w = MathF.Max(8f, specRect.Size.X - innerPad * 2f);
        float h = MathF.Max(8f, specRect.Size.Y - innerPad * 2f);
        float barGap = MathF.Max(2f, 3f * scale);
        float barW = MathF.Max(2f, (w - barGap * (BarsPerGroup - 1)) / BarsPerGroup);
        float segGap = MathF.Max(1f, 1.5f * scale);
        float segH = MathF.Max(1.5f, (h - segGap * (SegmentCount - 1)) / SegmentCount);

        Color inactiveCol = new(accent.R * 0.22f, accent.G * 0.22f, accent.B * 0.22f, 0.45f);
        Color peakCol = accent.Lightened(0.45f);

        for (int b = 0; b < BarsPerGroup; b++)
        {
            float bx = specRect.Position.X + innerPad + b * (barW + barGap);
            float val = Mathf.Clamp(barDisplay[groupIndex, b], 0f, 1f);
            float peak = Mathf.Clamp(barPeak[groupIndex, b], 0f, 1f);
            int lit = Mathf.RoundToInt(val * SegmentCount);
            int peakSeg = peak > 0.02f ? Mathf.Clamp(Mathf.CeilToInt(peak * SegmentCount) - 1, 0, SegmentCount - 1) : -1;

            for (int s = 0; s < SegmentCount; s++)
            {
                float sy = specRect.End.Y - innerPad - (s + 1) * segH - s * segGap;
                Color col;
                if (s < lit)
                {
                    float t = (float)s / Math.Max(1, SegmentCount - 1);
                    col = accent.Lerp(UiStyle.BrassBright, t * 0.35f);
                }
                else if (s == peakSeg)
                {
                    col = peakCol;
                }
                else
                {
                    col = inactiveCol;
                }
                canvas.DrawRect(new Rect2(bx, sy, barW, segH), col);
            }
        }
    }

    private void DrawResourceGrid(
        CanvasItem canvas,
        Rect2 area,
        GameSession session,
        BuffSet buffs,
        double now,
        float scale,
        Font font)
    {
        var sim = session.Simulation;
        var story = session.Story;

        float headerH = 20f * scale;
        canvas.DrawString(font, new Vector2(area.Position.X + 2f * scale, area.Position.Y + 15f * scale),
            "자원 현황 및 운행 효율 (카드 호버 시 획득·사용처 설명 표시)",
            HorizontalAlignment.Left, area.Size.X - 4f * scale, UiStyle.FontPx(9.5f, scale, 8), UiStyle.TextSecondary);

        float gridY = area.Position.Y + headerH;
        float gridH = MathF.Max(70f * scale, area.Size.Y - headerH);
        float gapX = 8f * scale;
        float gapY = 6f * scale;
        float cardW = (area.Size.X - gapX * 3f) / 4f;
        float cardH = (gridH - gapY) / 2f;

        double fuelBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Fuel)].Multiplier(now);
        double engBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Engine)].Multiplier(now);
        double workBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Workshop)].Multiplier(now);

        double fuelProd = sim.FuelProductionPerMin(fuelBuff);
        double fuelBurn = sim.FuelBurnPerMin(engBuff);
        double fuelNet = fuelProd - fuelBurn;
        double speed = sim.SpeedMultiplier(engBuff);
        double gearProd = sim.GearProductionPerMin(workBuff);

        int reqMatCount = story.GetChapterForSection(sim.Section)?.Emotion?.RequiredMaterials?.Count ?? 4;
        int collectedMatCount = CountCollectedMaterialsForSection(session);

        // 0: 연료 (석탄)
        DrawResourceCard(canvas, CardRect(0), "연료 (석탄)",
            $"{sim.FuelTank:0}/{sim.TankCapacity:0} ({sim.TankRatio * 100:0}%)",
            $"수지 {(fuelNet >= 0 ? "+" : "")}{fuelNet:0.00}/분 · 초과 {sim.SurplusFuel:0}",
            sim.MotionState == TrainMotionState.StalledOutOfFuel ? UiStyle.AlertAmber : TrainSkin.Active[ZoneType.Fuel].Accent,
            font, scale);

        // 1: 증기압
        DrawResourceCard(canvas, CardRect(1), "증기압",
            $"속도 ×{speed:0.00}",
            $"하중 ×{sim.LoadMultiplier:0.0} · 소비 {fuelBurn:0.00}/분",
            TrainSkin.Active[ZoneType.Engine].Accent, font, scale);

        // 2: 주행 거리
        DrawResourceCard(canvas, CardRect(2), "주행 거리",
            $"{sim.DistanceProgress:0.0}/{sim.CurrentLegDistance:0.0} ({sim.LegProgressRatio * 100:0}%)",
            $"다음 역: {sim.NextStationName}",
            new Color(0.62f, 0.80f, 0.92f), font, scale);

        // 3: 금화
        string lastFare = sim.LastArrival is { } arr
            ? $"직전 정산 +{arr.TotalCoins:0}G"
            : "첫 역 도착 대기 중";
        DrawResourceCard(canvas, CardRect(3), "금화",
            $"{sim.Coins:N0} G",
            lastFare,
            UiStyle.BrassBright, font, scale);

        // 4: 톱니
        DrawResourceCard(canvas, CardRect(4), "톱니",
            $"{sim.Gears:0}/{sim.GearStorageCapacity:0}",
            $"생산 {gearProd:0.00}/분",
            TrainSkin.Active[ZoneType.Workshop].Accent, font, scale);

        // 5: 기억 조각
        DrawResourceCard(canvas, CardRect(5), "기억 조각",
            $"{story.MemoryFragments}개",
            "거래 불가 · 상한 없음",
            new Color(0.76f, 0.68f, 0.96f), font, scale);

        // 6: 감정 재료
        DrawResourceCard(canvas, CardRect(6), "감정 재료",
            $"{collectedMatCount} / {reqMatCount}종",
            $"구간 {sim.Section} 감정 조율 목표",
            UiStyle.SuccessMint, font, scale);

        // 7: 운행 효율 요약
        double avgMinPerStop = speed > 0.01 ? sim.CurrentLegDistance / (speed * 60.0) : 0.0;
        string balanceTag = fuelNet >= -0.005 ? "연료 흑자" : "연료 적자";
        Color effColor = fuelNet >= -0.005 ? UiStyle.SuccessMint : UiStyle.AlertAmber;
        DrawResourceCard(canvas, CardRect(7), "운행 효율 요약",
            $"{balanceTag} ({(fuelNet >= 0 ? "+" : "")}{fuelNet:0.00}/분)",
            $"예상 역 간격 약 {avgMinPerStop:0.0}분 · 선실 {sim.TotalCabinCount}개 ({sim.TotalVisualCarCount}칸)",
            effColor, font, scale);

        Rect2 CardRect(int idx)
        {
            int col = idx % 4;
            int row = idx / 4;
            var r = new Rect2(area.Position.X + col * (cardW + gapX), gridY + row * (cardH + gapY), cardW, cardH);
            _resourceCardRects[idx] = r;
            return r;
        }
    }

    private static void DrawResourceCard(
        CanvasItem canvas,
        Rect2 rect,
        string title,
        string mainValue,
        string subLine,
        Color accent,
        Font font,
        float scale)
    {
        canvas.DrawRect(rect, UiStyle.CardBg);
        canvas.DrawRect(rect, new Color(accent.R, accent.G, accent.B, 0.55f), filled: false, width: Mathf.Max(1f, scale));
        // 좌측 3dp 액센트 바
        canvas.DrawRect(new Rect2(rect.Position.X, rect.Position.Y, 3f * scale, rect.Size.Y), accent);

        float padX = 9f * scale;
        float textW = MathF.Max(10f, rect.Size.X - padX - 6f * scale);
        int titleSize = UiStyle.FontPx(9.5f, scale, 8);
        int valSize = UiStyle.FontPx(11f, scale, 9);
        int subSize = UiStyle.FontPx(8.5f, scale, 7);

        float y1 = rect.Position.Y + MathF.Min(17f * scale, rect.Size.Y * 0.28f);
        float y2 = rect.Position.Y + rect.Size.Y * 0.58f;
        float y3 = rect.End.Y - MathF.Min(6f * scale, rect.Size.Y * 0.14f);

        canvas.DrawString(font, new Vector2(rect.Position.X + padX, y1), title,
            HorizontalAlignment.Left, textW, titleSize, accent.Lightened(0.28f));
        canvas.DrawString(font, new Vector2(rect.Position.X + padX, y2), mainValue,
            HorizontalAlignment.Left, textW, valSize, UiStyle.TextPrimary);
        canvas.DrawString(font, new Vector2(rect.Position.X + padX, y3), subLine,
            HorizontalAlignment.Left, textW, subSize, UiStyle.TextSecondary);
    }

    public bool TryGetHoverTooltip(
        Vector2 localMouse,
        GameSession session,
        BuffSet buffs,
        UiGlossary glossary,
        double now,
        out TooltipContent content)
    {
        content = default;
        if (!_lastContentRect.HasPoint(localMouse))
            return false;

        var sim = session.Simulation;
        var story = session.Story;

        // 상단 4그룹 키보드 카드
        for (int g = 0; g < 4; g++)
        {
            if (!_keyCardRects[g].HasPoint(localMouse)) continue;
            var group = (KeyGroup)(g + 1);
            double lvl = buffs[group].Level(now);
            double mult = buffs[group].Multiplier(now);
            string live = g switch
            {
                0 => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 연료 {sim.FuelProductionPerMin(mult):0.00}/분",
                1 => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 속도 ×{sim.SpeedMultiplier(mult):0.00}",
                2 => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 역 도착 운임 반영",
                _ => $"현재 배율 ×{mult:0.00} (충전 {lvl * 100:0}%) · 톱니 {sim.GearProductionPerMin(mult):0.00}/분",
            };
            content = glossary.GetTooltip(GroupGlossaryKeys[g], live, CardTitle(g));
            return true;
        }

        double fuelBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Fuel)].Multiplier(now);
        double engBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Engine)].Multiplier(now);
        double workBuff = buffs[EconomyRules.ToKeyGroup(ZoneType.Workshop)].Multiplier(now);
        double fuelProd = sim.FuelProductionPerMin(fuelBuff);
        double fuelBurn = sim.FuelBurnPerMin(engBuff);

        // 하단 7종 자원 카드
        for (int i = 0; i < 7; i++)
        {
            if (!_resourceCardRects[i].HasPoint(localMouse)) continue;
            string live = i switch
            {
                0 => $"생산 {fuelProd:0.00}/분 · 소비 {fuelBurn:0.00}/분 · 탱크 {sim.FuelTank:0}/{sim.TankCapacity:0} (재출발 기준 {sim.RestartFuelThreshold:0})",
                1 => $"현재 속도 ×{sim.SpeedMultiplier(engBuff):0.00} · 하중 ×{sim.LoadMultiplier:0.0} · 소비 {fuelBurn:0.00}/분",
                2 => $"진행 {sim.DistanceProgress:0.0}/{sim.CurrentLegDistance:0.0} ({sim.LegProgressRatio * 100:0}%) · 다음 역: {sim.NextStationName}",
                3 => sim.LastArrival is { } arr
                    ? $"보유 {sim.Coins:N0}G · 직전 역 +{arr.TotalCoins:0}G (운임 {arr.FareEarned:0} + 연료 {arr.FuelSoldCoins:0})"
                    : $"보유 {sim.Coins:N0}G · 첫 역 도착 정산 대기 중",
                4 => $"보유 {sim.Gears:0}/{sim.GearStorageCapacity:0} · 현재 생산 {sim.GearProductionPerMin(workBuff):0.00}/분",
                5 => $"보유 {story.MemoryFragments}개 · 완료 사연 {story.CompletedStoryIds.Count}건",
                _ => $"현재 구간 수집 {CountCollectedMaterialsForSection(session)} / {story.GetChapterForSection(sim.Section)?.Emotion?.RequiredMaterials?.Count ?? 4}종",
            };
            content = glossary.GetTooltip(ResourceGlossaryKeys[i], live);
            return true;
        }

        // 8번째 운행 효율 요약 카드
        if (_resourceCardRects[7].HasPoint(localMouse))
        {
            double net = fuelProd - fuelBurn;
            double speed = sim.SpeedMultiplier(engBuff);
            double avgMin = speed > 0.01 ? sim.CurrentLegDistance / (speed * 60.0) : 0.0;
            string statusDesc = net >= -0.005
                ? "현재 연료 생산이 소비를 감당해 장시간 방치해도 선로 위 정지 없이 달립니다."
                : "현재 연료 소비가 생산보다 많습니다. 탱크가 바닥나기 전에 연료실 강화나 역 연료 구매를 권장합니다.";
            content = new TooltipContent(
                "ops_efficiency",
                "운행 효율 요약",
                "실시간 진단",
                statusDesc,
                $"하중 배율 ×{sim.LoadMultiplier:0.00} (선실 {sim.TotalCabinCount}개 · {sim.TotalVisualCarCount}칸)  |  구간 {sim.Section} 정차 {sim.SectionStops}회",
                $"연료 수지 {(net >= 0 ? "+" : "")}{net:0.00}/분 · 현재 속도 기준 역 간격 약 {avgMin:0.0}분");
            return true;
        }

        return false;
    }

    private static int CountCollectedMaterialsForSection(GameSession session)
    {
        var req = session.Story.GetChapterForSection(session.Simulation.Section)?.Emotion?.RequiredMaterials;
        if (req is null || req.Count == 0)
            return session.Story.CollectedMaterials.Count;

        int count = 0;
        for (int i = 0; i < req.Count; i++)
        {
            if (session.Story.CollectedMaterials.Contains(req[i]))
                count++;
        }
        return count;
    }
}
