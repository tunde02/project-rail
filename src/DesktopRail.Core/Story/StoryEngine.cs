namespace DesktopRail.Core.Story;

/// <summary>
/// 다장 확장 가능한 데이터 주도 스토리 엔진(Godot 비의존, docs/PHASE3_TECH.md 3절).
/// - 분리된 비파괴 큐: 컷신 큐(Peek/CompleteCutscene + PendingCutsceneIds, 안정 정렬) / 말풍선 큐(Peek/AcknowledgeBubble) (H3, M7, L-8)
/// - 부재 모드(IsAway): 잠금 중 모든 이벤트 쿨다운 비소비, 말풍선은 일지 전용 기록 (M4, L-7)
/// - 다장 지원 및 전역/장별 스냅샷 분리 + 다장 간 ID 중복 차단 (M8, L-6)
/// - 시간 이벤트 구간 이월 평가 (H-1) 및 섹션 일치 가드 (L-1)
/// - 대본 변경 후 세이브 복원 정합 보전 (M3, L-4)
/// </summary>
public sealed class StoryEngine
{
    private sealed class MutableChapterProgress
    {
        public ActiveStoryProgress? ActiveStory;
        public int AmbientCursor;
        /// <summary>사연 ID → 마지막 단계를 확인한 구간 정차 번호(PHASE3E_TECH 3.1a절).</summary>
        public readonly Dictionary<string, int> StoryConfirmedAtStop = new(StringComparer.Ordinal);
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

    public IReadOnlyList<StoryChapterData> GetLoadedChapters() => _orderedChapters;

    public StoryChapterData? GetChapterForSection(int section) =>
        _chaptersBySection.TryGetValue(section, out var ch) ? ch : null;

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
    public bool AcknowledgeBubble(string entryId, TrainSimulation sim)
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

    /// <summary>컷신 시청/스킵 완료 시 PendingCutsceneIds와 컷신 큐에서 제거하고 일지를 읽음 처리한다(M7).</summary>
    public bool CompleteCutscene(string eventId)
    {
        bool removedPending = _pendingCutsceneIds.Remove(eventId);
        int removedQueue = _cutsceneQueue.RemoveAll(c => string.Equals(c.SourceId, eventId, StringComparison.Ordinal));
        SetJournalRead(eventId);

        if (removedPending || removedQueue > 0)
        {
            StateMutated?.Invoke();
            return true;
        }
        return false;
    }

    /// <summary>게임 시작 시 onGameStart 이벤트(오프닝 등)를 평가한다.</summary>
    public void EvaluateStartup(TrainSimulation sim)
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
    public void EvaluateTick(TrainSimulation sim)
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
    public void OnSectionAdvanced(TrainSimulation sim, int newSection)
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

    /// <summary>
    /// 정류장 도착 시 핵심 대화(승무원 합류·전조·컷신·그 밖의 정류장 이벤트·사연 단계)를 우선순위대로 하나만 띄우고,
    /// 일상 대화 등급 이벤트와 일반 정차 앰비언트를 평가한다(PHASE3E_TECH 3.4절, A5).
    /// 고르지 못한 핵심 대화는 발동 조건이 그대로 남아 다음 도착에서 다시 평가된다. 정차는 늘리지 않는다(3.1절).
    /// </summary>
    public StationArrivalNarrativeResult OnStationArrived(TrainSimulation sim, StationArrivalEventArgs arrival)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!_chaptersBySection.TryGetValue(arrival.Section, out var chapter))
        {
            LastStationArrivalResult = StationArrivalNarrativeResult.Empty;
            return StationArrivalNarrativeResult.Empty;
        }

        var arrivalEvents = chapter.Events
            .Where(e => e.Trigger.Type == StoryTriggerType.OnStationArrival && CanFireEvent(e, sim))
            .ToList();
        var coreEvent = arrivalEvents
            .Where(e => CoreDialogueRank(e) is not null)
            .OrderBy(e => CoreDialogueRank(e))
            .ThenByDescending(e => e.Priority)
            .FirstOrDefault();
        // 일상 대화 등급 이벤트는 일지에만 남는 대화라 한 정류장 하나 규칙과 무관하게 발동한다
        var ambientTierEvents = arrivalEvents
            .Where(e => CoreDialogueRank(e) is null)
            .OrderByDescending(e => e.Priority)
            .ToList();

        string? coreEntryId = null;
        if (coreEvent is not null)
        {
            FireEvent(chapter, coreEvent, sim);
            coreEntryId = coreEvent.Id;
        }

        bool storyDelivered = false;
        if (FindDeliverableStoryStep(chapter, arrival) is { } next)
        {
            bool isStoryTier = ResolveStoryPresentation(next.Story) == DialoguePresentation.Story;
            // ④ 사연 단계는 다른 핵심 대화가 없는 도착에서만 전달한다. 일상 대화 등급 사연은 대화를 띄우지 않으므로 겹쳐도 된다.
            if (!isStoryTier || coreEntryId is null)
            {
                string entryId = DeliverStoryStep(chapter, next.Story, next.Step, sim);
                storyDelivered = true;
                if (isStoryTier)
                    coreEntryId = entryId;
            }
        }

        foreach (var ev in ambientTierEvents)
            FireEvent(chapter, ev, sim);

        // 사연·정차 이벤트가 하나도 없는 일반 정차에만 앰비언트 대사 출력 (M8: 해당 구간 장에서만)
        if (!storyDelivered && arrivalEvents.Count == 0)
            EmitAmbientLine(chapter, sim, arrival.StationIndex);

        var result = coreEntryId is null
            ? StationArrivalNarrativeResult.Empty
            : new StationArrivalNarrativeResult(coreEntryId);
        LastStationArrivalResult = result;
        return result;
    }

    /// <summary>
    /// 정류장 도착 이벤트의 핵심 대화 등급(작을수록 먼저, PHASE3E_TECH 3.4절). 일상 대화 등급이면 null.
    /// ① 승무원 합류(addCrew 효과) → ② 전조·컷신 → ③ 그 밖의 정류장 이벤트. ④ 사연 단계는 이벤트가 없을 때만.
    /// </summary>
    private static int? CoreDialogueRank(StoryEventDef ev)
    {
        bool isCutsceneChannel = ev.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial;
        if (!isCutsceneChannel && ResolvePresentation(ev) == DialoguePresentation.Ambient)
            return null;
        if (ev.Effects.Any(e => e.Type == StoryEffectType.AddCrew))
            return 0;
        if (ev.Kind is NarrativeKind.Foreshadow or NarrativeKind.Cutscene)
            return 1;
        return 2;
    }

    /// <summary>연료 부족 정지 시 튜토리얼 등 onFuelStall 이벤트를 평가한다.</summary>
    public void OnFuelStalled(TrainSimulation sim, int stallCount)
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
    /// 일지 항목을 읽음 처리한다. 처음 읽은 항목이면 true. 사연 단계면 확인 처리(효과·완료)한다(PHASE3E_TECH 3.1a절).
    /// </summary>
    public bool MarkJournalRead(string entryId, TrainSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool newlyRead = SetJournalRead(entryId);
        ConfirmStoryEntry(entryId, sim);
        return newlyRead;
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
    public void MarkAllJournalRead(TrainSimulation sim)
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
    }

    /// <summary>현재 구간의 공방 감정 조율 장치 상태를 조회한다.</summary>
    public EmotionTunerStatus? GetEmotionTunerStatus(TrainSimulation sim)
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
    public EmotionUnlockResult TryUnlockEmotion(string emotionId, TrainSimulation sim)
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
            sim.AddCrew(crewDef.Id, crewDef.Name);

        bool advanced = sim.CanAdvanceSection && sim.AdvanceSection();

        NarrativePresentation? climax = null;
        if (_eventsById.TryGetValue(emo.ClimaxEventId, out var pair))
            climax = FireEvent(pair.Chapter, pair.Event, sim);

        StateMutated?.Invoke();
        return new EmotionUnlockResult(true, EmotionUnlockFailure.None, climax, advanced);
    }

    public StoryStateSnapshot CaptureSnapshot()
    {
        var chapterSnapshots = new Dictionary<string, ChapterProgressSnapshot>(StringComparer.Ordinal);
        foreach (var (chapterId, prog) in _chapterProgress)
        {
            chapterSnapshots[chapterId] = new ChapterProgressSnapshot
            {
                ActiveStory = prog.ActiveStory,
                AmbientCursor = prog.AmbientCursor,
                StoryConfirmedAtStop = new Dictionary<string, int>(prog.StoryConfirmedAtStop, StringComparer.Ordinal),
            };
        }

        return new StoryStateSnapshot
        {
            GirlMoodState = GirlMoodState,
            MemoryFragments = Math.Max(0, MemoryFragments),
            FiredEventIds = _firedEventIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            CompletedStoryIds = _completedStoryIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            CollectedMaterials = _collectedMaterials.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            UnlockedEmotionIds = _unlockedEmotionIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            Flags = _flags.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            PendingCutsceneIds = _pendingCutsceneIds.ToList(),
            ViewedCodexIds = _viewedCodexIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            PendingStoryDialogueIds = _bubbleQueue.Select(b => b.EntryId).ToList(),
            Journal = _journal.ToList(),
            LastAlertElapsedSeconds = SnapshotJson.SanitizeFinite(_lastAlertElapsedSeconds, StoryStateSnapshot.DefaultLastAlertElapsedSeconds),
            ChapterProgress = chapterSnapshots,
        };
    }

    /// <summary>
    /// 스냅샷에서 스토리 상태를 복원한다. 대본 수정 후 복원 정합 규칙(M3, M-1, L-4)을 포함한다.
    /// </summary>
    public void RestoreSnapshot(StoryStateSnapshot snapshot, TrainSimulation? sim = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _firedEventIds.Clear();
        _completedStoryIds.Clear();
        _collectedMaterials.Clear();
        _unlockedEmotionIds.Clear();
        _flags.Clear();
        _viewedCodexIds.Clear();
        _pendingCutsceneIds.Clear();
        _journal.Clear();
        _journalEntryIds.Clear();
        _cutsceneQueue.Clear();
        _bubbleQueue.Clear();
        LastStationArrivalResult = null;

        GirlMoodState = string.IsNullOrWhiteSpace(snapshot.GirlMoodState) ? "emotionless" : snapshot.GirlMoodState;
        MemoryFragments = Math.Max(0, snapshot.MemoryFragments);
        _lastAlertElapsedSeconds = SnapshotJson.SanitizeFinite(snapshot.LastAlertElapsedSeconds, StoryStateSnapshot.DefaultLastAlertElapsedSeconds);

        foreach (var id in snapshot.FiredEventIds ?? new())
            if (!string.IsNullOrWhiteSpace(id)) _firedEventIds.Add(id);
        foreach (var id in snapshot.CompletedStoryIds ?? new())
            if (!string.IsNullOrWhiteSpace(id)) _completedStoryIds.Add(id);
        foreach (var id in snapshot.CollectedMaterials ?? new())
            if (!string.IsNullOrWhiteSpace(id)) _collectedMaterials.Add(id);
        foreach (var id in snapshot.UnlockedEmotionIds ?? new())
            if (!string.IsNullOrWhiteSpace(id)) _unlockedEmotionIds.Add(id);
        foreach (var id in snapshot.Flags ?? new())
            if (!string.IsNullOrWhiteSpace(id)) _flags.Add(id);
        foreach (var id in snapshot.ViewedCodexIds ?? new())
            if (!string.IsNullOrWhiteSpace(id)) _viewedCodexIds.Add(id.Trim());

        foreach (var entry in snapshot.Journal ?? new())
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.EntryId)) continue;
            if (_journalEntryIds.Add(entry.EntryId))
                _journal.Add(entry);
        }

        // 장별 상태 복원 + 대본 변경 정합 보정(M3, M-1, L-4)
        foreach (var prog in _chapterProgress.Values)
        {
            prog.ActiveStory = null;
            prog.AmbientCursor = 0;
            prog.StoryConfirmedAtStop.Clear();
        }

        foreach (var (chapterId, savedProg) in snapshot.ChapterProgress ?? new())
        {
            if (savedProg is null || !_chaptersById.ContainsKey(chapterId)) continue;
            var prog = GetOrCreateProgress(chapterId);
            prog.AmbientCursor = Math.Max(0, savedProg.AmbientCursor);
            foreach (var (storyId, stop) in savedProg.StoryConfirmedAtStop ?? new())
            {
                if (!string.IsNullOrWhiteSpace(storyId) && _storiesById.ContainsKey(storyId))
                    prog.StoryConfirmedAtStop[storyId] = Math.Max(0, stop);
            }

            if (savedProg.ActiveStory is { } active)
            {
                if (string.IsNullOrWhiteSpace(active.StoryId)
                    || !_storiesById.TryGetValue(active.StoryId, out var pair)
                    || !string.Equals(pair.Chapter.ChapterId, chapterId, StringComparison.Ordinal))
                {
                    // 삭제/개명된 사연 ID 폐기
                    prog.ActiveStory = null;
                }
                else if (active.CurrentStep <= 0)
                {
                    // L-4: CurrentStep <= 0(손상)은 1단계 건너뜀을 막기 위해 사연 미시작(null)으로 안전 복구
                    prog.ActiveStory = null;
                }
                else if (_completedStoryIds.Contains(active.StoryId)
                         || active.CurrentStep > pair.Story.Steps.Count
                         || (active.IsCurrentStepConfirmed && active.CurrentStep >= pair.Story.Steps.Count))
                {
                    // 3.1a절: 마지막 단계가 전달됐지만 아직 안 읽은 상태는 완료가 아니다. 확인했거나
                    // 스텝 축소로 저장 위치가 사라진 사연만 완료 처리 + 보상 재료 보전
                    _completedStoryIds.Add(active.StoryId);
                    EnsureStoryMaterialsPreserved(pair.Story);
                    prog.ActiveStory = null;
                }
                else
                {
                    prog.ActiveStory = new ActiveStoryProgress(active.StoryId, active.CurrentStep, active.IsCurrentStepConfirmed);
                }
            }
        }

        // 완료된 모든 사연의 필수 보상 재료 보전(M3)
        foreach (var storyId in _completedStoryIds)
        {
            if (_storiesById.TryGetValue(storyId, out var pair))
                EnsureStoryMaterialsPreserved(pair.Story);
        }

        // 복원 시점 이전 조건의 소급 발동 방지(M3)
        if (sim is not null && _chaptersBySection.TryGetValue(sim.Section, out var activeChapter))
        {
            foreach (var ev in activeChapter.Events)
            {
                if (!ev.Once || _firedEventIds.Contains(ev.Id) || !ev.Trigger.SkipRetroactiveOnRestore)
                    continue;

                bool passedStop = ev.Trigger.MinSectionStops is { } minS && sim.SectionStops > minS;
                bool passedTime = ev.Trigger.MinElapsedSeconds is { } minE && sim.ElapsedSeconds > minE;
                if (passedStop || passedTime)
                    _firedEventIds.Add(ev.Id);
            }
        }

        // 미완료 컷신 복원(M7: 삭제된 ID는 폐기, 유효한 컷신은 큐에 안정 정렬 재적재)
        double occurredAt = sim?.ElapsedSeconds ?? 0.0;
        foreach (var cutId in snapshot.PendingCutsceneIds ?? new())
        {
            if (string.IsNullOrWhiteSpace(cutId) || !_eventsById.TryGetValue(cutId, out var pair)) continue;
            if (_pendingCutsceneIds.Contains(cutId)) continue;
            _pendingCutsceneIds.Add(cutId);
            var ev = pair.Event;
            EnqueueCutscene(new NarrativePresentation(
                ev.Id,
                ev.Id,
                ev.Kind,
                ev.DisplayMode,
                ev.Title,
                ev.Lines,
                PlayAlertSound: !IsAway,
                occurredAt,
                ev.Priority));
        }

        // 15.4절: 확인 대기 중이던 스토리 대화를 큐 순서대로 되살린다(일지에 미확인으로 남은 항목만, 고아·읽음 ID는 폐기).
        foreach (var rawId in snapshot.PendingStoryDialogueIds ?? new())
        {
            if (string.IsNullOrWhiteSpace(rawId)) continue;
            EnqueueBubbleFromJournal(rawId.Trim());
        }

        // 3.1a절 교착 방지: 확인 대기 중인 사연 단계의 일지 항목이 이미 읽음이거나 없으면 다시 읽을 길이 없으므로 확인 처리한다.
        if (sim is not null)
        {
            foreach (var prog in _chapterProgress.Values.ToList())
            {
                if (prog.ActiveStory is not { IsCurrentStepConfirmed: false } active) continue;
                string entryId = StoryStepEntryId(active.StoryId, active.CurrentStep);
                var entry = _journal.FirstOrDefault(j => string.Equals(j.EntryId, entryId, StringComparison.Ordinal));
                if (entry is null || entry.IsRead)
                    ConfirmStoryEntry(entryId, sim);
            }
        }
    }

    /// <summary>미확인 일지 항목을 스토리 대화 말풍선으로 대기열에 다시 넣는다. 컷신 채널·읽음·없는 항목은 건너뛴다.</summary>
    private bool EnqueueBubbleFromJournal(string entryId)
    {
        var entry = _journal.FirstOrDefault(j => string.Equals(j.EntryId, entryId, StringComparison.Ordinal));
        if (entry is null || entry.IsRead || entry.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial)
            return false;
        if (IsPendingStoryDialogue(entry.EntryId))
            return true;
        _bubbleQueue.Enqueue(new NarrativePresentation(
            entry.EntryId,
            entry.SourceId,
            entry.Kind,
            CutsceneDisplayMode.Notification,
            entry.Title,
            entry.Lines,
            PlayAlertSound: false,
            entry.OccurredAtElapsedSeconds,
            Priority: 50,
            DialoguePresentation.Story));
        return true;
    }

    private static string StoryStepEntryId(string storyId, int stepIndex) => $"{storyId}#step{stepIndex}";

    private static DialoguePresentation ResolveStoryPresentation(PassengerStoryDef story) =>
        DialoguePresentationRules.Resolve(NarrativeKind.PassengerStory, story.Presentation);

    /// <summary>
    /// 이번 도착에서 전달할 수 있는 사연 단계를 찾는다(PHASE3E_TECH 3.1·3.2절, 무부작용에 가깝게 조회만).
    /// - 진행 중인 사연: 지금 단계를 확인했을 때만 다음 단계.
    /// - 새 사연: 아직 끝나지 않은 첫 사연. 정준 시작(startAtSectionStop) 이후이고, 앞 사연이 있으면
    ///   (앞 사연 마지막 단계를 확인한 정차 + 앞 사연 길이 + 1) 이후여야 한다. 사이에 일반 정차가 사연 길이만큼 들어간다.
    /// </summary>
    private (PassengerStoryDef Story, PassengerStoryStepDef Step)? FindDeliverableStoryStep(StoryChapterData chapter, StationArrivalEventArgs arrival)
    {
        var prog = GetOrCreateProgress(chapter.ChapterId);
        if (prog.ActiveStory is { } active)
        {
            if (_storiesById.TryGetValue(active.StoryId, out var pair))
            {
                if (!active.IsCurrentStepConfirmed) return null;
                var nextStep = pair.Story.Steps.FirstOrDefault(s => s.StepIndex == active.CurrentStep + 1);
                if (nextStep is not null) return (pair.Story, nextStep);
                // 확인했는데 다음 단계가 없다(대본 축소 등): 완료로 정리하고 다음 사연을 본다
                CompleteStory(prog, pair.Story, arrival.SectionStops);
            }
            else
            {
                prog.ActiveStory = null;
            }
        }

        var ordered = chapter.PassengerStories.OrderBy(s => s.StartAtSectionStop).ToList();
        int idx = ordered.FindIndex(s => !_completedStoryIds.Contains(s.Id));
        if (idx < 0) return null;
        var story = ordered[idx];
        if (story.StartAtSectionStop > arrival.SectionStops) return null;
        if (idx > 0)
        {
            var prev = ordered[idx - 1];
            if (TryGetStoryConfirmedStop(prev.Id, out int confirmedAt)
                && arrival.SectionStops < confirmedAt + prev.Steps.Count + 1)
                return null;
        }

        var first = story.Steps.FirstOrDefault(s => s.StepIndex == 1);
        return first is null ? null : (story, first);
    }

    /// <summary>사연 단계를 전달한다(일지 기록 + 스토리 대화 대기열). 효과·완료는 확인 순간에 처리한다(3.1절).</summary>
    private string DeliverStoryStep(StoryChapterData chapter, PassengerStoryDef story, PassengerStoryStepDef step, TrainSimulation sim)
    {
        var prog = GetOrCreateProgress(chapter.ChapterId);
        prog.ActiveStory = new ActiveStoryProgress(story.Id, step.StepIndex, IsCurrentStepConfirmed: false);

        string entryId = StoryStepEntryId(story.Id, step.StepIndex);
        string title = $"{story.Title} ({step.StepIndex}/{story.Steps.Count})";
        bool isStory = ResolveStoryPresentation(story) == DialoguePresentation.Story;
        RecordJournal(entryId, story.Id, NarrativeKind.PassengerStory, title, step.Lines, sim.ElapsedSeconds, isRead: !isStory);

        if (isStory)
        {
            // 15.2절: 부재(잠금) 중에도 스토리 대화는 대기열에 쌓고(무음·쿨다운 비소비), 복귀 뒤 알림으로 확인받는다.
            bool playSound = !IsAway && ConsumeAlertCooldown(step.BypassAlertCooldown || step.IsFarewell, sim.ElapsedSeconds);
            EnqueueStoryBubble(new NarrativePresentation(
                entryId,
                story.Id,
                NarrativeKind.PassengerStory,
                CutsceneDisplayMode.Notification,
                title,
                step.Lines,
                playSound,
                sim.ElapsedSeconds,
                story.Priority,
                DialoguePresentation.Story));
        }
        else
        {
            // 3.1절: 일상 대화 등급 사연 단계는 기록 순간 읽음이므로 도착 순간 바로 확인 처리한다.
            ConfirmStoryEntry(entryId, sim);
        }

        StateMutated?.Invoke();
        return entryId;
    }

    /// <summary>
    /// 사연 단계 확인의 단일 경로(PHASE3E_TECH 3.1a절). 말풍선 넘김·일지 읽음·모두 읽음·일상 대화 등급 도착이 모두 여기를 탄다.
    /// 확인을 기다리는 지금 단계면 효과를 적용하고 확인 표시하며, 마지막 단계면 사연을 완료하고 확인 정차를 기록한다.
    /// 사연 단계가 아니거나 이미 확인한 항목이면 아무것도 하지 않는다.
    /// </summary>
    private bool ConfirmStoryEntry(string entryId, TrainSimulation sim)
    {
        if (string.IsNullOrWhiteSpace(entryId)) return false;
        foreach (var prog in _chapterProgress.Values)
        {
            if (prog.ActiveStory is not { IsCurrentStepConfirmed: false } active) continue;
            if (!string.Equals(StoryStepEntryId(active.StoryId, active.CurrentStep), entryId, StringComparison.Ordinal)) continue;
            if (!_storiesById.TryGetValue(active.StoryId, out var pair)) return false;

            var step = pair.Story.Steps.FirstOrDefault(s => s.StepIndex == active.CurrentStep);
            if (step is not null)
                ApplyEffects(step.Effects, sim);

            if (step is null || step.IsFarewell || active.CurrentStep >= pair.Story.Steps.Count)
                CompleteStory(prog, pair.Story, sim.SectionStops);
            else
                prog.ActiveStory = active with { IsCurrentStepConfirmed = true };

            StateMutated?.Invoke();
            return true;
        }
        return false;
    }

    private void CompleteStory(MutableChapterProgress prog, PassengerStoryDef story, int confirmedAtStop)
    {
        _completedStoryIds.Add(story.Id);
        prog.ActiveStory = null;
        prog.StoryConfirmedAtStop[story.Id] = Math.Max(0, confirmedAtStop);
    }

    /// <summary>
    /// 사연의 마지막 단계를 확인한 정차 번호. 완료됐지만 기록이 없으면(대본 축소로 복원 중 완료 등) 0으로 보아
    /// 다음 사연·사연에 묶인 이벤트가 영원히 막히지 않게 한다.
    /// </summary>
    private bool TryGetStoryConfirmedStop(string storyId, out int stop)
    {
        stop = 0;
        if (!_storiesById.TryGetValue(storyId, out var pair)) return false;
        if (_chapterProgress.TryGetValue(pair.Chapter.ChapterId, out var prog)
            && prog.StoryConfirmedAtStop.TryGetValue(storyId, out stop))
            return true;
        stop = 0;
        return _completedStoryIds.Contains(storyId);
    }

    private bool CanFireEvent(StoryEventDef ev, TrainSimulation sim)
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
        return true;
    }

    private NarrativePresentation FireEvent(StoryChapterData chapter, StoryEventDef ev, TrainSimulation sim)
    {
        if (ev.Once) _firedEventIds.Add(ev.Id);
        if (!string.IsNullOrWhiteSpace(ev.GirlStateAfter))
            GirlMoodState = ev.GirlStateAfter;

        ApplyEffects(ev.Effects, sim);

        bool isCutsceneChannel = ev.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial;
        var tier = isCutsceneChannel ? DialoguePresentation.Story : ResolvePresentation(ev);
        bool isAmbientTier = tier == DialoguePresentation.Ambient;
        RecordJournal(ev.Id, ev.Id, ev.Kind, ev.Title, ev.Lines, sim.ElapsedSeconds, isRead: isAmbientTier);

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

    /// <summary>
    /// 일반 정차 앰비언트 대사를 고른다(15.1절). 기본 등급(Ambient)은 알림·말풍선 없이 일지에 읽음 상태로만 남긴다.
    /// 풀에 presentation: story가 지정된 경우에만 스토리 대화로 대기열에 넣고 그 ID를 반환한다.
    /// </summary>
    private string? EmitAmbientLine(StoryChapterData chapter, TrainSimulation sim, int stationIndex)
    {
        if (IsAway || chapter.AmbientPools.Count == 0) return null;

        var matching = new List<(AmbientPoolDef Pool, AmbientLineDef Entry)>();
        foreach (var pool in chapter.AmbientPools)
        {
            foreach (var entry in pool.Entries)
            {
                bool stationOk = entry.StationIndex is null || entry.StationIndex == stationIndex;
                bool moodOk = entry.GirlStates.Count == 0 || entry.GirlStates.Contains(GirlMoodState, StringComparer.OrdinalIgnoreCase);
                if (stationOk && moodOk)
                    matching.Add((pool, entry));
            }
        }

        if (matching.Count == 0) return null;

        var prog = GetOrCreateProgress(chapter.ChapterId);
        var (chosenPool, chosen) = matching[prog.AmbientCursor % matching.Count];
        prog.AmbientCursor++;

        var tier = DialoguePresentationRules.Resolve(NarrativeKind.Ambient, chosenPool.Presentation);
        string entryId = $"{chapter.ChapterId}#ambient#{sim.TotalStops}";
        var lines = new List<DialogueLine> { chosen.Line };
        RecordJournal(entryId, chapter.ChapterId, NarrativeKind.Ambient, chapter.Title, lines, sim.ElapsedSeconds,
            isRead: tier == DialoguePresentation.Ambient);

        if (tier == DialoguePresentation.Ambient)
        {
            StateMutated?.Invoke();
            return null;
        }

        bool playSound = ConsumeAlertCooldown(bypassCooldown: false, sim.ElapsedSeconds);
        EnqueueStoryBubble(new NarrativePresentation(
            entryId,
            chapter.ChapterId,
            NarrativeKind.Ambient,
            CutsceneDisplayMode.Notification,
            chapter.Title,
            lines,
            playSound,
            sim.ElapsedSeconds,
            Priority: 10,
            DialoguePresentation.Story));
        StateMutated?.Invoke();
        return entryId;
    }

    private static DialoguePresentation ResolvePresentation(StoryEventDef ev) =>
        DialoguePresentationRules.Resolve(ev.Kind, ev.Presentation);

    private void EnqueueStoryBubble(NarrativePresentation item)
    {
        if (IsPendingStoryDialogue(item.EntryId))
            return;
        _bubbleQueue.Enqueue(item);
    }

    private void ApplyEffects(List<StoryEffectDef> effects, TrainSimulation sim)
    {
        foreach (var eff in effects)
        {
            switch (eff.Type)
            {
                case StoryEffectType.SetFlag when !string.IsNullOrWhiteSpace(eff.TargetId):
                    _flags.Add(eff.TargetId);
                    break;
                case StoryEffectType.AddCrew when !string.IsNullOrWhiteSpace(eff.TargetId):
                    if (_crewDefsById.TryGetValue(eff.TargetId, out var crew))
                        sim.AddCrew(crew.Id, crew.Name);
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

    private void EnsureStoryMaterialsPreserved(PassengerStoryDef story)
    {
        foreach (var step in story.Steps)
        {
            foreach (var eff in step.Effects)
            {
                if (eff.Type == StoryEffectType.GrantMaterial && !string.IsNullOrWhiteSpace(eff.TargetId))
                    _collectedMaterials.Add(eff.TargetId);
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
    private void EnqueueCutscene(NarrativePresentation item)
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
