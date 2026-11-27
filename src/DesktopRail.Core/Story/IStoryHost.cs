namespace DesktopRail.Core.Story;

/// <summary>
/// StoryEngine이 열차 시뮬레이션에서 필요로 하는 최소 표면(ISP/DIP, OOP 분석 C6 1단계).
/// TrainSimulation이 이를 구현하며, 스토리 테스트는 시뮬레이션 전체 대신 경량 구현을 넘길 수 있다.
/// </summary>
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
    /// <summary>기본값은 TrainSimulation.AddCrew와 같게 유지한다(C# 정적 타입 기본 매개변수 규칙).</summary>
    bool AddCrew(string id, string name, CrewKind kind = CrewKind.Story, bool autoAssignIfFree = true, ZoneType? preferredZone = null);
    bool AdvanceSection();
}
