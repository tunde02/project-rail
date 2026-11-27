namespace DesktopRail.Core.Persistence;

/// <summary>
/// 자동 저장 시점 판정 정책(docs/PHASE3D_TECH.md 4.2절).
/// - forceImmediate(정산 직후·차고 진입·종료): 즉시 저장
/// - isDirty: 마지막 저장 뒤 5초 이상 경과 시 저장(연속 StateMutated 디바운스)
/// - 주기: 마지막 저장 뒤 60초 이상 경과 시 저장
/// - canAutoSave == false: 어떤 경우에도 저장하지 않음
/// </summary>
public sealed class AutosavePolicy
{
    public const double DirtyDebounceSeconds = 5.0;
    public const double PeriodicIntervalSeconds = 60.0;

    private DateTimeOffset _lastSavedUtc;

    public AutosavePolicy(DateTimeOffset initialUtc)
    {
        _lastSavedUtc = initialUtc;
    }

    public DateTimeOffset LastSavedUtc => _lastSavedUtc;

    public bool ShouldSave(bool canAutoSave, bool isDirty, bool forceImmediate, DateTimeOffset utcNow)
    {
        if (!canAutoSave) return false;
        if (forceImmediate) return true;

        double elapsed = (utcNow - _lastSavedUtc).TotalSeconds;
        if (elapsed < 0.0) elapsed = 0.0;

        if (isDirty && elapsed >= DirtyDebounceSeconds)
            return true;

        return elapsed >= PeriodicIntervalSeconds;
    }

    public void MarkSaved(DateTimeOffset utcNow)
    {
        _lastSavedUtc = utcNow;
    }
}
