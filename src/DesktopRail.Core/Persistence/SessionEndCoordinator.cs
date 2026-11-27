namespace DesktopRail.Core.Persistence;

public enum SessionEndOutcome
{
    SavedByMainThread,
    AlreadySavedInRound,
    SavedByFallback,
    SkippedNoFallback,
}

/// <summary>
/// OS 종료 핸드셰이크(WM_QUERYENDSESSION / WM_ENDSESSION / SessionEndingCancelled) 상태 관리(docs/PHASE3D_TECH.md 4.3절).
/// 리스너 스레드 콜백과 메인 스레드 저장을 스레드 안전하게 조율하며, 2초 대기 후 폴백 저장 여부를 결정한다.
/// </summary>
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

    /// <summary>메인 스레드가 정상 저장을 마칠 때마다 호출해 폴백용 JSON을 갱신한다.</summary>
    public void RecordLastSavedJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        lock (_gate)
        {
            _lastSavedJson = json;
        }
    }

    /// <summary>메인 스레드가 SessionEnding에 응답해 차고 진입 + 즉시 저장을 마쳤을 때 호출한다(회차 번호 지정 가능, 교차 검토 #6).</summary>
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

    /// <summary>다른 앱이 OS 종료를 취소했을 때(SessionEndingCancelled) 현재 회차를 닫는다. 이전 회차의 늦은 취소는 무시한다(교차 검토 #6).</summary>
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

    /// <summary>
    /// 리스너 스레드 콜백(OnSessionEndingSync)에서 호출한다.
    /// - isFinal=false(WM_QUERYENDSESSION): 새 회차를 열고 메인 스레드 저장을 최대 timeout 대기 → 실패 시 폴백.
    /// - isFinal=true(WM_ENDSESSION): 이번 회차에 이미 저장됐으면 즉시 반환, 아니면 동일하게 대기 → 폴백.
    /// </summary>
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
