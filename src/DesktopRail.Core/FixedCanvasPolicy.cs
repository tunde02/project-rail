using System;

namespace DesktopRail.Core;

public static class FixedCanvasPolicy
{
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
        float eased = 1f - inv * inv * inv;
        CurrentHeight = _fromHeight + (TargetHeight - _fromHeight) * eased;
        if (t >= 1f)
        {
            CurrentHeight = TargetHeight;
            IsAnimating = false;
        }
        return true;
    }
}
