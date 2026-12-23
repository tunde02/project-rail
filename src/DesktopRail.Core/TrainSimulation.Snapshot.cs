namespace DesktopRail.Core;

public sealed partial class TrainSimulation
{
     public TrainStateSnapshot CaptureSnapshot()
    {
        var zones = new List<ZoneSnapshot>();
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            var zs = _zones[zone];
            zones.Add(new ZoneSnapshot(zone, zs.Level, zs.Cabins));
        }

        var crew = _roster.Members.Select(c => new CrewMemberSnapshot(
            c.Id, c.Name, c.Kind, c.IsPlacementSettled, c.AssignedZone)).ToList();

        return new TrainStateSnapshot
        {
            Section = Section,
            MaxUnlockedSection = MaxUnlockedSection,
            CurrentStationIndex = CurrentStationIndex,
            IsFirstStop = IsFirstStop,
            TotalStops = TotalStops,
            SectionStops = SectionStops,
            StallCount = StallCount,
            Coins = SnapshotJson.SanitizeNonNegative(Coins),
            Gears = SnapshotJson.SanitizeNonNegative(Gears),
            FuelTank = SnapshotJson.SanitizeNonNegative(FuelTank),
            SurplusFuel = SnapshotJson.SanitizeNonNegative(SurplusFuel),
            SurplusGears = SnapshotJson.SanitizeNonNegative(SurplusGears),
            DistanceProgress = SnapshotJson.SanitizeNonNegative(DistanceProgress),
            MotionState = MotionState,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(DwellRemainingSeconds),
            StayOnNextStation = StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(ElapsedSeconds),
            InnBuffWeightedSum = SnapshotJson.SanitizeNonNegative(_innBuffWeightedSum),
            InnBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(_innBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(PendingOfflineGears),
            PendingOfflineCoins = SnapshotJson.SanitizeNonNegative(PendingOfflineCoins),
            PendingOfflineSeconds = SnapshotJson.SanitizeNonNegative(PendingOfflineSeconds),
            Zones = zones,
            QueuedCabinZones = _queuedCabinZones.ToList(),
            Crew = crew,
            LastArrival = LastArrival,
            TotalDistanceUnits = SnapshotJson.SanitizeNonNegative(TotalDistanceUnits),
            StallElapsedSeconds = SnapshotJson.SanitizeNonNegative(StallElapsedSeconds),
            CurrentStallReason = CurrentStallReason,
            OverloadRemainingSeconds = SnapshotJson.SanitizeNonNegative(OverloadRemainingSeconds),
            PendingTunedWeather = PendingTunedWeather,
        };
    }

     public static TrainSimulation FromSnapshot(TrainStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        int maxSecIndex = EconomyRules.SectionDistances.Length - 1;
        int maxUnlocked = Math.Clamp(Math.Max(snapshot.MaxUnlockedSection, snapshot.Section), 0, maxSecIndex);
        int section = Math.Clamp(snapshot.Section, 0, maxUnlocked);

        var sim = new TrainSimulation(section)
        {
            MaxUnlockedSection = maxUnlocked,
            IsFirstStop = snapshot.IsFirstStop,
            TotalStops = Math.Max(0, snapshot.TotalStops),
            SectionStops = Math.Max(0, snapshot.SectionStops),
            StallCount = Math.Max(0, snapshot.StallCount),
            Coins = SnapshotJson.SanitizeNonNegative(snapshot.Coins),
            Gears = SnapshotJson.SanitizeNonNegative(snapshot.Gears),
            SurplusFuel = SnapshotJson.SanitizeNonNegative(snapshot.SurplusFuel),
            SurplusGears = SnapshotJson.SanitizeNonNegative(snapshot.SurplusGears),
            DistanceProgress = SnapshotJson.SanitizeNonNegative(snapshot.DistanceProgress),
            MotionState = Enum.IsDefined(snapshot.MotionState) ? snapshot.MotionState : TrainMotionState.Running,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(snapshot.DwellRemainingSeconds),
            StayOnNextStation = snapshot.StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.ElapsedSeconds),
            _innBuffWeightedSum = SnapshotJson.SanitizeNonNegative(snapshot.InnBuffWeightedSum),
            _innBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.InnBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineGears),
            PendingOfflineCoins = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineCoins),
            PendingOfflineSeconds = Math.Min(EconomyRules.OfflineMaxSeconds, SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineSeconds)),
            LastArrival = snapshot.LastArrival,
            TotalDistanceUnits = SnapshotJson.SanitizeNonNegative(snapshot.TotalDistanceUnits),
            StallElapsedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.StallElapsedSeconds),
            CurrentStallReason = Enum.IsDefined(snapshot.CurrentStallReason) ? snapshot.CurrentStallReason : StallReason.None,
            OverloadRemainingSeconds = SnapshotJson.SanitizeNonNegative(snapshot.OverloadRemainingSeconds),
            PendingTunedWeather = snapshot.PendingTunedWeather is { } ptw && Enum.IsDefined(ptw) && ptw != DesktopRail.Core.Companion.WeatherKind.Clear ? ptw : null,
        };

        int stationCount = EconomyRules.SectionStationCounts[section];
        sim.CurrentStationIndex = ((snapshot.CurrentStationIndex % stationCount) + stationCount) % stationCount;

             if (snapshot.Zones is not null)
        {
            foreach (var z in snapshot.Zones)
            {
                if (z is null || !Enum.IsDefined(z.Zone)) continue;
                int maxLv = EconomyRules.MaxLevel(z.Zone, maxUnlocked);
                int maxCabins = EconomyRules.MaxCabins(z.Zone, maxUnlocked);
                var zs = sim._zones[z.Zone];
                zs.Level = Math.Clamp(z.Level, 1, maxLv);
                zs.Cabins = z.Zone == ZoneType.Engine ? 1 : Math.Clamp(z.Cabins, 1, maxCabins);
            }
        }

        if (snapshot.QueuedCabinZones is not null)
        {
            foreach (var qz in snapshot.QueuedCabinZones)
            {
                if (Enum.IsDefined(qz) && qz != ZoneType.Engine && sim._zones[qz].Cabins < EconomyRules.MaxCabins(qz, maxUnlocked))
                    sim._queuedCabinZones.Add(qz);
            }
        }

             var seenCrew = new HashSet<string>(StringComparer.Ordinal);
        if (snapshot.Crew is not null)
        {
            foreach (var c in snapshot.Crew)
            {
                if (c is null || string.IsNullOrWhiteSpace(c.Id) || !seenCrew.Add(c.Id)) continue;
                var kind = Enum.IsDefined(c.Kind) ? c.Kind : CrewKind.Story;
                var member = new CrewMember(c.Id, c.Name, kind)
                {
                    IsPlacementSettled = c.IsPlacementSettled,
                };

                if (c.AssignedZone is { } az && Enum.IsDefined(az))
                {
                    var zs = sim._zones[az];
                    int cap = kind == CrewKind.Story ? zs.StoryCrewCapacity : zs.GeneralCrewCapacity;
                    int existingInZone = sim._roster.Members.Count(x => x.Kind == kind && x.AssignedZone == az);
                    if (existingInZone < cap)
                        member.AssignedZone = az;
                }

                sim._roster.AddRestored(member);
            }
        }

             if (sim.PendingTunedWeather is null || sim.OverloadRemainingSeconds <= 0.0)
        {
            sim.PendingTunedWeather = null;
            sim.OverloadRemainingSeconds = 0.0;
        }
        else
        {
            sim.OverloadRemainingSeconds = Math.Min(sim.OverloadRemainingSeconds, DesktopRail.Core.Companion.WeatherTunerCatalog.WarmupSeconds);
        }

        sim._roster.RecalculateZoneCrewCounts();
                       double savedFuel = SnapshotJson.SanitizeNonNegative(snapshot.FuelTank);
        double tankCap = sim.TankCapacity;
        sim.FuelTank = Math.Min(savedFuel, tankCap);
        if (savedFuel > tankCap)
            sim.SurplusFuel += savedFuel - tankCap;
        return sim;
    }
}
