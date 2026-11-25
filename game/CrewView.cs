using System;
using System.Collections.Generic;
using System.Linq;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 승무원 관리 뷰(docs/PHASE3_TECH.md 1.2·2.3·4.1절).
/// 합류 승무원 목록, 최초 배치(1번째 무료 0G / 2번째~ 유료) 및 무료 재배치, 구역별 효과를
/// 55% 확장 패널 안에서 관리한다.
/// </summary>
public sealed class CrewView
{
    private readonly List<(Rect2 Rect, string CrewId)> _crewHitboxes = new();
    private readonly List<(Rect2 Rect, ZoneType Zone, int CarIndex)> _assignHitboxes = new();
    private Rect2 _summaryBarRect;
    private Rect2 _leftAreaRect;
    private Rect2 _rightAreaRect;
    private Rect2 _detailRect;
    private Rect2 _autoAssignBtnRect;
    private Rect2 _unassignBtnRect;
    private Rect2 _listViewportRect;
    private Rect2 _zonesViewportRect;

    private string? _selectedCrewId;
    private float _listScrollY;
    private float _zonesScrollY;
    private string? _feedbackText;
    private double _feedbackUntil;

    // L-E: 승무원 요약 줄바꿈 캐시
    private string? _cachedSummaryKey;
    private float _cachedSummaryMaxW;
    private int _cachedSummaryFontSize;
    private List<string> _cachedSummaryLines = new();

    /// <summary>
    /// L-H: 레이아웃과 히트박스를 Draw 이전에 독립 계산해 탭 전환 직후 첫 클릭에도 정확한 히트박스를 보장한다.
    /// </summary>
    public void UpdateLayout(Rect2 panelRect, TrainSimulation sim, float scale)
    {
        float pad = 12f * scale;
        float contentTop = panelRect.Position.Y + 42f * scale;
        float contentW = panelRect.Size.X - pad * 2f;

        float barH = 30f * scale;
        _summaryBarRect = new Rect2(panelRect.Position.X + pad, contentTop, contentW, barH);

        float bodyTop = _summaryBarRect.End.Y + 8f * scale;
        float feedbackReserve = 20f * scale;
        float bodyH = Mathf.Max(80f * scale, panelRect.End.Y - bodyTop - pad - feedbackReserve);
        float splitGap = 10f * scale;
        float leftW = Mathf.Round((contentW - splitGap) * 0.38f);
        float rightW = contentW - splitGap - leftW;

        _leftAreaRect = new Rect2(panelRect.Position.X + pad, bodyTop, leftW, bodyH);
        _rightAreaRect = new Rect2(_leftAreaRect.End.X + splitGap, bodyTop, rightW, bodyH);

        _listViewportRect = _leftAreaRect;
        _crewHitboxes.Clear();

        var selected = ResolveSelectedCrew(sim);

        // 좌측 승무원 목록 히트박스
        if (sim.Crew.Count == 0)
        {
            _listScrollY = 0f;
        }
        else
        {
            float lPad = 6f * scale;
            float itemH = 54f * scale;
            float gap = 5f * scale;
            float totalH = lPad * 2f + sim.Crew.Count * (itemH + gap) - gap;
            float maxScroll = Mathf.Max(0f, totalH - _leftAreaRect.Size.Y);
            _listScrollY = Mathf.Clamp(_listScrollY, 0f, maxScroll);

            float y = _leftAreaRect.Position.Y + lPad - _listScrollY;
            for (int c = 0; c < sim.Crew.Count; c++)
            {
                var member = sim.Crew[c];
                var card = new Rect2(_leftAreaRect.Position.X + lPad, y, _leftAreaRect.Size.X - lPad * 2f, itemH);
                y += itemH + gap;

                if (card.End.Y < _leftAreaRect.Position.Y + 2f || card.Position.Y > _leftAreaRect.End.Y - 2f)
                    continue;

                var vis = card.Intersection(_leftAreaRect);
                if (vis.Size.Y >= 12f * scale)
                    _crewHitboxes.Add((vis, member.Id));
            }
        }

        // 우측 상단 상세 카드 & 버튼 히트박스
        float detailH = 74f * scale;
        _detailRect = new Rect2(_rightAreaRect.Position.X, _rightAreaRect.Position.Y, _rightAreaRect.Size.X, detailH);
        _autoAssignBtnRect = new Rect2();
        _unassignBtnRect = new Rect2();

        if (selected is not null)
        {
            float btnY = _detailRect.Position.Y + 8f * scale;
            float btnH = 24f * scale;
            float autoW = 104f * scale;
            _autoAssignBtnRect = new Rect2(_detailRect.End.X - autoW - 8f * scale, btnY, autoW, btnH);
            if (selected.IsAssigned)
            {
                float unW = 72f * scale;
                _unassignBtnRect = new Rect2(_autoAssignBtnRect.Position.X - unW - 6f * scale, btnY, unW, btnH);
            }
        }

        // 우측 하단 구역별 배치 보드 히트박스
        _zonesViewportRect = new Rect2(_rightAreaRect.Position.X, _detailRect.End.Y + 6f * scale,
            _rightAreaRect.Size.X, Mathf.Max(50f * scale, _rightAreaRect.End.Y - _detailRect.End.Y - 6f * scale));
        _assignHitboxes.Clear();

        float zPad = 8f * scale;
        float headerH = 20f * scale;
        float carRowH = 28f * scale;
        float rowGap = 4f * scale;
        float zoneGap = 8f * scale;

        float totalZonesH = zPad * 2f;
        for (int z = 0; z < EconomyRules.DefaultCrewZoneOrder.Length; z++)
        {
            int count = sim.CarsOf(EconomyRules.DefaultCrewZoneOrder[z]).Count;
            totalZonesH += headerH + count * (carRowH + rowGap) + zoneGap;
        }
        float maxZonesScroll = Mathf.Max(0f, totalZonesH - _zonesViewportRect.Size.Y);
        _zonesScrollY = Mathf.Clamp(_zonesScrollY, 0f, maxZonesScroll);

        if (selected is null) return;

        float cy = _zonesViewportRect.Position.Y + zPad - _zonesScrollY;
        float rowW = _zonesViewportRect.Size.X - zPad * 2f;
        for (int z = 0; z < EconomyRules.DefaultCrewZoneOrder.Length; z++)
        {
            var zone = EconomyRules.DefaultCrewZoneOrder[z];
            cy += headerH;
            var cars = sim.CarsOf(zone);
            for (int i = 0; i < cars.Count; i++)
            {
                var rowRect = new Rect2(_zonesViewportRect.Position.X + zPad, cy, rowW, carRowH);
                cy += carRowH + rowGap;

                if (rowRect.End.Y < _zonesViewportRect.Position.Y + 2f || rowRect.Position.Y > _zonesViewportRect.End.Y - 2f)
                    continue;
                if (rowRect.Position.Y < _zonesViewportRect.Position.Y - 3f * scale || rowRect.End.Y > _zonesViewportRect.End.Y + 3f * scale)
                    continue;

                bool alreadyHere = selected.AssignedZone == zone && selected.AssignedCarIndex == i;
                int maxSlots = selected.Kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
                int othersHere = CountOtherCrewInSlot(sim.Crew, selected, zone, i);
                if (!alreadyHere && othersHere < maxSlots)
                {
                    float btnW = 92f * scale;
                    float btnH = 20f * scale;
                    var btnRect = new Rect2(rowRect.End.X - btnW - 5f * scale, rowRect.Position.Y + 4f * scale, btnW, btnH);
                    _assignHitboxes.Add((btnRect.Intersection(_zonesViewportRect), zone, i));
                }
            }
            cy += zoneGap;
        }
    }

    public bool HandleInput(InputEvent e, Rect2 panelRect, GameSession session, double now, float scale)
    {
        if (!panelRect.HasPoint(GetMousePos(e)))
            return false;

        var sim = session.Simulation;
        UpdateLayout(panelRect, sim, scale);

        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                if (_listViewportRect.HasPoint(mb.Position))
                {
                    _listScrollY = Mathf.Max(0f, _listScrollY - 36f * scale);
                    return true;
                }
                if (_zonesViewportRect.HasPoint(mb.Position))
                {
                    _zonesScrollY = Mathf.Max(0f, _zonesScrollY - 36f * scale);
                    return true;
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                if (_listViewportRect.HasPoint(mb.Position))
                {
                    _listScrollY += 36f * scale;
                    return true;
                }
                if (_zonesViewportRect.HasPoint(mb.Position))
                {
                    _zonesScrollY += 36f * scale;
                    return true;
                }
            }
            else if (mb.ButtonIndex == MouseButton.Left)
            {
                for (int i = 0; i < _crewHitboxes.Count; i++)
                {
                    var (rect, crewId) = _crewHitboxes[i];
                    if (rect.HasPoint(mb.Position))
                    {
                        _selectedCrewId = crewId;
                        return true;
                    }
                }

                var selected = ResolveSelectedCrew(sim);
                if (selected is null) return false;

                if (_autoAssignBtnRect.Size.X > 1f && _autoAssignBtnRect.HasPoint(mb.Position))
                {
                    var slot = sim.SuggestCrewSlot(selected.Kind);
                    if (slot is null)
                    {
                        ShowFeedback("배치할 수 있는 빈 승무원 슬롯이 없습니다.", now);
                    }
                    else
                    {
                        TryAssignAndReport(sim, selected, slot.Value.Zone, slot.Value.CarIndex, now);
                    }
                    return true;
                }

                if (_unassignBtnRect.Size.X > 1f && _unassignBtnRect.HasPoint(mb.Position))
                {
                    if (sim.UnassignCrew(selected.Id))
                        ShowFeedback($"{selected.Name} 배치를 해제했습니다. (재배치는 무료입니다)", now);
                    return true;
                }

                for (int i = 0; i < _assignHitboxes.Count; i++)
                {
                    var (rect, zone, carIndex) = _assignHitboxes[i];
                    if (rect.HasPoint(mb.Position))
                    {
                        TryAssignAndReport(sim, selected, zone, carIndex, now);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private void TryAssignAndReport(TrainSimulation sim, CrewMember member, ZoneType zone, int carIndex, double now)
    {
        bool wasSettled = member.IsPlacementSettled;
        double cost = (!wasSettled && member.Kind == CrewKind.Story) ? sim.NextStoryCrewPlacementCost : 0.0;

        var res = sim.TryAssignCrew(member.Id, zone, carIndex);
        string dest = $"{UiStyle.ZoneName(zone)} #{carIndex + 1}";

        switch (res)
        {
            case CrewAssignResult.Success:
                string costNote = wasSettled
                    ? "무료 재배치 완료"
                    : cost <= 0.0
                        ? "첫 승무원 무료 배치 완료"
                        : $"{cost:0}G 정산 배치 완료 (이후 재배치 무료)";
                ShowFeedback($"{member.Name} → {dest} ({costNote})", now);
                break;
            case CrewAssignResult.AlreadyAssignedHere:
                ShowFeedback($"{member.Name}은(는) 이미 {dest}에 배치되어 있습니다.", now);
                break;
            case CrewAssignResult.CarSlotFull:
                ShowFeedback($"{dest}의 승무원 슬롯이 가득 찼습니다(최대 {EconomyRules.MaxStoryCrewPerCar}명).", now);
                break;
            case CrewAssignResult.InsufficientCoins:
                ShowFeedback($"금화가 부족합니다(최초 배치 비용 {cost:0}G, 보유 {sim.Coins:0}G).", now);
                break;
            default:
                ShowFeedback("배치에 실패했습니다.", now);
                break;
        }
    }

    public void Draw(CanvasItem canvas, Rect2 panelRect, GameSession session, double now, float scale)
    {
        var font = ThemeDB.FallbackFont;
        var sim = session.Simulation;
        var story = session.Story;

        UpdateLayout(panelRect, sim, scale);

        float pad = 12f * scale;
        float contentW = panelRect.Size.X - pad * 2f;

        // 1. 상단 승무원 요약 바
        canvas.DrawRect(_summaryBarRect, UiStyle.CardBg);
        canvas.DrawRect(_summaryBarRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        int assignedCount = 0;
        for (int i = 0; i < sim.Crew.Count; i++)
            if (sim.Crew[i].IsAssigned) assignedCount++;

        double nextCost = sim.NextStoryCrewPlacementCost;
        string costText = nextCost <= 0.0 ? "무료 (0G)" : $"{nextCost:0}G";
        string leftSummary = $"합류 {sim.Crew.Count}명 (배치 {assignedCount}명)  |  다음 최초 배치: {costText}  |  보유 {sim.Coins:0}G";
        string rightHint = "승무원 1명당 칸 산출 +20% · 최초 정산 후 재배치 무료";

        canvas.DrawString(font, new Vector2(_summaryBarRect.Position.X + 8f * scale, _summaryBarRect.Position.Y + 19f * scale),
            leftSummary, HorizontalAlignment.Left, _summaryBarRect.Size.X * 0.62f, Mathf.RoundToInt(10f * scale), UiStyle.TextPrimary);
        canvas.DrawString(font, new Vector2(_summaryBarRect.Position.X + _summaryBarRect.Size.X * 0.52f, _summaryBarRect.Position.Y + 19f * scale),
            rightHint, HorizontalAlignment.Right, _summaryBarRect.Size.X * 0.48f - 8f * scale, Mathf.RoundToInt(9f * scale), UiStyle.TextSecondary);

        var selected = ResolveSelectedCrew(sim);
        DrawCrewList(canvas, _leftAreaRect, sim, story, selected, font, scale);
        DrawRightAssignmentPanel(canvas, _rightAreaRect, sim, story, selected, font, scale);

        // 하단 피드백 메시지
        if (_feedbackText is not null && now <= _feedbackUntil)
        {
            canvas.DrawString(font, new Vector2(panelRect.Position.X + pad, panelRect.End.Y - 8f * scale),
                _feedbackText, HorizontalAlignment.Left, contentW, Mathf.RoundToInt(10f * scale), UiStyle.BrassBright);
        }
        else
        {
            canvas.DrawString(font, new Vector2(panelRect.Position.X + pad, panelRect.End.Y - 8f * scale),
                "기관실(속도)·여관(좌석)·공방(톱니)·연료실(연료) 칸에 배치할 수 있습니다.",
                HorizontalAlignment.Left, contentW, Mathf.RoundToInt(9.2f * scale), UiStyle.TextMuted);
        }
    }

    private void DrawCrewList(CanvasItem canvas, Rect2 area, TrainSimulation sim, StoryEngine story, CrewMember? selected, Font font, float scale)
    {
        canvas.DrawRect(area, UiStyle.SubPanelBg);
        canvas.DrawRect(area, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        if (sim.Crew.Count == 0)
        {
            string[] emptyLines =
            {
                "아직 합류한 승무원이 없습니다.",
                "• 누적 운행 1시간: 퇴역 기관보조 '루카' 합류 (무료 즉시 배치)",
                "• 0구간 중간 전조(16정차): 차장 '클라라' 합류",
                "• 첫 감정 「기쁨」 해금: 조수 '마르타' 합류",
            };
            float cy = area.Position.Y + 22f * scale;
            int fontSize = Mathf.RoundToInt(9.5f * scale);
            for (int e = 0; e < emptyLines.Length; e++)
            {
                var wrapped = UiStyle.WrapText(font, emptyLines[e], fontSize, area.Size.X - 20f * scale);
                for (int w = 0; w < wrapped.Count; w++)
                {
                    canvas.DrawString(font, new Vector2(area.Position.X + 10f * scale, cy), wrapped[w],
                        HorizontalAlignment.Left, area.Size.X - 20f * scale, fontSize,
                        e == 0 ? UiStyle.TextSecondary : UiStyle.TextMuted);
                    cy += 16f * scale;
                }
                cy += 4f * scale;
            }
            return;
        }

        float pad = 6f * scale;
        float itemH = 54f * scale;
        float gap = 5f * scale;
        float y = area.Position.Y + pad - _listScrollY;

        for (int c = 0; c < sim.Crew.Count; c++)
        {
            var member = sim.Crew[c];
            var card = new Rect2(area.Position.X + pad, y, area.Size.X - pad * 2f, itemH);
            y += itemH + gap;

            if (card.End.Y < area.Position.Y + 2f || card.Position.Y > area.End.Y - 2f)
                continue;

            var vis = card.Intersection(area);
            if (vis.Size.Y < 12f * scale) continue;

            bool isSelected = selected is not null && string.Equals(selected.Id, member.Id, StringComparison.Ordinal);
            canvas.DrawRect(vis, isSelected ? UiStyle.CardSelectedBg : UiStyle.CardBg);
            canvas.DrawRect(vis, isSelected ? UiStyle.BrassBright : UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

            if (card.Position.Y >= area.Position.Y - 4f * scale && card.End.Y <= area.End.Y + 4f * scale)
            {
                var def = story.GetCrewDef(member.Id);
                string role = def?.Role ?? (member.Kind == CrewKind.Story ? "사연 승무원" : "일반 승무원");

                canvas.DrawString(font, new Vector2(card.Position.X + 10f * scale, card.Position.Y + 17f * scale),
                    member.Name, HorizontalAlignment.Left, card.Size.X - 20f * scale, Mathf.RoundToInt(11f * scale), UiStyle.TextPrimary);

                canvas.DrawString(font, new Vector2(card.Position.X + 10f * scale, card.Position.Y + 32f * scale),
                    role, HorizontalAlignment.Left, card.Size.X - 20f * scale, Mathf.RoundToInt(9f * scale), UiStyle.TextSecondary);

                string badge;
                Color badgeCol;
                if (member.IsAssigned && member.AssignedZone is { } z && member.AssignedCarIndex is { } idx)
                {
                    badge = $"● {UiStyle.ZoneName(z)} #{idx + 1} 배치 중 (+20%)";
                    badgeCol = UiStyle.SuccessMint;
                }
                else if (member.IsPlacementSettled)
                {
                    badge = "○ 대기 중 · 재배치 무료";
                    badgeCol = new Color(0.60f, 0.84f, 0.96f);
                }
                else
                {
                    double cost = sim.NextStoryCrewPlacementCost;
                    badge = cost <= 0.0 ? "○ 대기 중 · 최초 배치 무료" : $"○ 대기 중 · 최초 배치 {cost:0}G";
                    badgeCol = UiStyle.AlertAmber;
                }

                canvas.DrawString(font, new Vector2(card.Position.X + 10f * scale, card.Position.Y + 47f * scale),
                    badge, HorizontalAlignment.Left, card.Size.X - 20f * scale, Mathf.RoundToInt(9f * scale), badgeCol);
            }
        }
    }

    private void DrawRightAssignmentPanel(CanvasItem canvas, Rect2 area, TrainSimulation sim, StoryEngine story, CrewMember? selected, Font font, float scale)
    {
        canvas.DrawRect(_detailRect, UiStyle.CardBg);
        canvas.DrawRect(_detailRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        if (selected is not null)
        {
            var def = story.GetCrewDef(selected.Id);
            string prefText = def is not null ? $"선호 구역: {UiStyle.ZoneName(def.PreferredZone)}" : "전 구역 배치 가능";
            string settleText = selected.IsPlacementSettled
                ? "정산 완료 (무료 재배치)"
                : sim.NextStoryCrewPlacementCost <= 0.0
                    ? "최초 배치 무료 (0G)"
                    : $"최초 배치 {sim.NextStoryCrewPlacementCost:0}G";

            float btnAreaW = selected.IsAssigned ? 186f * scale : 108f * scale;
            float textMaxW = Mathf.Max(80f * scale, _detailRect.Size.X - btnAreaW - 22f * scale);

            canvas.DrawString(font, new Vector2(_detailRect.Position.X + 10f * scale, _detailRect.Position.Y + 18f * scale),
                $"{selected.Name}  —  {def?.Role ?? "열차 승무원"}",
                HorizontalAlignment.Left, textMaxW, Mathf.RoundToInt(11f * scale), UiStyle.BrassBright);

            canvas.DrawString(font, new Vector2(_detailRect.Position.X + 10f * scale, _detailRect.Position.Y + 34f * scale),
                $"{prefText}  |  {settleText}",
                HorizontalAlignment.Left, textMaxW, Mathf.RoundToInt(9.2f * scale), UiStyle.TextSecondary);

            if (!string.IsNullOrWhiteSpace(def?.Summary))
            {
                int sumFontSize = Mathf.RoundToInt(9f * scale);
                float sumMaxW = _detailRect.Size.X - 20f * scale;
                var sumLines = GetCachedSummaryLines(font, selected.Id, def.Summary, sumFontSize, sumMaxW);
                float sy = _detailRect.Position.Y + 51f * scale;
                for (int s = 0; s < sumLines.Count; s++)
                {
                    canvas.DrawString(font, new Vector2(_detailRect.Position.X + 10f * scale, sy), sumLines[s],
                        HorizontalAlignment.Left, sumMaxW, sumFontSize, UiStyle.TextMuted);
                    sy += 13f * scale;
                }
            }

            if (_autoAssignBtnRect.Size.X > 1f)
                UiStyle.DrawButton(canvas, _autoAssignBtnRect, "추천 칸 배치", enabled: true, highlighted: !selected.IsAssigned, scale, font, 9.2f);
            if (_unassignBtnRect.Size.X > 1f)
                UiStyle.DrawButton(canvas, _unassignBtnRect, "배치 해제", enabled: true, highlighted: false, scale, font, 9.2f);
        }
        else
        {
            canvas.DrawString(font, new Vector2(_detailRect.Position.X + 12f * scale, _detailRect.Position.Y + 26f * scale),
                "구역별 현재 승무원 효과 미리보기", HorizontalAlignment.Left, _detailRect.Size.X - 24f * scale,
                Mathf.RoundToInt(10.5f * scale), UiStyle.TextSecondary);
            canvas.DrawString(font, new Vector2(_detailRect.Position.X + 12f * scale, _detailRect.Position.Y + 46f * scale),
                "승무원이 합류하면 왼쪽 목록에서 선택해 아래 칸에 배치하거나 무료로 이동할 수 있습니다.",
                HorizontalAlignment.Left, _detailRect.Size.X - 24f * scale, Mathf.RoundToInt(9.2f * scale), UiStyle.TextMuted);
        }

        // 하단: 4대 구역별 칸 배치 보드
        canvas.DrawRect(_zonesViewportRect, UiStyle.SubPanelBg);
        canvas.DrawRect(_zonesViewportRect, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        float pad = 8f * scale;
        float headerH = 20f * scale;
        float carRowH = 28f * scale;
        float rowGap = 4f * scale;
        float zoneGap = 8f * scale;

        float cy = _zonesViewportRect.Position.Y + pad - _zonesScrollY;
        float rowW = _zonesViewportRect.Size.X - pad * 2f;

        for (int z = 0; z < EconomyRules.DefaultCrewZoneOrder.Length; z++)
        {
            var zone = EconomyRules.DefaultCrewZoneOrder[z];
            string effectSummary = FormatZoneEffectSummary(sim, zone);
            if (cy + 14f * scale >= _zonesViewportRect.Position.Y && cy <= _zonesViewportRect.End.Y - 4f * scale)
            {
                canvas.DrawString(font, new Vector2(_zonesViewportRect.Position.X + pad, cy + 13f * scale),
                    $"{UiStyle.ZoneName(zone)}  —  {effectSummary}",
                    HorizontalAlignment.Left, rowW, Mathf.RoundToInt(9.5f * scale), UiStyle.ZoneAccent(zone).Lightened(0.25f));
            }
            cy += headerH;

            var cars = sim.CarsOf(zone);
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                var rowRect = new Rect2(_zonesViewportRect.Position.X + pad, cy, rowW, carRowH);
                cy += carRowH + rowGap;

                if (rowRect.End.Y < _zonesViewportRect.Position.Y + 2f || rowRect.Position.Y > _zonesViewportRect.End.Y - 2f)
                    continue;

                var visRow = rowRect.Intersection(_zonesViewportRect);
                if (visRow.Size.Y < 10f * scale) continue;

                canvas.DrawRect(visRow, UiStyle.CardBg);
                canvas.DrawRect(visRow, new Color(UiStyle.ZoneAccent(zone).R, UiStyle.ZoneAccent(zone).G, UiStyle.ZoneAccent(zone).B, 0.45f),
                    filled: false, width: Mathf.Max(1f, scale));

                if (rowRect.Position.Y >= _zonesViewportRect.Position.Y - 3f * scale && rowRect.End.Y <= _zonesViewportRect.End.Y + 3f * scale)
                {
                    string crewNames = FormatAssignedCrewNames(sim.Crew, zone, i) ?? "빈 슬롯";
                    string carInfo = $"#{i + 1} Lv.{car.Level}  |  슬롯 {car.StoryCrew}/{EconomyRules.MaxStoryCrewPerCar} (×{car.CrewMultiplier:0.00})  |  {crewNames}";

                    float btnW = 92f * scale;
                    float btnH = 20f * scale;
                    var btnRect = new Rect2(rowRect.End.X - btnW - 5f * scale, rowRect.Position.Y + 4f * scale, btnW, btnH);

                    canvas.DrawString(font, new Vector2(rowRect.Position.X + 8f * scale, rowRect.Position.Y + 18f * scale),
                        carInfo, HorizontalAlignment.Left, Mathf.Max(40f * scale, btnRect.Position.X - rowRect.Position.X - 14f * scale),
                        Mathf.RoundToInt(9.2f * scale), UiStyle.TextPrimary);

                    if (selected is not null)
                    {
                        bool alreadyHere = selected.AssignedZone == zone && selected.AssignedCarIndex == i;
                        int maxSlots = selected.Kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
                        int othersHere = CountOtherCrewInSlot(sim.Crew, selected, zone, i);
                        bool full = othersHere >= maxSlots;

                        string btnLabel;
                        bool enabled;
                        bool highlighted = false;

                        if (alreadyHere)
                        {
                            btnLabel = "배치됨 ✓";
                            enabled = false;
                            highlighted = true;
                        }
                        else if (full)
                        {
                            btnLabel = "만석";
                            enabled = false;
                        }
                        else if (selected.IsPlacementSettled)
                        {
                            btnLabel = selected.IsAssigned ? "무료 이동" : "무료 배치";
                            enabled = true;
                        }
                        else
                        {
                            double cost = sim.NextStoryCrewPlacementCost;
                            btnLabel = cost <= 0.0 ? "무료 배치" : $"배치 ({cost:0}G)";
                            enabled = cost <= 0.0 || sim.Coins + 1e-9 >= cost;
                            highlighted = cost <= 0.0;
                        }

                        UiStyle.DrawButton(canvas, btnRect, btnLabel, enabled, highlighted, scale, font, 9f);
                    }
                }
            }

            cy += zoneGap;
        }
    }

    private List<string> GetCachedSummaryLines(Font font, string crewId, string summary, int fontSize, float maxWidth)
    {
        if (string.Equals(_cachedSummaryKey, crewId, StringComparison.Ordinal)
            && _cachedSummaryFontSize == fontSize
            && Mathf.Abs(_cachedSummaryMaxW - maxWidth) < 1f)
        {
            return _cachedSummaryLines;
        }

        _cachedSummaryKey = crewId;
        _cachedSummaryFontSize = fontSize;
        _cachedSummaryMaxW = maxWidth;
        _cachedSummaryLines = UiStyle.WrapText(font, summary, fontSize, maxWidth, maxLines: 2);
        return _cachedSummaryLines;
    }

    private static int CountOtherCrewInSlot(IReadOnlyList<CrewMember> crew, CrewMember selected, ZoneType zone, int carIndex)
    {
        int count = 0;
        for (int i = 0; i < crew.Count; i++)
        {
            var c = crew[i];
            if (c != selected && c.Kind == selected.Kind && c.AssignedZone == zone && c.AssignedCarIndex == carIndex)
                count++;
        }
        return count;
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
                sb ??= new System.Text.StringBuilder(first);
                sb.Append(", ").Append(cm.Name);
            }
        }
        return sb is not null ? sb.ToString() : first;
    }

    private CrewMember? ResolveSelectedCrew(TrainSimulation sim)
    {
        if (sim.Crew.Count == 0)
        {
            _selectedCrewId = null;
            return null;
        }
        if (_selectedCrewId is not null)
        {
            for (int i = 0; i < sim.Crew.Count; i++)
            {
                if (string.Equals(sim.Crew[i].Id, _selectedCrewId, StringComparison.Ordinal))
                    return sim.Crew[i];
            }
        }

        _selectedCrewId = sim.Crew[0].Id;
        return sim.Crew[0];
    }

    private static string FormatZoneEffectSummary(TrainSimulation sim, ZoneType zone)
    {
        if (zone == ZoneType.Inn)
        {
            double seats = 0.0;
            var innCars = sim.CarsOf(ZoneType.Inn);
            for (int i = 0; i < innCars.Count; i++)
                seats += EconomyRules.BaseSeats * EconomyRules.FacilityMultiplier(ZoneType.Inn, innCars[i].Level) * innCars[i].CrewMultiplier;
            return $"운임 좌석 +20%/명 (총 {seats:0.0}석)";
        }

        return zone switch
        {
            ZoneType.Engine => $"주행 속도 +20%/명 (기본 ×{sim.SpeedMultiplier(1.0):0.00})",
            ZoneType.Workshop => $"톱니 생산 +20%/명 (기본 {sim.GearProductionPerMin(1.0):0.00}/분)",
            ZoneType.Fuel => $"연료 생산 +20%/명 (기본 {sim.FuelProductionPerMin(1.0):0.00}/분)",
            _ => "+20%/명",
        };
    }

    private void ShowFeedback(string text, double now)
    {
        _feedbackText = text;
        _feedbackUntil = now + 3.2;
    }

    private static Vector2 GetMousePos(InputEvent e) => e switch
    {
        InputEventMouseButton mb => mb.Position,
        InputEventMouseMotion mm => mm.Position,
        _ => new Vector2(-1, -1),
    };
}
