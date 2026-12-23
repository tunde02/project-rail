namespace DesktopRail.Core.Persistence;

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

     public void MarkFailed(DateTimeOffset utcNow)
    {
        ConsecutiveFailures++;
        double delay = Math.Min(FailureBackoffMaxSeconds, FailureBackoffBaseSeconds * Math.Pow(2.0, ConsecutiveFailures - 1));
        _nextRetryUtc = utcNow.AddSeconds(delay);
    }
}
