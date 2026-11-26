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
    private readonly HashSet<string> _stationHoldEntryIds = new(StringComparer.Ordinal);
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
    public IReadOnlySet<string> PendingStationHoldEntryIds => _stationHoldEntryIds;
    public bool HasActiveStationHoldEntries => _stationHoldEntryIds.Count > 0;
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
    public event Action? StationHoldEntriesCleared;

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

    /// <summary>사연이 완료되었거나 현재 진행 단계가 stepIndex(1-based) 이상에 도달했는지 판정한다(L5, L-7 무부작용 조회).</summary>
    public bool HasReachedStoryStep(string storyId, int stepIndex)
    {
        if (string.IsNullOrWhiteSpace(storyId) || stepIndex < 1) return false;
        if (_completedStoryIds.Contains(storyId)) return true;
        if (!_storiesById.TryGetValue(storyId, out var pair)) return false;
        if (!_chapterProgress.TryGetValue(pair.Chapter.ChapterId, out var prog)) return false;

        return prog.ActiveStory is { } active
               && string.Equals(active.StoryId, storyId, StringComparison.Ordinal)
               && active.CurrentStep >= stepIndex;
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

    /// <summary>현재 이벤트 정류장 정차 연장에서 소비를 기다리는 대화/강제 컷신 ID를 등록한다(11.2절).</summary>
    public void TrackStationHoldEntries(IEnumerable<string> entryIds)
    {
        ArgumentNullException.ThrowIfNull(entryIds);
        bool added = false;
        foreach (var id in entryIds)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (_stationHoldEntryIds.Add(id.Trim()))
                added = true;
        }
        if (added)
            StateMutated?.Invoke();
    }

    /// <summary>이벤트 정류장 정차 연장 추적을 조용히 비운다(비상 출발·부재·구간 전환 시 호출, M4).</summary>
    public void ClearStationHoldEntries()
    {
        if (_stationHoldEntryIds.Count == 0) return;
        _stationHoldEntryIds.Clear();
        StateMutated?.Invoke();
    }

    /// <summary>
    /// 저장 복원 시 PendingStationHoldEntryIds 중 일지에 미확인 상태로 남아 있는 항목만 큐에 재수화하고 추적을 재무장한다(H2·H3).
    /// 이미 읽었거나 존재하지 않는 항목은 건너뛰어 영구 정지(데드락)를 원천 차단한다.
    /// </summary>
    public int RehydrateStationHoldFromJournal(IReadOnlyList<string> entryIds)
    {
        _stationHoldEntryIds.Clear();
        if (entryIds is null || entryIds.Count == 0) return 0;

        int rehydrated = 0;
        foreach (var rawId in entryIds)
        {
            if (string.IsNullOrWhiteSpace(rawId)) continue;
            string id = rawId.Trim();
            var entry = _journal.FirstOrDefault(j => string.Equals(j.EntryId, id, StringComparison.Ordinal));
            if (entry is null || entry.IsRead) continue;

            if (entry.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial)
            {
                bool hasForcedInQueue = _cutsceneQueue.Any(c =>
                    string.Equals(c.SourceId, entry.SourceId, StringComparison.Ordinal)
                    && c.DisplayMode == CutsceneDisplayMode.Forced);
                if (!hasForcedInQueue) continue;

                if (_stationHoldEntryIds.Add(entry.EntryId))
                    rehydrated++;
            }
            else
            {
                EnqueueBubbleFromJournal(entry.EntryId);
                if (_stationHoldEntryIds.Add(entry.EntryId))
                    rehydrated++;
            }
        }

        return rehydrated;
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
    /// 이벤트 정차 연장 추적 항목이면 해소한다(15.2절). UI는 자동 타이머로 이 메서드를 부르지 않는다.
    /// </summary>
    public bool AcknowledgeBubble(string entryId)
    {
        if (_bubbleQueue.Count == 0) return false;
        if (!string.Equals(_bubbleQueue.Peek().EntryId, entryId, StringComparison.Ordinal))
            return false;
        _bubbleQueue.Dequeue();
        StateMutated?.Invoke();
        if (!MarkJournalRead(entryId))
            ResolveStationHoldEntry(entryId);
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

    /// <summary>컷신 시청/스킵 완료 시 PendingCutsceneIds와 컷신 큐에서 제거하고 일지 읽음 및 정차 연장 추적을 해소한다(M7).</summary>
    public bool CompleteCutscene(string eventId)
    {
        bool removedPending = _pendingCutsceneIds.Remove(eventId);
        int removedQueue = _cutsceneQueue.RemoveAll(c => string.Equals(c.SourceId, eventId, StringComparison.Ordinal));
        MarkJournalRead(eventId);
        ResolveStationHoldEntry(eventId);

        if (removedPending || removedQueue > 0)
        {
            StateMutated?.Invoke();
            return true;
        }
        return false;
    }

    private void ResolveStationHoldEntry(string entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId)) return;
        if (!_stationHoldEntryIds.Remove(entryId)) return;
        StateMutated?.Invoke();
        if (_stationHoldEntryIds.Count == 0)
            StationHoldEntriesCleared?.Invoke();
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

    /// <summary>정류장 도착 시 핵심 사연 진행 + 정차 이벤트 + 앰비언트를 평가하고 이벤트 정차 연장 대상 ID를 반환한다(11.1절, M5).</summary>
    public StationArrivalNarrativeResult OnStationArrived(TrainSimulation sim, StationArrivalEventArgs arrival)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!_chaptersBySection.TryGetValue(arrival.Section, out var chapter))
        {
            LastStationArrivalResult = StationArrivalNarrativeResult.Empty;
            return StationArrivalNarrativeResult.Empty;
        }

        var blockingIds = new List<string>();
        var (storyEntryId, storyBlocking) = AdvancePassengerStory(chapter, sim, arrival);
        bool storyTriggered = storyEntryId is not null;
        if (storyEntryId is not null && storyBlocking)
            blockingIds.Add(storyEntryId);

        var arrivalEvents = chapter.Events
            .Where(e => e.Trigger.Type == StoryTriggerType.OnStationArrival && CanFireEvent(e, sim))
            .OrderByDescending(e => e.Priority)
            .ToList();

        foreach (var ev in arrivalEvents)
        {
            FireEvent(chapter, ev, sim);
            bool isCutsceneChannel = ev.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial;
            // M5: Notification 모드 컷신은 비강제 알림 배지 전용이므로 이벤트 정차 연장 추적에서 제외
            // 15.1절: 일상 대화(Ambient 등급) 말풍선 이벤트는 일지 전용이므로 정차를 늘리지 않는다
            if (isCutsceneChannel
                    ? ev.DisplayMode == CutsceneDisplayMode.Forced
                    : ResolvePresentation(ev) == DialoguePresentation.Story)
                blockingIds.Add(ev.Id);
        }

        // 핵심 사연·고우선 정차 이벤트가 없는 일반 정차에만 앰비언트 대사 출력 (M8: 해당 구간 장에서만)
        if (!storyTriggered && arrivalEvents.Count == 0
            && EmitAmbientLine(chapter, sim, arrival.StationIndex) is { } storyAmbientId)
            blockingIds.Add(storyAmbientId);

        var result = blockingIds.Count > 0
            ? new StationArrivalNarrativeResult(true, blockingIds)
            : StationArrivalNarrativeResult.Empty;
        LastStationArrivalResult = result;
        return result;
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

    public bool MarkJournalRead(string entryId)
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
                    ResolveStationHoldEntry(entryId);
                    return false;
                }
                _journal[i] = _journal[i] with { IsRead = true };
                StateMutated?.Invoke();
                ResolveStationHoldEntry(entryId);
                return true;
            }
        }
        return false;
    }

    public void MarkAllJournalRead()
    {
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
        bool hadHold = _stationHoldEntryIds.Count > 0;
        if (hadHold)
            _stationHoldEntryIds.Clear();
        if (changed || hadHold)
            StateMutated?.Invoke();
        if (hadHold)
            StationHoldEntriesCleared?.Invoke();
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
        else if (HasPendingRequiredStoryDialogue(emo)) block = "마지막 사연 대화를 먼저 확인하세요";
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

        if (emo.RequiredStoryIds.Any(id => !_completedStoryIds.Contains(id)))
            return new EmotionUnlockResult(false, EmotionUnlockFailure.StoriesIncomplete, null, false);

        // 오너 결정(교차 검토 M1): 필수 사연의 대화(28정차 배웅 등)를 확인하기 전에는 조율하지 않는다.
        if (HasPendingRequiredStoryDialogue(emo))
            return new EmotionUnlockResult(false, EmotionUnlockFailure.StoryDialoguePending, null, false);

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

    /// <summary>
    /// 감정의 필수 사연 대화가 아직 확인 대기(말풍선 큐)에 남아 있는지.
    /// 사연 완료·재료 지급은 도착 즉시 반영되지만 대화는 사용자가 읽어야 끝나므로,
    /// 읽기 전에 조율하면 해금 장면 뒤에 배웅 대사가 뜨는 시간선 역전이 생긴다(교차 검토 M1, 오너 결정).
    /// </summary>
    private bool HasPendingRequiredStoryDialogue(EmotionDef emo) =>
        _bubbleQueue.Any(b => emo.RequiredStoryIds.Contains(b.SourceId, StringComparer.Ordinal));

    public StoryStateSnapshot CaptureSnapshot()
    {
        var chapterSnapshots = new Dictionary<string, ChapterProgressSnapshot>(StringComparer.Ordinal);
        foreach (var (chapterId, prog) in _chapterProgress)
        {
            chapterSnapshots[chapterId] = new ChapterProgressSnapshot
            {
                ActiveStory = prog.ActiveStory,
                AmbientCursor = prog.AmbientCursor,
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
            PendingStationHoldEntryIds = _stationHoldEntryIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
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
        _stationHoldEntryIds.Clear();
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
        }

        foreach (var (chapterId, savedProg) in snapshot.ChapterProgress ?? new())
        {
            if (savedProg is null || !_chaptersById.ContainsKey(chapterId)) continue;
            var prog = GetOrCreateProgress(chapterId);
            prog.AmbientCursor = Math.Max(0, savedProg.AmbientCursor);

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
                else if (_completedStoryIds.Contains(active.StoryId) || active.CurrentStep >= pair.Story.Steps.Count)
                {
                    // 스텝 축소로 이미 끝난 위치에 도달한 사연 완료 처리 + 보상 재료 보전
                    _completedStoryIds.Add(active.StoryId);
                    EnsureStoryMaterialsPreserved(pair.Story);
                    prog.ActiveStory = null;
                }
                else
                {
                    prog.ActiveStory = new ActiveStoryProgress(active.StoryId, active.CurrentStep);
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

    private (string? EntryId, bool Blocking) AdvancePassengerStory(StoryChapterData chapter, TrainSimulation sim, StationArrivalEventArgs arrival)
    {
        var prog = GetOrCreateProgress(chapter.ChapterId);
        PassengerStoryDef? story = null;
        int nextStepIndex = 0;

        if (prog.ActiveStory is { } active)
        {
            if (_storiesById.TryGetValue(active.StoryId, out var pair))
            {
                story = pair.Story;
                nextStepIndex = active.CurrentStep + 1;
            }
            else
            {
                prog.ActiveStory = null;
            }
        }

        if (story is null)
        {
            story = chapter.PassengerStories
                .Where(s => !_completedStoryIds.Contains(s.Id) && s.StartAtSectionStop <= arrival.SectionStops)
                .OrderBy(s => s.StartAtSectionStop)
                .FirstOrDefault();
            if (story is null) return (null, false);
            nextStepIndex = 1;
        }

        var step = story.Steps.FirstOrDefault(s => s.StepIndex == nextStepIndex);
        if (step is null)
        {
            _completedStoryIds.Add(story.Id);
            prog.ActiveStory = null;
            return (null, false);
        }

        ApplyEffects(step.Effects, sim);

        if (step.IsFarewell || nextStepIndex >= story.Steps.Count)
        {
            _completedStoryIds.Add(story.Id);
            prog.ActiveStory = null;
        }
        else
        {
            prog.ActiveStory = new ActiveStoryProgress(story.Id, nextStepIndex);
        }

        string entryId = $"{story.Id}#step{step.StepIndex}";
        string title = $"{story.Title} ({step.StepIndex}/{story.Steps.Count})";
        var presentation = DialoguePresentationRules.Resolve(NarrativeKind.PassengerStory, story.Presentation);
        bool isStory = presentation == DialoguePresentation.Story;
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

        StateMutated?.Invoke();
        return (entryId, isStory);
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
    /// 풀에 presentation: story가 지정된 경우에만 스토리 대화로 대기열에 넣고 그 ID를 반환한다(정차 연장 대상).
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
