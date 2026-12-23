namespace DesktopRail.Core.Story;

public interface IStoryHost
{
    int Section { get; }
    int MaxUnlockedSection { get; }
    int SectionStops { get; }
    int TotalStops { get; }
    int StallCount { get; }
    double ElapsedSeconds { get; }
    double Gears { get; }
    bool CanAdvanceSection { get; }

    bool CanSpendGears(double amount);
    SpendResult SpendGears(double amount);
     bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true, ZoneType? preferredZone = null);
    bool AdvanceSection();
}
