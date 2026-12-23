namespace DesktopRail.Core;

internal sealed class CrewRoster
{
    private readonly IReadOnlyDictionary<ZoneType, ZoneState> _zones;
    private readonly List<CrewMember> _members = new();

    public CrewRoster(IReadOnlyDictionary<ZoneType, ZoneState> zones)
    {
        _zones = zones;
    }

    public IReadOnlyList<CrewMember> Members => _members;

     public int SettledStoryCrewCount => _members.Count(c => c.Kind == CrewKind.Story && c.IsPlacementSettled);

     public double NextStoryCrewPlacementCost => EconomyRules.CrewPlacementCost(SettledStoryCrewCount);

     internal void AddRestored(CrewMember member) => _members.Add(member);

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

     public bool Unassign(string crewId)
    {
        var member = _members.FirstOrDefault(c => string.Equals(c.Id, crewId, StringComparison.Ordinal));
        if (member is null || !member.IsAssigned) return false;

        member.AssignedZone = null;
        RecalculateZoneCrewCounts();
        return true;
    }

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
