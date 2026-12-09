namespace DesktopRail.Core.Companion;

/// <summary>
/// 단편 승객 퀘스트 상태 머신(COMPANION_V2_TECH 6.1·6.2절, D-V2-1 A안). Godot 비의존.
/// - 역 정차 때 30% 확률로 제안(Offered, 최대 3건, 20분 대기)하고 스폰 뒤 15분 쿨다운을 둔다.
/// - 수락한 Active 목록은 개수 제한이 없다. 다만 같은 유형의 진행 카운트는 가장 먼저 수락한 1건(선두)에만 쌓인다
///   (타자·집중 1회로 여러 건이 동시에 끝나 보상이 배수로 터지는 것 차단, #10). 기상 감상은 (유형, 기상)별 선두다.
/// - 모든 시계는 호출부가 넘기는 배속 미적용 실경과(AppliedWallDeltaSeconds)로만 흐른다. 부재·차고 중에는 호출부가 0을 넘긴다.
/// - WitnessWeather는 최소화·중간 뷰에서 기한과 감상 누적을 함께 멈춘다(WeatherDirector와 같은 규칙, #28).
/// </summary>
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
        /// <summary>감상 실초의 소수 부분(1초 미만 프레임이 버려지지 않게 모았다가 정수로 넘긴다). 저장하지 않는다.</summary>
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

    /// <summary>제안 + 완료 대기 수(알림 배지용).</summary>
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

    /// <summary>
    /// 저장된 목록을 복원한다. 카탈로그에 없는 퀘스트(데이터 교체로 사라진 id)·유형이 바뀐 항목·알 수 없는 상태는 버린다.
    /// </summary>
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

    /// <summary>저장 문자열: JSON과 같은 camelCase(예: focusSession, readyToComplete).</summary>
    public static string ToSaveName<T>(T value) where T : struct, Enum
    {
        string name = value.ToString();
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>제안 목록(제안 순서).</summary>
    public List<QuestViewItem> BuildOfferedView()
    {
        var list = new List<QuestViewItem>(_offered.Count);
        for (int i = 0; i < _offered.Count; i++)
            list.Add(ToView(_offered[i], i, queued: false));
        return list;
    }

    /// <summary>진행 목록(수락 순서). 같은 진행 키의 선두가 아닌 Active 항목은 대기 중으로 표시한다.</summary>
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

    /// <summary>
    /// 역 정차 때 부른다. 해금 후·쿨다운 0·제안 3건 미만일 때 30% 확률로 현재 구간에 맞는 퀘스트 하나를 제안한다.
    /// 이미 제안·진행 중인 같은 id는 고르지 않는다. 스폰했으면 true.
    /// </summary>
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

    /// <summary>테스트·개발 시드용: 지정 퀘스트를 바로 제안 목록에 넣는다(확률·쿨다운 무시, 3건 상한은 지킨다).</summary>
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

    /// <summary>
    /// 시계를 흘린다. wallDeltaSec는 배속 미적용 실경과(부재·차고 중 0).
    /// 상태가 바뀐 건(만료·목표 달성)이 있으면 true, 이번에 목표를 채운 수는 newlyReadyCount.
    /// </summary>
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

        // 감상 누적은 기한 차감 전에 선두를 정해 둔다(같은 프레임에 만료된 선두 뒤 항목이 덤으로 쌓이지 않게).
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

    /// <summary>물리 타자 수를 Keystrokes 선두 1건에만 더한다. 이번에 목표를 채웠으면 true.</summary>
    public bool RecordKeystrokes(int count)
    {
        if (count <= 0) return false;
        var lead = FindLead(QuestKind.Keystrokes, null);
        return lead is not null && AddProgress(lead, count, _justReady);
    }

    /// <summary>집중 주행 완료 1회를 FocusSession 선두 1건에만 더한다. 이번에 목표를 채웠으면 true.</summary>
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

    /// <summary>마지막으로 비운 뒤 진행 누적(타자·집중·감상)으로 목표를 채운 인스턴스 id를 꺼낸다.</summary>
    public List<string> DrainJustReady()
    {
        var list = new List<string>(_justReady);
        _justReady.Clear();
        return list;
    }

    private static bool IsLeadLimited(QuestKind kind) =>
        kind is QuestKind.Keystrokes or QuestKind.FocusSession or QuestKind.WitnessWeather;

    /// <summary>
    /// 진행 키의 선두: 수락 순서상 가장 먼저인 Active 항목(완료 대기는 건너뛴다).
    /// WitnessWeather는 기다리는 기상까지 같아야 같은 키다.
    /// </summary>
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

    /// <summary>제안을 수락해 진행 목록 끝에 붙인다(개수 제한 없음, A안). 기한은 수락 시점부터 MaxDuration.</summary>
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

    /// <summary>제안 거절(무페널티).</summary>
    public bool TryDecline(string instanceId) =>
        _offered.RemoveAll(q => q.InstanceId == instanceId) > 0;

    /// <summary>진행 중 포기(무페널티). 완료 대기 항목도 버릴 수 있다.</summary>
    public bool TryAbandon(string instanceId) =>
        _active.RemoveAll(q => q.InstanceId == instanceId) > 0;

    /// <summary>이야기를 끝까지 듣고 선택지까지 골랐을 때만 부른다. Active 이야기 퀘스트를 완료 대기로 바꾼다.</summary>
    public bool TryCompleteListenStory(string instanceId)
    {
        var q = _active.Find(x => x.InstanceId == instanceId);
        if (q is null || q.Def.Kind != QuestKind.ListenStory || q.State != QuestState.Active) return false;
        q.Current = q.Target;
        q.State = QuestState.ReadyToComplete;
        return true;
    }

    /// <summary>진행 목록의 항목 정의(이야기 열기 등 UI용).</summary>
    public QuestViewItem? FindActive(string instanceId)
    {
        int idx = _active.FindIndex(x => x.InstanceId == instanceId);
        return idx < 0 ? null : ToView(_active[idx], idx, queued: false);
    }

    /// <summary>
    /// 완료 처리. 납품 유형은 Active 상태에서 deliverHandler가 자원을 실제로 차감해야 완료된다(부족하면 실패, 상태 유지).
    /// 그 밖의 유형은 ReadyToComplete여야 한다. 성공하면 목록에서 빼고 Completed 사본을 돌려준다.
    /// </summary>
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
