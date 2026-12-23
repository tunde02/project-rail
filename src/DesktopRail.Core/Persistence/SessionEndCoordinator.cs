namespace DesktopRail.Core.Persistence;

public enum SessionEndOutcome
{
    SavedByMainThread,
    AlreadySavedInRound,
    SavedByFallback,
    SkippedNoFallback,
}

public sealed class SessionEndCoordinator
{
    public static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromSeconds(2);

    private readonly object _gate = new();
    private string? _lastSavedJson;
    private bool _roundActive;
    private bool _savedInCurrentRound;
    private int _generation;

    public string? LastSavedJson
    {
        get { lock (_gate) return _lastSavedJson; }
    }

    public int CurrentGeneration
    {
        get { lock (_gate) return _generation; }
    }

     public void RecordLastSavedJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        lock (_gate)
        {
            _lastSavedJson = json;
        }
    }

     public void NotifyMainThreadSaved(string? json, int? generation = null)
    {
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(json))
                _lastSavedJson = json;
            if (generation is null || generation.Value == _generation)
                _savedInCurrentRound = true;
        }
    }

     public void NotifyCancelled(int? generation = null)
    {
        lock (_gate)
        {
            if (generation is not null && generation.Value != _generation)
                return;
            _roundActive = false;
            _savedInCurrentRound = false;
        }
    }

         public SessionEndOutcome HandleSessionEndingSync(
        bool isFinal,
        Action resetMainSaveSignal,
        Func<TimeSpan, bool> waitForMainThreadSave,
        Action<string> writeFallback,
        TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(resetMainSaveSignal);
        ArgumentNullException.ThrowIfNull(waitForMainThreadSave);
        ArgumentNullException.ThrowIfNull(writeFallback);

        int myGen;
        lock (_gate)
        {
            if (isFinal && _roundActive && _savedInCurrentRound)
                return SessionEndOutcome.AlreadySavedInRound;

            if (!isFinal || !_roundActive)
            {
                _generation++;
                _roundActive = true;
                _savedInCurrentRound = false;
                resetMainSaveSignal();
            }
            myGen = _generation;
        }

        if (waitForMainThreadSave(timeout ?? DefaultWaitTimeout))
        {
            lock (_gate)
            {
                if (_generation == myGen)
                    _savedInCurrentRound = true;
            }
            return SessionEndOutcome.SavedByMainThread;
        }

        string? fallbackJson;
        lock (_gate)
        {
            if (_generation != myGen || _savedInCurrentRound)
                return SessionEndOutcome.SavedByMainThread;
            fallbackJson = _lastSavedJson;
        }

        if (string.IsNullOrWhiteSpace(fallbackJson))
            return SessionEndOutcome.SkippedNoFallback;

        writeFallback(fallbackJson);
        lock (_gate)
        {
            if (_generation == myGen)
                _savedInCurrentRound = true;
        }
        return SessionEndOutcome.SavedByFallback;
    }
}
