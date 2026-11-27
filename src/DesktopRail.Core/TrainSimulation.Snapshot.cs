namespace DesktopRail.Core;

/// <summary>TrainSimulation 상태와 TrainStateSnapshot 사이의 변환(캡처와 손상 값 보정 복원).</summary>
public sealed partial class TrainSimulation
{
    /// <summary>현재 시뮬레이션 상태를 직렬화 가능한 스냅샷으로 캡처한다.</summary>
    public TrainStateSnapshot CaptureSnapshot()
    {
        var cars = new List<TrainCarSnapshot>();
        foreach (ZoneType zone in Enum.GetValues<ZoneType>())
        {
            foreach (var car in _cars[zone])
                cars.Add(new TrainCarSnapshot(zone, car.Level));
        }

        var crew = _roster.Members.Select(c => new CrewMemberSnapshot(
            c.Id, c.Name, c.Kind, c.IsPlacementSettled, c.AssignedZone, c.AssignedCarIndex)).ToList();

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
            DistanceProgress = SnapshotJson.SanitizeNonNegative(DistanceProgress),
            MotionState = MotionState,
            DwellRemainingSeconds = SnapshotJson.SanitizeNonNegative(DwellRemainingSeconds),
            StayOnNextStation = StayOnNextStation,
            ElapsedSeconds = SnapshotJson.SanitizeNonNegative(ElapsedSeconds),
            InnBuffWeightedSum = SnapshotJson.SanitizeNonNegative(_innBuffWeightedSum),
            InnBuffWeightedSeconds = SnapshotJson.SanitizeNonNegative(_innBuffWeightedSeconds),
            PendingOfflineFuel = SnapshotJson.SanitizeNonNegative(PendingOfflineFuel),
            PendingOfflineGears = SnapshotJson.SanitizeNonNegative(PendingOfflineGears),
            PendingOfflineSeconds = SnapshotJson.SanitizeNonNegative(PendingOfflineSeconds),
            Cars = cars,
            Crew = crew,
            LastArrival = LastArrival,
        };
    }

    /// <summary>스냅샷으로부터 새 TrainSimulation을 안전하게 복원한다(경계·손상 값 보정 포함).</summary>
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
                    int existingInCar = sim._roster.Members.Count(x => x.Kind == kind && x.AssignedZone == az && x.AssignedCarIndex == ai);
                    if (ai >= 0 && ai < carList.Count && existingInCar < maxPerCar)
                    {
                        member.AssignedZone = az;
                        member.AssignedCarIndex = ai;
                    }
                }

                sim._roster.AddRestored(member);
            }
        }

        sim._roster.RecalculateCarCrewCounts();
        sim.FuelTank = Math.Clamp(SnapshotJson.SanitizeNonNegative(snapshot.FuelTank), 0.0, sim.TankCapacity);
        return sim;
    }
}
