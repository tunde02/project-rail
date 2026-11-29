using System;

namespace DesktopRail.Core;

/// <summary>
/// Phase B 고정 크기 투명 창(fixed-canvas)의 순수 정책:
/// 상태 무관 고정 높이 계산, 위쪽 투명 여백 동적 클릭 통과 판정, 노출 높이 스르륵 보간.
/// </summary>
public static class FixedCanvasPolicy
{
    /// <summary>
    /// Docked/Expanded 상태와 무관하게 OS 창의 고정 높이를 계산한다(교차 검토 #11).
    /// </summary>
    public static int ComputeFixedCanvasHeight(
        int usableHeight,
        int screenHeight,
        float cutsceneRatio,
        int exteriorHeightPercent,
        int panelMinFloorPx,
        int minDockedHeightPx)
    {
        int cutsceneH = (int)(screenHeight * cutsceneRatio);
        int settingH = (int)(screenHeight * (exteriorHeightPercent / 100f));
        int panelFloor = Math.Min(cutsceneH, panelMinFloorPx);
        int required = Math.Max(Math.Max(cutsceneH, settingH), Math.Max(panelFloor, minDockedHeightPx));
        return Math.Max(1, Math.Min(usableHeight, required));
    }

    /// <summary>
    /// 고정 크기 투명 창에서 마우스가 위쪽 투명 여백에 있으면 클릭을 뒤 창으로 통과시킨다.
    /// 이탈 시 지연 없이 즉시 투과한다(교차 검토 #8). 드래그 중에는 투과하지 않는다(#10).
    /// </summary>
    public static bool ShouldPassClickThrough(
        bool isFixedCanvasActive,
        bool isDragging,
        float osMouseX,
        float osMouseY,
        int osWidth,
        int osHeight,
        float currentVisibleHeight)
    {
        if (!isFixedCanvasActive || isDragging)
            return false;

        float visibleTopY = osHeight - Math.Clamp(currentVisibleHeight, 0f, osHeight);
        bool inVisibleRect = osMouseX >= 0f && osMouseX < osWidth
                          && osMouseY >= visibleTopY && osMouseY < osHeight;
        return !inVisibleRect;
    }
}

/// <summary>
/// 노출(클립) 높이 보간기. 위치 오프셋과 분리해 레일·열차가 흔들리지 않게 한다(교차 검토 #1·#13).
/// </summary>
public sealed class HeightRevealAnimator
{
    public const float DefaultDurationSeconds = 0.20f;

    private float _fromHeight;
    private float _elapsed;
    private readonly float _duration;

    public HeightRevealAnimator(float durationSeconds = DefaultDurationSeconds)
    {
        _duration = Math.Max(0.01f, durationSeconds);
    }

    public float CurrentHeight { get; private set; }
    public float TargetHeight { get; private set; }
    public bool IsAnimating { get; private set; }
    public bool IsGrowing => IsAnimating && TargetHeight > _fromHeight;
    public bool IsShrinking => IsAnimating && TargetHeight < _fromHeight;

    public float Progress => !IsAnimating ? 1f : Math.Clamp(_elapsed / _duration, 0f, 1f);

    /// <summary>
    /// 확장 전용 Control UI의 페이드 알파(교차 검토 #2).
    /// 커질 때는 후반부에 부드럽게 페이드인, 줄어들 때는 즉시 숨겨 투명 여백 튀어나옴을 막는다.
    /// </summary>
    public float ExpandedPanelAlpha
    {
        get
        {
            if (!IsAnimating) return 1f;
            if (IsShrinking) return 0f;
            return Math.Clamp((Progress - 0.25f) / 0.75f, 0f, 1f);
        }
    }

    public void Snap(float height)
    {
        float h = Math.Max(0f, height);
        _fromHeight = h;
        CurrentHeight = h;
        TargetHeight = h;
        _elapsed = _duration;
        IsAnimating = false;
    }

    /// <summary>
    /// 목표 노출 높이를 설정한다. 같은 목표로 재호출 시 재시작하지 않고,
    /// 애니메이션 중 목표가 바뀌면 현재 높이에서 이어서 보간한다(#13).
    /// </summary>
    public void SetTarget(float targetHeight, bool animate)
    {
        float target = Math.Max(0f, targetHeight);
        if (!animate || CurrentHeight <= 0f)
        {
            Snap(target);
            return;
        }
        if (Math.Abs(target - TargetHeight) < 0.5f)
            return;

        _fromHeight = CurrentHeight;
        TargetHeight = target;
        _elapsed = 0f;
        IsAnimating = Math.Abs(TargetHeight - _fromHeight) >= 0.5f;
        if (!IsAnimating)
            CurrentHeight = TargetHeight;
    }

    public bool Update(float dt)
    {
        if (!IsAnimating) return false;
        _elapsed += Math.Max(0f, dt);
        float t = Math.Clamp(_elapsed / _duration, 0f, 1f);
        float inv = 1f - t;
        float eased = 1f - inv * inv * inv; // Ease-Out Cubic
        CurrentHeight = _fromHeight + (TargetHeight - _fromHeight) * eased;
        if (t >= 1f)
        {
            CurrentHeight = TargetHeight;
            IsAnimating = false;
        }
        return true;
    }
}
