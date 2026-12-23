namespace DesktopRail.Core.Companion;

public sealed class PassengerQuestEngine
{
    public const double SpawnChance = 0.30;
    public const double SpawnCooldownSeconds = 900.0;
    public const double OfferSeconds = QuestInstanceSnapshot.MaxOfferSeconds;
    public const int MaxOffered = QuestInstanceSnapshot.MaxOffered;

    private sealed class Instance
    {
        public required string InstanceId;
        public required PassengerQuestDef Def;
        public QuestState State;
        public int Current;
        public int Target;
        public double RemainingSeconds;
        public double OfferRemainingSeconds;
             public double WitnessAccum;
    }

    private readonly List<Instance> _offered = new();
    private readonly List<Instance> _active = new();
    private readonly List<string> _justReady = new();
    private PassengerQuestCatalog _catalog = PassengerQuestCatalog.Empty;
    private long _seq;

    public double CooldownRemainingSeconds { get; private set; }
    public PassengerQuestCatalog Catalog => _catalog;
    public int OfferedCount => _offered.Count;
    public int ActiveCount => _active.Count;

     public int AlertCount
    {
        get
        {
            int n = _offered.Count;
            foreach (var q in _active)
                if (q.State == QuestState.ReadyToComplete) n++;
            return n;
        }
    }

       public void Restore(
        IReadOnlyList<QuestInstanceSnapshot>? offered,
        IReadOnlyList<QuestInstanceSnapshot>? active,
        double cooldownSec,
        PassengerQuestCatalog? catalog)
    {
        _catalog = catalog ?? PassengerQuestCatalog.Empty;
        _offered.Clear();
        _active.Clear();
        CooldownRemainingSeconds = double.IsFinite(cooldownSec) ? Math.Clamp(cooldownSec, 0.0, SpawnCooldownSeconds) : 0.0;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in offered ?? Array.Empty<QuestInstanceSnapshot>())
        {
            if (_offered.Count >= MaxOffered) break;
            if (TryRestoreOne(s, seen, expectOffered: true) is { } inst) _offered.Add(inst);
        }
        foreach (var s in active ?? Array.Empty<QuestInstanceSnapshot>())
        {
            if (TryRestoreOne(s, seen, expectOffered: false) is { } inst) _active.Add(inst);
        }
    }

    private Instance? TryRestoreOne(QuestInstanceSnapshot? s, HashSet<string> seen, bool expectOffered)
    {
        if (s is null || string.IsNullOrWhiteSpace(s.InstanceId) || !seen.Add(s.InstanceId)) return null;
        var def = _catalog.FindById(s.QuestId);
        if (def is null) return null;
        if (!Enum.TryParse<QuestKind>(s.Kind, ignoreCase: true, out var kind) || kind != def.Kind) return null;
        if (!Enum.TryParse<QuestState>(s.State, ignoreCase: true, out var state)) return null;
        if (expectOffered ? state != QuestState.Offered : state is not (QuestState.Active or QuestState.ReadyToComplete)) return null;

        int target = Math.Max(1, s.Target);
        double maxDuration = def.MaxDurationMinutes * 60.0;
        var inst = new Instance
        {
            InstanceId = s.InstanceId,
            Def = def,
            State = state,
            Target = target,
            Current = Math.Clamp(s.Current, 0, target),
            RemainingSeconds = Math.Clamp(Finite(s.RemainingSeconds), 0.0, maxDuration),
            OfferRemainingSeconds = Math.Clamp(Finite(s.OfferRemainingSeconds), 0.0, OfferSeconds),
        };
        if (state == QuestState.Offered && inst.OfferRemainingSeconds <= 0.0) return null;
        if (state == QuestState.Active && inst.RemainingSeconds <= 0.0) return null;
        return inst;
    }

    public List<QuestInstanceSnapshot> CaptureOffered() => _offered.Select(ToSnapshot).ToList();

    public List<QuestInstanceSnapshot> CaptureActive() => _active.Select(ToSnapshot).ToList();

    private static QuestInstanceSnapshot ToSnapshot(Instance q) => new(
        q.InstanceId,
        q.Def.Id,
        ToSaveName(q.Def.Kind),
        ToSaveName(q.State),
        q.Current,
        q.Target,
        q.RemainingSeconds,
        q.OfferRemainingSeconds);

     public static string ToSaveName<T>(T value) where T : struct, Enum
    {
        string name = value.ToString();
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

     public List<QuestViewItem> BuildOfferedView()
    {
        var list = new List<QuestViewItem>(_offered.Count);
        for (int i = 0; i < _offered.Count; i++)
            list.Add(ToView(_offered[i], i, queued: false));
        return list;
    }

     public List<QuestViewItem> BuildActiveView()
    {
        var list = new List<QuestViewItem>(_active.Count);
        for (int i = 0; i < _active.Count; i++)
        {
            var q = _active[i];
            bool queued = q.State == QuestState.Active && IsLeadLimited(q.Def.Kind) && !ReferenceEquals(FindLead(q.Def.Kind, q.Def.WeatherKind), q);
            list.Add(ToView(q, i, queued));
        }
        return list;
    }

    private static QuestViewItem ToView(Instance q, int order, bool queued) => new(
        q.InstanceId, q.Def, q.State, q.Current, q.Target, q.RemainingSeconds, q.OfferRemainingSeconds, order, queued);

        public bool OnStationArrived(int currentSection, bool companionUnlocked, Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (!companionUnlocked || CooldownRemainingSeconds > 0.0 || _offered.Count >= MaxOffered) return false;
        if (rng.NextDouble() >= SpawnChance) return false;

        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var q in _offered) taken.Add(q.Def.Id);
        foreach (var q in _active) taken.Add(q.Def.Id);
        var pool = _catalog.Entries.Where(d => d.MinSection <= currentSection && !taken.Contains(d.Id)).ToList();
        if (pool.Count == 0) return false;

        var def = pool[rng.Next(pool.Count)];
        _offered.Add(new Instance
        {
            InstanceId = NewInstanceId(def.Id),
            Def = def,
            State = QuestState.Offered,
            Target = Math.Max(1, def.Target),
            OfferRemainingSeconds = OfferSeconds,
        });
        CooldownRemainingSeconds = SpawnCooldownSeconds;
        return true;
    }

     public string? ForceOffer(string questId)
    {
        var def = _catalog.FindById(questId);
        if (def is null || _offered.Count >= MaxOffered) return null;
        var inst = new Instance
        {
            InstanceId = NewInstanceId(def.Id),
            Def = def,
            State = QuestState.Offered,
            Target = Math.Max(1, def.Target),
            OfferRemainingSeconds = OfferSeconds,
        };
        _offered.Add(inst);
        return inst.InstanceId;
    }

    private string NewInstanceId(string questId) =>
        $"{questId}#{DateTime.UtcNow.Ticks:x}{++_seq}";

        public bool Tick(double wallDeltaSec, bool isCompactOrMinimized, WeatherKind activeWeather, out int newlyReadyCount)
    {
        newlyReadyCount = 0;
        if (!(wallDeltaSec > 0.0) || double.IsInfinity(wallDeltaSec)) return false;
        bool changed = false;

        CooldownRemainingSeconds = Math.Max(0.0, CooldownRemainingSeconds - wallDeltaSec);

        for (int i = _offered.Count - 1; i >= 0; i--)
        {
            var q = _offered[i];
            q.OfferRemainingSeconds = Math.Max(0.0, q.OfferRemainingSeconds - wallDeltaSec);
            if (q.OfferRemainingSeconds <= 0.0)
            {
                _offered.RemoveAt(i);
                changed = true;
            }
        }

             Instance? witnessLead = activeWeather != WeatherKind.Clear && !isCompactOrMinimized
            ? FindLead(QuestKind.WitnessWeather, activeWeather)
            : null;
        if (witnessLead is not null)
        {
            witnessLead.WitnessAccum += wallDeltaSec;
            int whole = (int)Math.Floor(witnessLead.WitnessAccum);
            if (whole > 0)
            {
                witnessLead.WitnessAccum -= whole;
                if (AddProgress(witnessLead, whole, _justReady))
                {
                    newlyReadyCount++;
                    changed = true;
                }
            }
        }

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var q = _active[i];
            if (q.State != QuestState.Active) continue;
            if (q.Def.Kind == QuestKind.WitnessWeather && isCompactOrMinimized) continue;
            q.RemainingSeconds = Math.Max(0.0, q.RemainingSeconds - wallDeltaSec);
            if (q.RemainingSeconds <= 0.0)
            {
                _active.RemoveAt(i);
                changed = true;
            }
        }
        return changed;
    }

     public bool RecordKeystrokes(int count)
    {
        if (count <= 0) return false;
        var lead = FindLead(QuestKind.Keystrokes, null);
        return lead is not null && AddProgress(lead, count, _justReady);
    }

     public bool RecordFocusCompleted()
    {
        var lead = FindLead(QuestKind.FocusSession, null);
        return lead is not null && AddProgress(lead, 1, _justReady);
    }

    private static bool AddProgress(Instance q, int amount, List<string> justReady)
    {
        if (q.State != QuestState.Active || amount <= 0) return false;
        q.Current = (int)Math.Min(q.Target, (long)q.Current + amount);
        if (q.Current < q.Target) return false;
        q.State = QuestState.ReadyToComplete;
        q.WitnessAccum = 0.0;
        justReady.Add(q.InstanceId);
        return true;
    }

     public List<string> DrainJustReady()
    {
        var list = new List<string>(_justReady);
        _justReady.Clear();
        return list;
    }

    private static bool IsLeadLimited(QuestKind kind) =>
        kind is QuestKind.Keystrokes or QuestKind.FocusSession or QuestKind.WitnessWeather;

        private Instance? FindLead(QuestKind kind, WeatherKind? weather)
    {
        foreach (var q in _active)
        {
            if (q.State != QuestState.Active || q.Def.Kind != kind) continue;
            if (kind == QuestKind.WitnessWeather && q.Def.WeatherKind != weather) continue;
            return q;
        }
        return null;
    }

     public bool TryAccept(string instanceId)
    {
        int idx = _offered.FindIndex(q => q.InstanceId == instanceId);
        if (idx < 0) return false;
        var q = _offered[idx];
        _offered.RemoveAt(idx);
        q.State = QuestState.Active;
        q.Current = 0;
        q.WitnessAccum = 0.0;
        q.OfferRemainingSeconds = 0.0;
        q.RemainingSeconds = q.Def.MaxDurationMinutes * 60.0;
        _active.Add(q);
        return true;
    }

     public bool TryDecline(string instanceId) =>
        _offered.RemoveAll(q => q.InstanceId == instanceId) > 0;

     public bool TryAbandon(string instanceId) =>
        _active.RemoveAll(q => q.InstanceId == instanceId) > 0;

     public bool TryCompleteListenStory(string instanceId)
    {
        var q = _active.Find(x => x.InstanceId == instanceId);
        if (q is null || q.Def.Kind != QuestKind.ListenStory || q.State != QuestState.Active) return false;
        q.Current = q.Target;
        q.State = QuestState.ReadyToComplete;
        return true;
    }

     public QuestViewItem? FindActive(string instanceId)
    {
        int idx = _active.FindIndex(x => x.InstanceId == instanceId);
        return idx < 0 ? null : ToView(_active[idx], idx, queued: false);
    }

        public bool TryComplete(
        string instanceId,
        Func<QuestKind, PassengerQuestDef, bool> deliverHandler,
        out QuestViewItem? completed,
        out string? failReason)
    {
        ArgumentNullException.ThrowIfNull(deliverHandler);
        completed = null;
        failReason = null;
        int idx = _active.FindIndex(x => x.InstanceId == instanceId);
        if (idx < 0)
        {
            failReason = "이미 끝났거나 사라진 의뢰입니다.";
            return false;
        }
        var q = _active[idx];
        if (q.Def.Kind == QuestKind.DeliverResource)
        {
            if (q.State is not (QuestState.Active or QuestState.ReadyToComplete))
            {
                failReason = "납품할 수 없는 상태입니다.";
                return false;
            }
            if (!deliverHandler(q.Def.Kind, q.Def))
            {
                failReason = q.Def.DeliverResource == DeliverResourceKind.Fuel ? "납품할 연료가 부족합니다." : "납품할 톱니가 부족합니다.";
                return false;
            }
        }
        else if (q.State != QuestState.ReadyToComplete)
        {
            failReason = "아직 의뢰 목표를 채우지 못했습니다.";
            return false;
        }

        _active.RemoveAt(idx);
        q.Current = q.Target;
        q.State = QuestState.Completed;
        completed = ToView(q, idx, queued: false);
        return true;
    }

    private static double Finite(double v) => double.IsFinite(v) ? v : 0.0;
}
