namespace DesktopRail.Core;

/// <summary>TrainSimulation 상태와 TrainStateSnapshot 사이의 변환(캡처와 손상 값 보정 복원).</summary>
internal static class TrainSnapshotMapper
{
    internal static TrainStateSnapshot Capture(TrainSimulation sim)
    {
        var cars = new List<TrainCarSnapshot>();
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            foreach (var car in sim._cars[zone])
                cars.Add(new TrainCarSnapshot(zone, car.Level));
        }

        var crew = sim.Roster.Members.Select(c => new CrewMemberSnapshot(
            c.Id, c.Name, c.Kind, c.IsPlacementSettled, c.AssignedZone, c.AssignedCarIndex)).ToList();

        return new TrainStateSnapshot
        {
            Section = sim.Section,
            MaxUnlockedSection = sim.MaxUnlockedSection,
            CurrentStationIndex = sim.CurrentStationIndex,
            IsFirstStop = sim.IsFirstStop,
            TotalStops = sim.TotalStops,
            SectionStops = sim.SectionStops,
            StallCount = sim.StallCount,
            Coins = SnapshotJson.SanitizeNonNegative(sim.Coins),
            Gears = SnapshotJson.SanitizeNonNegative(sim.Gears),
            FuelTank = SnapshotJson.SanitizeNonNegative(sim.FuelTank),
            SurplusFuel = SnapshotJson.SanitizeNonNegative(sim.SurplusFuel),
            DistanceProgress = SnapshotJson.SanitizeNonNegative(sim.DistanceProgress),
            MotionState = sim.MotionState,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(sim.DwellRemainingSeconds),
            StayOnNextStation = sim.StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(sim.ElapsedSeconds),
            InnBuffWeightedSum = SnapshotJson.SanitizeNonNegative(sim._innBuffWeightedSum),
            InnBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(sim._innBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(sim.PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(sim.PendingOfflineGears),
            PendingOfflineSeconds = SnapshotJson.SanitizeNonNegative(sim.PendingOfflineSeconds),
            Cars = cars,
            Crew = crew,
            LastArrival = sim.LastArrival,
        };
    }

    /// <summary>스냅샷으로부터 새 TrainSimulation을 안전하게 복원한다(경계·손상 값 보정 포함).</summary>
    internal static TrainSimulation FromSnapshot(TrainStateSnapshot snapshot)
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
            DistanceProgress = SnapshotJson.SanitizeNonNegative(snapshot.DistanceProgress),
            MotionState = Enum.IsDefined(snapshot.MotionState) ? snapshot.MotionState : TrainMotionState.Running,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(snapshot.DwellRemainingSeconds),
            StayOnNextStation = snapshot.StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.ElapsedSeconds),
            _innBuffWeightedSum = SnapshotJson.SanitizeNonNegative(snapshot.InnBuffWeightedSum),
            _innBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(snapshot.InnBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineGears),
            PendingOfflineSeconds = Math.Min(EconomyRules.OfflineMaxSeconds, SnapshotJson.SanitizeNonNegative(snapshot.PendingOfflineSeconds)),
            LastArrival = snapshot.LastArrival,
        };

        int stationCount = EconomyRules.SectionStationCounts[section];
        sim.CurrentStationIndex = ((snapshot.CurrentStationIndex % stationCount) + stationCount) % stationCount;

        // 칸 복원 (4대 구역 각 최소 1칸, 기관실 정확히 1칸, 레벨 상한 클램프)
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
            sim._cars[zone].Clear();

        if (snapshot.Cars is not null)
        {
            foreach (var c in snapshot.Cars)
            {
                if (c is null || !Enum.IsDefined(c.Zone)) continue;
                var list = sim._cars[c.Zone];
                if (c.Zone == ZoneType.Engine && list.Count >= 1) continue;
                int maxCars = EconomyRules.MaxCars(c.Zone, maxUnlocked);
                if (list.Count >= maxCars) continue;
                int maxLv = EconomyRules.MaxLevel(c.Zone, maxUnlocked);
                list.Add(new TrainCar(c.Zone, Math.Clamp(c.Level, 1, maxLv)));
            }
        }
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            if (sim._cars[zone].Count == 0)
                sim._cars[zone].Add(new TrainCar(zone, 1));
        }

        // 승무원 복원 (null/중복 ID 제외, 범위·슬롯 초과 배치는 미배치로 안전 강등)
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

                if (c.AssignedZone is { } az && Enum.IsDefined(az) && c.AssignedCarIndex is { } ai)
                {
                    var carList = sim._cars[az];
                    int maxPerCar = kind == CrewKind.Story ? EconomyRules.MaxStoryCrewPerCar : EconomyRules.MaxGeneralCrewPerCar;
                    int existingInCar = sim.Roster.Members.Count(x => x.Kind == kind && x.AssignedZone == az && x.AssignedCarIndex == ai);
                    if (ai >= 0 && ai < carList.Count && existingInCar < maxPerCar)
                    {
                        member.AssignedZone = az;
                        member.AssignedCarIndex = ai;
                    }
                }

                sim.Roster.AddRestored(member);
            }
        }

        sim.Roster.RecalculateCarCrewCounts();
        sim.FuelTank = Math.Clamp(SnapshotJson.SanitizeNonNegative(snapshot.FuelTank), 0.0, sim.TankCapacity);
        return sim;
    }
}
