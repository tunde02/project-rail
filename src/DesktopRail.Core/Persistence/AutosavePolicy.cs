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
    public const double FailureBackoffBaseSeconds = 5.0;
    public const double FailureBackoffMaxSeconds = 60.0;

    private DateTimeOffset _lastSavedUtc;
    private DateTimeOffset? _nextRetryUtc;

    public AutosavePolicy(DateTimeOffset initialUtc)
    {
        _lastSavedUtc = initialUtc;
    }

    public DateTimeOffset LastSavedUtc => _lastSavedUtc;
    public int ConsecutiveFailures { get; private set; }

    public bool ShouldSave(bool canAutoSave, bool isDirty, bool forceImmediate, DateTimeOffset utcNow)
    {
        if (!canAutoSave) return false;
        if (_nextRetryUtc is { } retryAt && utcNow < retryAt)
            return false;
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
        ConsecutiveFailures = 0;
        _nextRetryUtc = null;
    }

    /// <summary>저장 실패 시 지수 백오프(5s→10s→20s→40s→최대 60s)를 설정해 매 프레임 재시도를 막는다(교차 검토 #3).</summary>
    public void MarkFailed(DateTimeOffset utcNow)
    {
        ConsecutiveFailures++;
        double delay = Math.Min(FailureBackoffMaxSeconds, FailureBackoffBaseSeconds * Math.Pow(2.0, ConsecutiveFailures - 1));
        _nextRetryUtc = utcNow.AddSeconds(delay);
    }
}
