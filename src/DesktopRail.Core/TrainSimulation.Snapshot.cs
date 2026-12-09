namespace DesktopRail.Core;

/// <summary>TrainSimulation 상태와 TrainStateSnapshot 사이의 변환(캡처와 손상 값 보정 복원).</summary>
public sealed partial class TrainSimulation
{
    /// <summary>현재 시뮬레이션 상태를 직렬화 가능한 스냅샷으로 캡처한다.</summary>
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

        // 구역 복원 (4대 구역 각 최소 1레벨·1선실, 기관실은 항상 1선실, 레벨·선실 상한 클램프)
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

        // 승무원 복원 (null/중복 ID 제외, 범위·자리 초과 배치는 미배치로 안전 강등)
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

        // 예열 상태는 (남은 초 > 0, 기상 있음)이 짝을 이룰 때만 살린다. 남은 초는 예열 길이(60초)를 넘지 않는다.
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
        // COMPANION_V2_TECH 2.1·8.2절 + 단위 ① 지시: 탱크 용량을 넘는 보유량은 버리지 않고 SurplusFuel로 옮겨 다음 역에서 판매한다.
        // 버전 조건을 두지 않는 이유: 단위 ①이 v3로 올린 뒤 단위 ②가 탱크를 8h→2h로 줄이므로, v3 세이브도 이관이 필요하다.
        // (이전에는 초과분을 잘라 버렸다. 정상 운행 세이브는 FuelTank ≤ TankCapacity라 동작 차이가 없다.)
        double savedFuel = SnapshotJson.SanitizeNonNegative(snapshot.FuelTank);
        double tankCap = sim.TankCapacity;
        sim.FuelTank = Math.Min(savedFuel, tankCap);
        if (savedFuel > tankCap)
            sim.SurplusFuel += savedFuel - tankCap;
        return sim;
    }
}
