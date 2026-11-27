namespace DesktopRail.Core;

/// <summary>TrainSimulation의 승무원 목록과 구역 단위 배치 규칙(구역 상태는 TrainSimulation과 공유하며, StateMutated 발행은 TrainSimulation이 맡는다).</summary>
internal sealed class CrewRoster
{
    private readonly IReadOnlyDictionary<ZoneType, ZoneState> _zones;
    private readonly List<CrewMember> _members = new();

    public CrewRoster(IReadOnlyDictionary<ZoneType, ZoneState> zones)
    {
        _zones = zones;
    }

    public IReadOnlyList<CrewMember> Members => _members;

    /// <summary>배치 정산 완료된 사연 승무원 수(무료 첫 승무원 포함, M2).</summary>
    public int SettledStoryCrewCount => _members.Count(c => c.Kind == CrewKind.Story && c.IsPlacementSettled);

    /// <summary>다음 사연 승무원 최초 배치 비용(첫 승무원 0G, 2번째 160G, 3번째 256G).</summary>
    public double NextStoryCrewPlacementCost => EconomyRules.CrewPlacementCost(SettledStoryCrewCount);

    /// <summary>스냅샷 복원용: 검증 없이 승무원을 목록에 넣는다.</summary>
    internal void AddRestored(CrewMember member) => _members.Add(member);

    /// <summary>
    /// 승무원을 합류시킨다(중복 ID 차단). assigned는 무료 자동 배치가 성공했는지(성공 시 TryAssign이 coins를 갱신한다).
    /// 2026-11-28 오너 결정: 승무원 배치는 전면 무료(0G)이며, 합류 시 선호 구역(빈 자리 없으면 추천 구역)에 즉시 자동 배치한다.
    /// </summary>
    public bool AddCrew(
        string id,
        string name,
        CrewKind kind,
        bool autoAssignIfFree,
        ref double coins,
        out bool assigned,
        ZoneType? preferredZone = null)
    {
        assigned = false;
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (_members.Any(c => string.Equals(c.Id, id, StringComparison.Ordinal))) return false;

        var member = new CrewMember(id, name, kind);
        _members.Add(member);

        if (autoAssignIfFree && kind == CrewKind.Story && NextStoryCrewPlacementCost <= 0.0)
        {
            if (preferredZone is { } pref && TryAssign(id, pref, ref coins) == CrewAssignResult.Success)
            {
                assigned = true;
            }
            else if (SuggestZone(CrewKind.Story) is { } fallbackZone)
            {
                assigned = TryAssign(id, fallbackZone, ref coins) == CrewAssignResult.Success;
            }
        }
        return true;
    }

    /// <summary>승무원을 지정 구역에 배치(또는 재배치)한다. 최초 배치 시 IsPlacementSettled=true로 고정(M2, L-2). 유료 배치 비용은 coins에서 차감한다.</summary>
    public CrewAssignResult TryAssign(string crewId, ZoneType zone, ref double coins)
    {
        var member = _members.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null) return CrewAssignResult.NotFound;

        if (!Enum.IsDefined(zone) || !_zones.TryGetValue(zone, out var zoneState))
            return CrewAssignResult.InvalidZone;
        if (member.AssignedZone == zone)
            return CrewAssignResult.AlreadyAssignedHere;

        int capacity = member.Kind == CrewKind.Story ? zoneState.StoryCrewCapacity : zoneState.GeneralCrewCapacity;
        int currentInZone = _members.Count(c => c != member && c.Kind == member.Kind && c.AssignedZone == zone);
        if (currentInZone >= capacity) return CrewAssignResult.ZoneSlotFull;

        if (member.Kind == CrewKind.Story && !member.IsPlacementSettled)
        {
            double cost = NextStoryCrewPlacementCost;
            if (cost > 0.0 && coins + 1e-9 < cost)
                return CrewAssignResult.InsufficientCoins;
            coins = Math.Max(0.0, coins - cost);
            member.IsPlacementSettled = true;
        }

        member.AssignedZone = zone;
        RecalculateZoneCrewCounts();
        return CrewAssignResult.Success;
    }

    /// <summary>승무원을 구역에서 내려 대기 상태로 돌린다(IsPlacementSettled 유지, 비용 환불 없음).</summary>
    public bool Unassign(string crewId)
    {
        var member = _members.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null || !member.IsAssigned) return false;

        member.AssignedZone = null;
        RecalculateZoneCrewCounts();
        return true;
    }

    /// <summary>GDD 4.4.6 우선순위(기관실 → 여관 → 공방 → 연료실, 승무원 적은 구역)로 추천 구역 반환.</summary>
    public ZoneType? SuggestZone(CrewKind kind)
    {
        ZoneType? bestZone = null;
        int bestZoneTotal = int.MaxValue;

        foreach (var zone in EconomyRules.DefaultCrewZoneOrder)
        {
            var zs = _zones[zone];
            int count = kind == CrewKind.Story ? zs.StoryCrew : zs.GeneralCrew;
            int cap = kind == CrewKind.Story ? zs.StoryCrewCapacity : zs.GeneralCrewCapacity;
            if (count >= cap) continue;

            if (count < bestZoneTotal)
            {
                bestZoneTotal = count;
                bestZone = zone;
            }
        }

        return bestZone;
    }

    internal void RecalculateZoneCrewCounts()
    {
        foreach (var zs in _zones.Values)
        {
            zs.StoryCrew = 0;
            zs.GeneralCrew = 0;
        }

        foreach (var member in _members)
        {
            if (member.AssignedZone is not { } z || !_zones.TryGetValue(z, out var zs)) continue;
            if (member.Kind == CrewKind.Story) zs.StoryCrew++;
            else zs.GeneralCrew++;
        }
    }
}
