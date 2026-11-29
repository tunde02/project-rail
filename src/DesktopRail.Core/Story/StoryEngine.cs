namespace DesktopRail.Core.Story;

/// <summary>
/// 다장 확장 가능한 데이터 주도 스토리 엔진(Godot 비의존, docs/PHASE3_TECH.md 3절).
/// - 분리된 비파괴 큐: 컷신 큐(Peek/CompleteCutscene + PendingCutsceneIds, 안정 정렬) / 말풍선 큐(Peek/AcknowledgeBubble) (H3, M7, L-8)
/// - 부재 모드(IsAway): 잠금 중 모든 이벤트 쿨다운 비소비, 말풍선은 일지 전용 기록 (M4, L-7)
/// - 다장 지원 및 전역/장별 스냅샷 분리 + 다장 간 ID 중복 차단 (M8, L-6)
/// - 시간 이벤트 구간 이월 평가 (H-1) 및 섹션 일치 가드 (L-1)
/// - 대본 변경 후 세이브 복원 정합 보전 (M3, L-4)
/// </summary>
public sealed partial class StoryEngine
{
    private sealed class MutableChapterProgress
    {
        public ActiveStoryProgress? ActiveStory;
        public int AmbientCursor;
        /// <summary>사연 ID → 마지막 단계를 확인한 구간 정차 번호(PHASE3E_TECH 3.1a절).</summary>
        public readonly Dictionary<string, int> StoryConfirmedAtStop = new(StringComparer.Ordinal);
        /// <summary>이벤트 ID → 그 이벤트의 스토리 대화를 확인한 구간 정차 번호(afterEventConfirmed 트리거용).</summary>
        public readonly Dictionary<string, int> EventConfirmedAtStop = new(StringComparer.Ordinal);
        /// <summary>D7: 마지막으로 띄운 핵심 대화 항목 ID. 그 일지 항목을 읽기 전에는 새 핵심 대화를 띄우지 않는다.</summary>
        public string? PendingCoreEntryId;
    }

    private readonly Dictionary<int, StoryChapterData> _chaptersBySection = new();
    private readonly Dictionary<string, StoryChapterData> _chaptersById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (StoryChapterData Chapter, StoryEventDef Event)> _eventsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (StoryChapterData Chapter, PassengerStoryDef Story)> _storiesById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CrewDef> _crewDefsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MutableChapterProgress> _chapterProgress = new(StringComparer.Ordinal);
    private readonly List<(StoryChapterData Chapter, StoryEventDef Event)> _elapsedEvents = new();

    private readonly HashSet<string> _firedEventIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _completedStoryIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _collectedMaterials = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unlockedEmotionIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);
    private readonly HashSet<string> _viewedCodexIds = new(StringComparer.Ordinal);
    private readonly List<string> _pendingCutsceneIds = new();
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<string> _readonlyPendingCutsceneIds;

    private readonly List<JournalEntry> _journal = new();
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<JournalEntry> _readonlyJournal;
    private readonly HashSet<string> _journalEntryIds = new(StringComparer.Ordinal);
    private readonly List<NarrativePresentation> _cutsceneQueue = new();
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<NarrativePresentation> _readonlyCutsceneQueue;
    private readonly Queue<NarrativePresentation> _bubbleQueue = new();
    private readonly IReadOnlyList<StoryChapterData> _orderedChapters;

    private double _lastAlertElapsedSeconds = StoryStateSnapshot.DefaultLastAlertElapsedSeconds;

    public StoryEngine(StoryChapterData chapter)
        : this(new[] { chapter ?? throw new ArgumentNullException(nameof(chapter)) })
    {
    }

    public StoryEngine(IReadOnlyList<StoryChapterData> chapters)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        _readonlyPendingCutsceneIds = _pendingCutsceneIds.AsReadOnly();
        _readonlyJournal = _journal.AsReadOnly();
        _readonlyCutsceneQueue = _cutsceneQueue.AsReadOnly();

        foreach (var ch in chapters)
        {
            if (ch is null) continue;
            if (_chaptersBySection.ContainsKey(ch.Section))
                throw new ArgumentException($"Duplicate chapter for section {ch.Section}.", nameof(chapters));
            if (_chaptersById.ContainsKey(ch.ChapterId))
                throw new ArgumentException($"Duplicate chapterId '{ch.ChapterId}'.", nameof(chapters));

            _chaptersBySection[ch.Section] = ch;
            _chaptersById[ch.ChapterId] = ch;
            _chapterProgress[ch.ChapterId] = new MutableChapterProgress();

            // L-6: 다장 간 승무원·이벤트·사연 ID 중복 시 조용한 덮어쓰기 대신 즉시 예외
            foreach (var c in ch.CrewDefs ?? new())
            {
                if (!_crewDefsById.TryAdd(c.Id, c))
                    throw new ArgumentException($"Duplicate crew id '{c.Id}' across chapters.", nameof(chapters));
            }
            foreach (var ev in ch.Events ?? new())
            {
                if (!_eventsById.TryAdd(ev.Id, (ch, ev)))
                    throw new ArgumentException($"Duplicate event id '{ev.Id}' across chapters.", nameof(chapters));
                if (ev.Trigger?.Type == StoryTriggerType.OnElapsedSeconds)
                    _elapsedEvents.Add((ch, ev));
            }
            foreach (var st in ch.PassengerStories ?? new())
            {
                if (!_storiesById.TryAdd(st.Id, (ch, st)))
                    throw new ArgumentException($"Duplicate story id '{st.Id}' across chapters.", nameof(chapters));
            }
        }

        _orderedChapters = _chaptersBySection.Values.OrderBy(c => c.Section).ToList().AsReadOnly();

        _elapsedEvents.Sort((a, b) =>
        {
            int secCmp = a.Chapter.Section.CompareTo(b.Chapter.Section);
            return secCmp != 0 ? secCmp : b.Event.Priority.CompareTo(a.Event.Priority);
        });

        if (_chaptersBySection.TryGetValue(0, out var ch0) && !string.IsNullOrWhiteSpace(ch0.InitialGirlState))
            GirlMoodState = ch0.InitialGirlState;
        else if (chapters.Count > 0 && !string.IsNullOrWhiteSpace(chapters[0].InitialGirlState))
            GirlMoodState = chapters[0].InitialGirlState;
    }

    public string GirlMoodState { get; private set; } = "emotionless";
    public int MemoryFragments { get; private set; }
    public bool IsAway { get; private set; }

    public IReadOnlySet<string> FiredEventIds => _firedEventIds;
    public IReadOnlySet<string> CompletedStoryIds => _completedStoryIds;
    public IReadOnlySet<string> CollectedMaterials => _collectedMaterials;
    public IReadOnlySet<string> UnlockedEmotionIds => _unlockedEmotionIds;
    public IReadOnlySet<string> Flags => _flags;
    public IReadOnlySet<string> ViewedCodexIds => _viewedCodexIds;
    public StationArrivalNarrativeResult? LastStationArrivalResult { get; private set; }
    public IReadOnlyList<string> PendingCutsceneIds => _readonlyPendingCutsceneIds;
    public IReadOnlyList<NarrativePresentation> PendingCutscenes => _readonlyCutsceneQueue;
    public IReadOnlyList<JournalEntry> Journal => _readonlyJournal;
    public int UnreadJournalCount => _journal.Count(e => !e.IsRead);
    public int PendingCutsceneCount => _cutsceneQueue.Count;
    public int PendingBubbleCount => _bubbleQueue.Count;

    /// <summary>
    /// 사용자 확인을 기다리는 스토리 대화 수(15.2절). 말풍선 큐에는 스토리 대화만 들어가므로 PendingBubbleCount와 같다.
    /// UI는 이 값이 0보다 크면 일반 뷰·접힌 탭에 대화 알림을 띄운다.
    /// </summary>
    public int PendingStoryDialogueCount => _bubbleQueue.Count;

    /// <summary>지정한 항목이 확인 대기 중인 스토리 대화인지 확인한다(알림 중복 집계 제외용).</summary>
    public bool IsPendingStoryDialogue(string entryId) =>
        _bubbleQueue.Any(b => string.Equals(b.EntryId, entryId, StringComparison.Ordinal));

    public event Action? StateMutated;

    /// <summary>말풍선 또는 컷신 대기열에 PlayAlertSound == true인 항목이 새로 들어갈 때 발행된다(PHASE3D_TECH 6.1절).</summary>
    public event Action<NarrativePresentation>? NarrativeAlertRaised;

    public IReadOnlyList<StoryChapterData> GetLoadedChapters() => _orderedChapters;

    public StoryChapterData? GetChapterForSection(int section) =>
        _chaptersBySection.TryGetValue(section, out var ch) ? ch : null;

    /// <summary>해당 구간의 챕터 데이터를 반환한다(없으면 null).</summary>
    public StoryChapterData? GetChapter(int section) =>
        _chaptersBySection.TryGetValue(section, out var ch) ? ch : null;

    /// <summary>해당 구간의 역 이름을 챕터 JSON(stationNames)에서 우선 조회한다(없으면 null).</summary>
    public string? ResolveChapterStationName(int section, int stationIndex)
    {
        if (!_chaptersBySection.TryGetValue(section, out var ch) || ch.StationNames is not { Count: > 0 } names)
            return null;
        int idx = ((stationIndex % names.Count) + names.Count) % names.Count;
        string name = names[idx];
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    public string? ResolveChapterStartStationName(int section) =>
        _chaptersBySection.TryGetValue(section, out var ch) && !string.IsNullOrWhiteSpace(ch.StartStationName)
            ? ch.StartStationName
            : null;

    public CrewDef? GetCrewDef(string crewId) =>
        !string.IsNullOrWhiteSpace(crewId) && _crewDefsById.TryGetValue(crewId, out var def) ? def : null;

    public PassengerStoryDef? GetStoryDef(string storyId) =>
        !string.IsNullOrWhiteSpace(storyId) && _storiesById.TryGetValue(storyId, out var pair) ? pair.Story : null;

    public StoryEventDef? GetEventDef(string eventId) =>
        !string.IsNullOrWhiteSpace(eventId) && _eventsById.TryGetValue(eventId, out var pair) ? pair.Event : null;

    public ActiveStoryProgress? GetActiveStory(int section)
    {
        if (!_chaptersBySection.TryGetValue(section, out var ch)) return null;
        return GetOrCreateProgress(ch.ChapterId).ActiveStory;
    }

    /// <summary>
    /// 사연이 완료되었거나 확인(읽음)한 단계가 stepIndex(1-based) 이상인지 판정한다(L5, L-7 무부작용 조회).
    /// 전달만 되고 아직 읽지 않은 단계는 인정하지 않아, 읽기 전에 도감이 열리지 않는다(PHASE3E_TECH 3.1a절).
    /// </summary>
    public bool HasReachedStoryStep(string storyId, int stepIndex)
    {
        if (string.IsNullOrWhiteSpace(storyId) || stepIndex < 1) return false;
        if (_completedStoryIds.Contains(storyId)) return true;
        if (!_storiesById.TryGetValue(storyId, out var pair)) return false;
        if (!_chapterProgress.TryGetValue(pair.Chapter.ChapterId, out var prog)) return false;

        return prog.ActiveStory is { } active
               && string.Equals(active.StoryId, storyId, StringComparison.Ordinal)
               && (active.IsCurrentStepConfirmed ? active.CurrentStep : active.CurrentStep - 1) >= stepIndex;
    }

    /// <summary>도감 항목을 확인(읽음) 처리한다. 처음 확인된 항목일 때만 true를 반환하고 StateMutated를 발행한다.</summary>
    public bool MarkCodexViewed(string entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId)) return false;
        string trimmed = entryId.Trim();
        if (!_viewedCodexIds.Add(trimmed)) return false;
        StateMutated?.Invoke();
        return true;
    }

    public void SetAway(bool isAway) => IsAway = isAway;

    /// <summary>컷신 큐의 선두 항목을 비파괴 조회한다(표시 불가 상태에서 유실 방지, H3).</summary>
    public bool TryPeekCutscene(out NarrativePresentation? item)
    {
        if (_cutsceneQueue.Count > 0)
        {
            item = _cutsceneQueue[0];
            return true;
        }
        item = null;
        return false;
    }

    /// <summary>지정된 표시 모드(Forced 또는 Notification)의 최우선 대기 컷신을 비파괴 조회한다.</summary>
    public bool TryPeekCutscene(CutsceneDisplayMode displayMode, out NarrativePresentation? item)
    {
        for (int i = 0; i < _cutsceneQueue.Count; i++)
        {
            if (_cutsceneQueue[i].DisplayMode == displayMode)
            {
                item = _cutsceneQueue[i];
                return true;
            }
        }
        item = null;
        return false;
    }

    /// <summary>지정된 표시 모드의 대기 컷신 개수를 반환한다.</summary>
    public int CountPendingCutscenes(CutsceneDisplayMode displayMode)
    {
        int count = 0;
        for (int i = 0; i < _cutsceneQueue.Count; i++)
        {
            if (_cutsceneQueue[i].DisplayMode == displayMode)
                count++;
        }
        return count;
    }

    /// <summary>말풍선 큐의 선두 항목을 비파괴 조회한다.</summary>
    public bool TryPeekBubble(out NarrativePresentation? item)
    {
        if (_bubbleQueue.Count > 0)
        {
            item = _bubbleQueue.Peek();
            return true;
        }
        item = null;
        return false;
    }

    /// <summary>
    /// 사용자가 스토리 대화를 끝까지 확인했을 때(마지막 줄 뒤 닫기) 큐에서 제거하고 일지를 읽음 처리하며,
    /// 사연 단계면 확인 처리(효과·완료)한다(15.2절, PHASE3E_TECH 3.1a절). UI는 자동 타이머로 이 메서드를 부르지 않는다.
    /// </summary>
    public bool AcknowledgeBubble(string entryId, IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (_bubbleQueue.Count == 0) return false;
        if (!string.Equals(_bubbleQueue.Peek().EntryId, entryId, StringComparison.Ordinal))
            return false;
        _bubbleQueue.Dequeue();
        StateMutated?.Invoke();
        MarkJournalRead(entryId, sim);
        return true;
    }

    /// <summary>큐 순서와 무관하게 지정한 대화를 말풍선 큐에서 뺀다(일지에서 직접 읽은 경우).</summary>
    private bool RemoveQueuedBubble(string entryId)
    {
        if (!IsPendingStoryDialogue(entryId))
            return false;
        var keep = _bubbleQueue.Where(b => !string.Equals(b.EntryId, entryId, StringComparison.Ordinal)).ToList();
        _bubbleQueue.Clear();
        foreach (var b in keep)
            _bubbleQueue.Enqueue(b);
        return true;
    }

    /// <summary>
    /// 컷신 시청/스킵 완료 시 PendingCutsceneIds와 컷신 큐에서 제거하고 일지를 읽음 처리한다(M7).
    /// sim을 주면 이벤트 확인 정차도 기록한다(afterEventConfirmed가 컷신을 가리킬 때 간격이 0 폴백으로 당겨지지 않게).
    /// </summary>
    public bool CompleteCutscene(string eventId, IStoryHost? sim = null)
    {
        bool removedPending = _pendingCutsceneIds.Remove(eventId);
        int removedQueue = _cutsceneQueue.RemoveAll(c => string.Equals(c.SourceId, eventId, StringComparison.Ordinal));
        SetJournalRead(eventId);
        if (sim is not null)
            RecordEventConfirmed(eventId, sim);

        if (removedPending || removedQueue > 0)
        {
            StateMutated?.Invoke();
            return true;
        }
        return false;
    }

    /// <summary>게임 시작 시 onGameStart 이벤트(오프닝 등)를 평가한다.</summary>
    public void EvaluateStartup(IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!_chaptersBySection.TryGetValue(sim.Section, out var chapter)) return;

        var candidates = chapter.Events
            .Where(e => e.Trigger.Type == StoryTriggerType.OnGameStart && CanFireEvent(e, sim))
            .OrderByDescending(e => e.Priority)
            .ToList();

        foreach (var ev in candidates)
            FireEvent(chapter, ev, sim);
    }

    /// <summary>
    /// 매 스텝 직후 시간 기반 트리거(예: 1시간 첫 승무원)를 평가한다.
    /// H-1: 이미 개통된 이전 장의 미발동 OnElapsedSeconds 이벤트도 함께 평가해
    /// 1시간 전 구간 이동(--dev-story 점프 등)으로 첫 승무원이 영구 누락되지 않게 한다.
    /// </summary>
    public void EvaluateTick(IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (_elapsedEvents.Count == 0) return;

        for (int i = 0; i < _elapsedEvents.Count; i++)
        {
            var (chapter, ev) = _elapsedEvents[i];
            if (chapter.Section > sim.MaxUnlockedSection) continue;
            if (!CanFireEvent(ev, sim)) continue;
            FireEvent(chapter, ev, sim);
        }
    }

    /// <summary>새 구간 개통 시(SectionAdvanced) 해당 장의 진입 이벤트(onGameStart)를 평가한다(M-6).</summary>
    public void OnSectionAdvanced(IStoryHost sim, int newSection)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (_chaptersBySection.TryGetValue(newSection, out var chapter))
        {
            var candidates = chapter.Events
                .Where(e => e.Trigger.Type == StoryTriggerType.OnGameStart && CanFireEvent(e, sim))
                .OrderByDescending(e => e.Priority)
                .ToList();

            foreach (var ev in candidates)
                FireEvent(chapter, ev, sim);
        }
    }

    /// <summary>연료 부족 정지 시 튜토리얼 등 onFuelStall 이벤트를 평가한다.</summary>
    public void OnFuelStalled(IStoryHost sim, int stallCount)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!_chaptersBySection.TryGetValue(sim.Section, out var chapter)) return;

        var candidates = chapter.Events
            .Where(e => e.Trigger.Type == StoryTriggerType.OnFuelStall
                        && (e.Trigger.MinStallCount ?? 1) <= stallCount
                        && CanFireEvent(e, sim))
            .OrderByDescending(e => e.Priority)
            .ToList();

        foreach (var ev in candidates)
            FireEvent(chapter, ev, sim);
    }

    /// <summary>
    /// 일지 항목을 읽음 처리한다. 처음 읽은 항목이면 true. 사연 단계면 확인 처리(효과·완료)하고,
    /// 이벤트면 확인 정차를 기록한다(PHASE3E_TECH 3.1a절).
    /// </summary>
    public bool MarkJournalRead(string entryId, IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool newlyRead = SetJournalRead(entryId);
        ConfirmStoryEntry(entryId, sim);
        RecordEventConfirmed(entryId, sim);
        return newlyRead;
    }

    /// <summary>
    /// 이벤트의 스토리 대화를 확인한 정차를 처음 한 번만 기록한다. 컷신처럼 일지 읽음이 먼저 처리된 경우도 여기서 기록된다.
    /// </summary>
    private void RecordEventConfirmed(string entryId, IStoryHost sim)
    {
        if (string.IsNullOrWhiteSpace(entryId) || !_eventsById.TryGetValue(entryId, out var pair)) return;
        if (!_journal.Any(j => string.Equals(j.EntryId, entryId, StringComparison.Ordinal) && j.IsRead)) return;
        var prog = GetOrCreateProgress(pair.Chapter.ChapterId);
        if (prog.EventConfirmedAtStop.TryAdd(entryId, ConfirmedStopFor(pair.Chapter, sim)))
            StateMutated?.Invoke();
    }

    /// <summary>
    /// 확인 정차로 기록할 값. 다른 구간의 장 항목을 일지에서 읽었으면 현재 구간의 정차 번호가 그 장을 오염시키지 않게 0으로 둔다.
    /// </summary>
    private static int ConfirmedStopFor(StoryChapterData chapter, IStoryHost? sim) =>
        sim is not null && chapter.Section == sim.Section ? Math.Max(0, sim.SectionStops) : 0;

    /// <summary>
    /// 이벤트 대화를 확인한 정차 번호. 기록이 없어도 일지 항목이 읽음이면 0으로 보아(복원·구 데이터)
    /// 이벤트에 묶인 다음 이벤트가 영원히 막히지 않게 한다.
    /// </summary>
    private bool TryGetEventConfirmedStop(string eventId, out int stop)
    {
        stop = 0;
        if (!_eventsById.TryGetValue(eventId, out var pair)) return false;
        if (_chapterProgress.TryGetValue(pair.Chapter.ChapterId, out var prog)
            && prog.EventConfirmedAtStop.TryGetValue(eventId, out stop))
            return true;
        stop = 0;
        return _journal.Any(j => string.Equals(j.EntryId, eventId, StringComparison.Ordinal) && j.IsRead);
    }

    private bool SetJournalRead(string entryId)
    {
        for (int i = 0; i < _journal.Count; i++)
        {
            if (string.Equals(_journal[i].EntryId, entryId, StringComparison.Ordinal))
            {
                // 15.2절: 일지에서 직접 읽은 스토리 대화도 '확인'으로 보고 말풍선 대기열에서 뺀다.
                bool removedBubble = RemoveQueuedBubble(entryId);
                if (_journal[i].IsRead)
                {
                    if (removedBubble)
                        StateMutated?.Invoke();
                    return false;
                }
                _journal[i] = _journal[i] with { IsRead = true };
                StateMutated?.Invoke();
                return true;
            }
        }
        return false;
    }

    /// <summary>일지 '모두 읽음'. 대기 중인 스토리 대화를 비우고, 확인을 기다리던 사연 단계를 모두 확인 처리한다(3.1a절).</summary>
    public void MarkAllJournalRead(IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool changed = false;
        for (int i = 0; i < _journal.Count; i++)
        {
            if (!_journal[i].IsRead)
            {
                _journal[i] = _journal[i] with { IsRead = true };
                changed = true;
            }
        }
        // 15.2절: '모두 읽음'은 사용자가 명시적으로 고른 확인이므로 대기 중인 스토리 대화도 함께 비운다.
        if (_bubbleQueue.Count > 0)
        {
            _bubbleQueue.Clear();
            changed = true;
        }
        if (changed)
            StateMutated?.Invoke();

        foreach (var prog in _chapterProgress.Values.ToList())
        {
            if (prog.ActiveStory is { IsCurrentStepConfirmed: false } active)
                ConfirmStoryEntry(StoryStepEntryId(active.StoryId, active.CurrentStep), sim);
        }

        foreach (var entry in _journal.ToList())
            RecordEventConfirmed(entry.EntryId, sim);
    }

    /// <summary>현재 구간의 공방 감정 조율 장치 상태를 조회한다.</summary>
    public EmotionTunerStatus? GetEmotionTunerStatus(IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!_chaptersBySection.TryGetValue(sim.Section, out var chapter) || chapter.Emotion is not { } emo)
            return null;

        int completedStories = emo.RequiredStoryIds.Count(id => _completedStoryIds.Contains(id));
        int collectedMaterials = emo.RequiredMaterials.Count(id => _collectedMaterials.Contains(id));
        int minStops = emo.MinSectionStops ?? 0;
        double gearCost = emo.TunerGearCost ?? EconomyRules.EmotionTunerCost(chapter.Section);
        bool isUnlocked = _unlockedEmotionIds.Contains(emo.Id);

        string? block = null;
        if (isUnlocked) block = "이미 해금된 감정입니다.";
        else if (completedStories < emo.RequiredStoryIds.Count) block = $"핵심 사연 진행 중 ({completedStories}/{emo.RequiredStoryIds.Count})";
        else if (collectedMaterials < emo.RequiredMaterials.Count) block = $"감정 재료 부족 ({collectedMaterials}/{emo.RequiredMaterials.Count})";
        else if (sim.SectionStops < minStops) block = $"정차 횟수 부족 ({sim.SectionStops}/{minStops})";
        else if (!sim.CanSpendGears(gearCost)) block = $"톱니 부족 ({sim.Gears:0}/{gearCost:0})";

        return new EmotionTunerStatus(
            emo.Id,
            emo.Name,
            completedStories,
            emo.RequiredStoryIds.Count,
            collectedMaterials,
            emo.RequiredMaterials.Count,
            sim.SectionStops,
            minStops,
            gearCost,
            sim.Gears,
            isUnlocked,
            block is null,
            block);
    }

    /// <summary>
    /// 감정 조율을 원자적으로 실행한다.
    /// L-1: 현재 구간(sim.Section)의 장에 속한 감정만 해금 허용(타 구간 감정 오조율 차단).
    /// L-3: 6구간(「사랑」)처럼 CanAdvanceSection=false인 마지막 구간은 AdvanceSection 없이 정상 해금.
    /// M-7: 클라이맥스 컷신은 컷신 큐 단일 경로로만 등록하며 반환값의 ClimaxCutscene은 정보용이다.
    /// </summary>
    public EmotionUnlockResult TryUnlockEmotion(string emotionId, IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (string.IsNullOrWhiteSpace(emotionId))
            return new EmotionUnlockResult(false, EmotionUnlockFailure.UnknownEmotion, null, false);

        StoryChapterData? chapter = _chaptersBySection.Values
            .FirstOrDefault(c => c.Emotion is { } e && string.Equals(e.Id, emotionId, StringComparison.Ordinal));
        if (chapter?.Emotion is not { } emo)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.UnknownEmotion, null, false);

        if (_unlockedEmotionIds.Contains(emo.Id))
            return new EmotionUnlockResult(false, EmotionUnlockFailure.AlreadyUnlocked, null, false);

        // L-1: 현재 열차가 위치한 구간과 감정 소속 구간 일치 검사
        if (chapter.Section != sim.Section)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.WrongSection, null, false);

        // 사연 완료 = 마지막 단계(배웅 대사)를 확인함(PHASE3E_TECH 3.1절). 읽기 전에 조율해 해금 장면 뒤에 배웅이 뜨는 일이 없다(교차 검토 M1).
        if (emo.RequiredStoryIds.Any(id => !_completedStoryIds.Contains(id)))
            return new EmotionUnlockResult(false, EmotionUnlockFailure.StoriesIncomplete, null, false);

        if (emo.RequiredMaterials.Any(id => !_collectedMaterials.Contains(id)))
            return new EmotionUnlockResult(false, EmotionUnlockFailure.MaterialsMissing, null, false);

        int minStops = emo.MinSectionStops ?? 0;
        if (sim.SectionStops < minStops)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.InsufficientSectionStops, null, false);

        double gearCost = emo.TunerGearCost ?? EconomyRules.EmotionTunerCost(chapter.Section);
        var spend = sim.SpendGears(gearCost);
        if (!spend.Succeeded)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.InsufficientGears, null, false);

        _unlockedEmotionIds.Add(emo.Id);
        if (!string.IsNullOrWhiteSpace(emo.GirlStateAfter))
            GirlMoodState = emo.GirlStateAfter;

        if (!string.IsNullOrWhiteSpace(emo.RewardCrewId) && _crewDefsById.TryGetValue(emo.RewardCrewId, out var crewDef))
            sim.AddCrew(crewDef.Id, crewDef.Name, preferredZone: crewDef.PreferredZone);

        bool advanced = sim.CanAdvanceSection && sim.AdvanceSection();

        NarrativePresentation? climax = null;
        if (_eventsById.TryGetValue(emo.ClimaxEventId, out var pair))
            climax = FireEvent(pair.Chapter, pair.Event, sim);

        StateMutated?.Invoke();
        return new EmotionUnlockResult(true, EmotionUnlockFailure.None, climax, advanced);
    }

    private bool CanFireEvent(StoryEventDef ev, IStoryHost sim)
    {
        if (ev.Once && _firedEventIds.Contains(ev.Id)) return false;

        var tr = ev.Trigger;
        if (tr.Section is { } reqSec && sim.Section != reqSec) return false;
        if (tr.MinSectionStops is { } minStops && sim.SectionStops < minStops) return false;
        if (tr.MaxSectionStops is { } maxStops && sim.SectionStops > maxStops) return false;
        if (tr.MinElapsedSeconds is { } minSec && sim.ElapsedSeconds + 1e-9 < minSec) return false;
        if (tr.MinStallCount is { } minStall && sim.StallCount < minStall) return false;

        foreach (var flag in tr.RequiredFlags)
        {
            if (!_flags.Contains(flag)) return false;
        }
        foreach (var storyId in tr.RequiredCompletedStories)
        {
            if (!_completedStoryIds.Contains(storyId)) return false;
        }

        // 3.3절: 사연 확인 기준 트리거. 확인 정차 + stopsAfterConfirm 이후 첫 도착(1 = 바로 다음 정류장)
        if (!string.IsNullOrWhiteSpace(tr.AfterStoryConfirmed))
        {
            if (!TryGetStoryConfirmedStop(tr.AfterStoryConfirmed, out int confirmedAt)) return false;
            if (sim.SectionStops < confirmedAt + Math.Max(1, tr.StopsAfterConfirm)) return false;
        }

        // 이벤트 확인 기준 트리거(예: 브람 만남을 읽은 다음 정류장에서 합류)
        if (!string.IsNullOrWhiteSpace(tr.AfterEventConfirmed))
        {
            if (!TryGetEventConfirmedStop(tr.AfterEventConfirmed, out int confirmedAt)) return false;
            if (sim.SectionStops < confirmedAt + Math.Max(1, tr.StopsAfterConfirm)) return false;
        }
        return true;
    }

    private NarrativePresentation FireEvent(StoryChapterData chapter, StoryEventDef ev, IStoryHost sim)
    {
        if (ev.Once) _firedEventIds.Add(ev.Id);
        if (!string.IsNullOrWhiteSpace(ev.GirlStateAfter))
            GirlMoodState = ev.GirlStateAfter;

        ApplyEffects(ev.Effects, sim);

        bool isCutsceneChannel = ev.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial;
        var tier = isCutsceneChannel ? DialoguePresentation.Story : ResolvePresentation(ev);
        bool isAmbientTier = tier == DialoguePresentation.Ambient;
        RecordJournal(ev.Id, ev.Id, ev.Kind, ev.Title, ev.Lines, sim.ElapsedSeconds, isRead: isAmbientTier);
        // 일상 대화 등급 이벤트는 기록 순간 읽음이므로 그때 확인으로 본다
        if (isAmbientTier)
            RecordEventConfirmed(ev.Id, sim);

        // L-7: 부재 모드(IsAway=true)에서는 컷신·튜토리얼도 알림 쿨다운을 소비하지 않고 무음으로만 대기 등록
        // 15.1절: 일상 대화는 알림을 주지 않으므로 쿨다운도 소비하지 않는다
        bool playSound = !IsAway && !isAmbientTier && ConsumeAlertCooldown(ev.BypassAlertCooldown, sim.ElapsedSeconds);

        var presentation = new NarrativePresentation(
            ev.Id,
            ev.Id,
            ev.Kind,
            ev.DisplayMode,
            ev.Title,
            ev.Lines,
            playSound,
            sim.ElapsedSeconds,
            ev.Priority,
            tier);

        if (isCutsceneChannel)
        {
            if (!_pendingCutsceneIds.Contains(ev.Id))
                _pendingCutsceneIds.Add(ev.Id);
            EnqueueCutscene(presentation);
        }
        else if (!isAmbientTier)
        {
            // 15.2절: 부재(잠금) 중에도 스토리 대화는 대기열에 쌓아 복귀 뒤 알림으로 확인받는다.
            EnqueueStoryBubble(presentation);
        }

        StateMutated?.Invoke();
        return presentation;
    }

    private static DialoguePresentation ResolvePresentation(StoryEventDef ev) =>
        DialoguePresentationRules.Resolve(ev.Kind, ev.Presentation);

    private void EnqueueStoryBubble(NarrativePresentation item)
    {
        if (IsPendingStoryDialogue(item.EntryId))
            return;
        _bubbleQueue.Enqueue(item);
        if (item.PlayAlertSound)
            NarrativeAlertRaised?.Invoke(item);
    }

    private void ApplyEffects(List<StoryEffectDef> effects, IStoryHost? sim)
    {
        foreach (var eff in effects)
        {
            switch (eff.Type)
            {
                case StoryEffectType.SetFlag when !string.IsNullOrWhiteSpace(eff.TargetId):
                    _flags.Add(eff.TargetId);
                    break;
                case StoryEffectType.AddCrew when !string.IsNullOrWhiteSpace(eff.TargetId):
                    if (sim is not null && _crewDefsById.TryGetValue(eff.TargetId, out var crew))
                        sim.AddCrew(crew.Id, crew.Name, preferredZone: crew.PreferredZone);
                    break;
                case StoryEffectType.GrantMemoryFragments when eff.Amount > 0:
                    MemoryFragments += eff.Amount;
                    break;
                case StoryEffectType.GrantMaterial when !string.IsNullOrWhiteSpace(eff.TargetId):
                    _collectedMaterials.Add(eff.TargetId);
                    break;
            }
        }
    }

    private void RecordJournal(
        string entryId,
        string sourceId,
        NarrativeKind kind,
        string title,
        List<DialogueLine> lines,
        double elapsedSeconds,
        bool isRead = false)
    {
        if (!_journalEntryIds.Add(entryId)) return;
        _journal.Add(new JournalEntry(
            entryId,
            sourceId,
            kind,
            title,
            lines.ToList(),
            elapsedSeconds,
            IsRead: isRead));
    }

    private bool ConsumeAlertCooldown(bool bypassCooldown, double elapsedSeconds)
    {
        if (bypassCooldown || elapsedSeconds - _lastAlertElapsedSeconds >= EconomyRules.AlertCooldownSeconds)
        {
            _lastAlertElapsedSeconds = elapsedSeconds;
            return true;
        }
        return false;
    }

    // L-8: 동일 우선순위 컷신의 삽입 순서를 보존하는 안정 삽입
    private void EnqueueCutscene(NarrativePresentation item, bool emitAlert = true)
    {
        if (_cutsceneQueue.Any(c => string.Equals(c.SourceId, item.SourceId, StringComparison.Ordinal)))
            return;
        int insertAt = _cutsceneQueue.Count;
        for (int i = 0; i < _cutsceneQueue.Count; i++)
        {
            if (_cutsceneQueue[i].Priority < item.Priority)
            {
                insertAt = i;
                break;
            }
        }
        _cutsceneQueue.Insert(insertAt, item);
        if (emitAlert && item.PlayAlertSound)
            NarrativeAlertRaised?.Invoke(item);
    }

    private MutableChapterProgress GetOrCreateProgress(string chapterId)
    {
        if (!_chapterProgress.TryGetValue(chapterId, out var prog))
        {
            prog = new MutableChapterProgress();
            _chapterProgress[chapterId] = prog;
        }
        return prog;
    }
}
