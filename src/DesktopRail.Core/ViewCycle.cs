namespace DesktopRail.Core;

/// <summary>휠클릭 4단계 순환의 뷰 단계(docs/V1_V2_TECH.md 2.2절).</summary>
public enum ViewCycleStage
{
    Normal,
    Expanded,
    Collapsed,
    Medium,
}

/// <summary>확대 뷰(Expanded) 진입 시 복원할 대상.</summary>
public enum ExpandedViewTarget
{
    Panel,
    Exterior,
}

/// <summary>휠클릭 1회에 대한 순환 결정 결과.</summary>
public readonly record struct ViewCycleDecision(
    bool Ignore,
    bool CancelPendingPress,
    ViewCycleStage TargetStage,
    ExpandedViewTarget? TargetExpanded,
    bool CloseCutsceneWithoutComplete);

/// <summary>
/// 휠클릭 4단계 순환(일반 → 확대 → 최소화 → 중간 → 일반)의 순수 결정 로직.
/// 드래그 중 무시, 단순 누름 취소, 컷신 보류 닫기, 확대 대상 복원을 단위 테스트로 고정한다.
/// </summary>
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

    /// <summary>
    /// 최소화 뷰 등 좁은 폭용 짧은 숫자 표기(V1_V2_TECH 4.1절, 검토 #10).
    /// 0~999는 정수, 1,000~9,999는 "1.2천", 10,000 이상은 "1.2만"(100만 이상은 정수 만).
    /// </summary>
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
