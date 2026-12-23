namespace DesktopRail.Core;

public enum CrewKind
{
     Story,
     General,
}

public enum CrewAssignResult
{
    Success,
    NotFound,
    InvalidZone,
    ZoneSlotFull,
    AlreadyAssignedHere,
    InsufficientCoins,
}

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

     public bool IsPlacementSettled { get; internal set; }

    public ZoneType? AssignedZone { get; internal set; }
    public bool IsAssigned => AssignedZone.HasValue;
}
