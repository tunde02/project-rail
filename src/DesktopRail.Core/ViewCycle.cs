namespace DesktopRail.Core;

public enum ViewCycleStage
{
    Normal,
    Expanded,
    Collapsed,
    Medium,
}

public enum ExpandedViewTarget
{
    Panel,
    Exterior,
}

public readonly record struct ViewCycleDecision(
    bool Ignore,
    bool CancelPendingPress,
    ViewCycleStage TargetStage,
    ExpandedViewTarget? TargetExpanded,
    bool CloseCutsceneWithoutComplete);

public static class ViewCycle
{
    public static ViewCycleStage Next(ViewCycleStage current) => current switch
    {
        ViewCycleStage.Normal => ViewCycleStage.Expanded,
        ViewCycleStage.Expanded => ViewCycleStage.Collapsed,
        ViewCycleStage.Collapsed => ViewCycleStage.Medium,
        ViewCycleStage.Medium => ViewCycleStage.Normal,
        _ => ViewCycleStage.Normal,
    };

    public static ViewCycleDecision ResolveMiddleClick(
        ViewCycleStage current,
        ExpandedViewTarget lastExpanded,
        bool isDraggingCompact,
        bool isCompactPressed,
        bool isCutsceneActive)
    {
        if (isDraggingCompact)
            return new(Ignore: true, CancelPendingPress: false, current, null, false);

        var next = Next(current);
        return new(
            Ignore: false,
            CancelPendingPress: isCompactPressed,
            TargetStage: next,
            TargetExpanded: next == ViewCycleStage.Expanded ? lastExpanded : null,
            CloseCutsceneWithoutComplete: isCutsceneActive && next is ViewCycleStage.Collapsed or ViewCycleStage.Medium);
    }

        public static string FormatCompactNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
            return "0";
        if (value < 1000.0)
            return Math.Floor(value + 1e-9).ToString("0");
        if (value < 10_000.0)
            return $"{Math.Floor(value / 100.0) / 10.0:0.#}천";
        if (value < 1_000_000.0)
            return $"{Math.Floor(value / 1000.0) / 10.0:0.#}만";
        return $"{Math.Floor(value / 10_000.0):0}만";
    }
}
