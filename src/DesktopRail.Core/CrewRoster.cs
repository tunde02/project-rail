namespace DesktopRail.Core;

/// <summary>TrainSimulation의 승무원 목록과 배치 규칙(칸 목록은 TrainSimulation과 공유하며, StateMutated 발행은 TrainSimulation이 맡는다).</summary>
internal sealed class CrewRoster
{
    private readonly IReadOnlyDictionary<ZoneType, List<TrainCar>> _cars;
    private readonly List<CrewMember> _members = new();

    public CrewRoster(IReadOnlyDictionary<ZoneType, List<TrainCar>> cars)
    {
        _cars = cars;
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
    /// 오너 결정 2: 첫 사연 승무원(비용 0G)은 autoAssignIfFree=true일 때 추천 슬롯에 즉시 무료 배치(IsPlacementSettled=true)한다.
    /// </summary>
    public bool AddCrew(string id, string name, CrewKind kind, bool autoAssignIfFree, ref double coins, out bool assigned)
    {
        assigned = false;
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (_members.Any(c => string.Equals(c.Id, id, StringComparison.Ordinal))) return false;

        var member = new CrewMember(id, name, kind);
        _members.Add(member);

        if (autoAssignIfFree && kind == CrewKind.Story && NextStoryCrewPlacementCost <= 0.0)
        {
            if (SuggestSlot(CrewKind.Story) is { } slot)
                assigned = TryAssign(id, slot.Zone, slot.CarIndex, ref coins) == CrewAssignResult.Success;
        }
        return true;
    }

    /// <summary>승무원을 지정 칸에 배치(또는 재배치)한다. 최초 배치 시 IsPlacementSettled=true로 고정(M2, L-2). 유료 배치 비용은 coins에서 차감한다.</summary>
    public CrewAssignResult TryAssign(string crewId, ZoneType zone, int carIndex, ref double coins)
    {
        var member = _members.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null) return CrewAssignResult.NotFound;

        var carList = _cars[zone];
        if (carIndex < 0 || carIndex >= carList.Count) return CrewAssignResult.InvalidCar;
        if (member.AssignedZone == zone && member.AssignedCarIndex == carIndex)
            return CrewAssignResult.AlreadyAssignedHere;

        int maxPerCar = member.Kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
        int currentInCar = _members.Count(c => c != member && c.Kind == member.Kind && c.AssignedZone == zone && c.AssignedCarIndex == carIndex);
        if (currentInCar >= maxPerCar) return CrewAssignResult.CarSlotFull;

        if (member.Kind == CrewKind.Story && !member.IsPlacementSettled)
        {
            double cost = NextStoryCrewPlacementCost;
            if (cost > 0.0 && coins + 1e-9 < cost)
                return CrewAssignResult.InsufficientCoins;
            coins = Math.Max(0.0, coins - cost);
            member.IsPlacementSettled = true;
        }

        member.AssignedZone = zone;
        member.AssignedCarIndex = carIndex;
        RecalculateCarCrewCounts();
        return CrewAssignResult.Success;
    }

    /// <summary>승무원을 칸에서 내려 대기 상태로 돌린다(IsPlacementSettled 유지, 비용 환불 없음).</summary>
    public bool Unassign(string crewId)
    {
        var member = _members.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null || !member.IsAssigned) return false;

        member.AssignedZone = null;
        member.AssignedCarIndex = null;
        RecalculateCarCrewCounts();
        return true;
    }

    /// <summary>GDD 4.4.6 우선순위(기관실 → 여관 → 공방 → 연료실, 승무원 적은 구역·앞 칸)로 추천 슬롯 반환.</summary>
    public (ZoneType Zone, int CarIndex)? SuggestSlot(CrewKind kind)
    {
        int maxPerCar = kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
        ZoneType? bestZone = null;
        int bestZoneTotal = int.MaxValue;

        foreach (var zone in EconomyRules.DefaultCrewZoneOrder)
        {
            var cars = _cars[zone];
            bool hasOpen = cars.Any(c => (kind == CrewKind.Story ? c.StoryCrew : c.GeneralCrew) < maxPerCar);
            if (!hasOpen) continue;

            int total = cars.Sum(c => kind == CrewKind.Story ? c.StoryCrew : c.GeneralCrew);
            if (total < bestZoneTotal)
            {
                bestZoneTotal = total;
                bestZone = zone;
            }
        }

        if (bestZone is not { } z) return null;
        var list = _cars[z];
        int bestIdx = -1;
        int bestCarCount = int.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            int count = kind == CrewKind.Story ? list[i].StoryCrew : list[i].GeneralCrew;
            if (count < maxPerCar && count < bestCarCount)
            {
                bestCarCount = count;
                bestIdx = i;
            }
        }
        return bestIdx >= 0 ? (z, bestIdx) : null;
    }

    internal void RecalculateCarCrewCounts()
    {
        foreach (var list in _cars.Values)
        {
            foreach (var car in list)
            {
                car.StoryCrew = 0;
                car.GeneralCrew = 0;
            }
        }

        foreach (var member in _members)
        {
            if (member.AssignedZone is not { } z || member.AssignedCarIndex is not { } idx) continue;
            var list = _cars[z];
            if (idx < 0 || idx >= list.Count) continue;
            if (member.Kind == CrewKind.Story) list[idx].StoryCrew++;
            else list[idx].GeneralCrew++;
        }
    }
}
