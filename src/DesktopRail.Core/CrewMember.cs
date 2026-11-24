namespace DesktopRail.Core;

/// <summary>승무원 종류(GDD 4.3, 4.4.6).</summary>
public enum CrewKind
{
    /// <summary>사연 합류 고정 승무원. 칸당 최대 2명, 산출 +20%.</summary>
    Story,
    /// <summary>일반 승무원(Phase 4 상점용 모델 예약). 칸당 최대 1명, 산출 +5%.</summary>
    General,
}

/// <summary>승무원 배치 시도 결과.</summary>
public enum CrewAssignResult
{
    Success,
    NotFound,
    InvalidCar,
    CarSlotFull,
    AlreadyAssignedHere,
    InsufficientCoins,
}

/// <summary>
/// 식별 가능한 열차 승무원 개체(docs/PHASE3_TECH.md 2.3절).
/// IsPlacementSettled는 유료·무료 여부와 무관하게 최초 배치 시 true가 되어
/// 순번 누락 및 재배치 시 중복 과금을 방지한다(교차 검토 M2).
/// </summary>
public sealed class CrewMember
{
    public CrewMember(string id, string name, CrewKind kind = CrewKind.Story)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Crew id must not be empty.", nameof(id));
        Id = id;
        Name = string.IsNullOrWhiteSpace(name) ? id : name;
        Kind = kind;
    }

    public string Id { get; }
    public string Name { get; }
    public CrewKind Kind { get; }

    /// <summary>최초 배치 정산 완료 여부(첫 승무원 0G 무료 배치 포함). true면 재배치 시 비용이 없다.</summary>
    public bool IsPlacementSettled { get; internal set; }

    public ZoneType? AssignedZone { get; internal set; }
    public int? AssignedCarIndex { get; internal set; }
    public bool IsAssigned => AssignedZone.HasValue && AssignedCarIndex.HasValue;
}
