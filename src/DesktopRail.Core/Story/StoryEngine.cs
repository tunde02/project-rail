namespace DesktopRail.Core.Story;

public sealed partial class StoryEngine
{
    private sealed class MutableChapterProgress
    {
        public ActiveStoryProgress? ActiveStory;
        public int AmbientCursor;
             public readonly Dictionary<string, int> StoryConfirmedAtStop = new(StringComparer.Ordinal);
             public readonly Dictionary<string, int> EventConfirmedAtStop = new(StringComparer.Ordinal);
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

        public int PendingStoryDialogueCount => _bubbleQueue.Count;

     public bool IsPendingStoryDialogue(string entryId) =>
        _bubbleQueue.Any(b => string.Equals(b.EntryId, entryId, StringComparison.Ordinal));

    public event Action? StateMutated;

     public event Action<NarrativePresentation>? NarrativeAlertRaised;

    public IReadOnlyList<StoryChapterData> GetLoadedChapters() => _orderedChapters;

    public StoryChapterData? GetChapterForSection(int section) =>
        _chaptersBySection.TryGetValue(section, out var ch) ? ch : null;

     public StoryChapterData? GetChapter(int section) =>
        _chaptersBySection.TryGetValue(section, out var ch) ? ch : null;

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

     public bool MarkCodexViewed(string entryId)
    {
        if (string.IsNullOrWhiteSpace(entryId)) return false;
        string trimmed = entryId.Trim();
        if (!_viewedCodexIds.Add(trimmed)) return false;
        StateMutated?.Invoke();
        return true;
    }

    public void SetAway(bool isAway) => IsAway = isAway;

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

        public bool MarkJournalRead(string entryId, IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool newlyRead = SetJournalRead(entryId);
        ConfirmStoryEntry(entryId, sim);
        RecordEventConfirmed(entryId, sim);
        return newlyRead;
    }

       private void RecordEventConfirmed(string entryId, IStoryHost sim)
    {
        if (string.IsNullOrWhiteSpace(entryId) || !_eventsById.TryGetValue(entryId, out var pair)) return;
        if (!_journal.Any(j => string.Equals(j.EntryId, entryId, StringComparison.Ordinal) && j.IsRead)) return;
        var prog = GetOrCreateProgress(pair.Chapter.ChapterId);
        if (prog.EventConfirmedAtStop.TryAdd(entryId, ConfirmedStopFor(pair.Chapter, sim)))
            StateMutated?.Invoke();
    }

       private static int ConfirmedStopFor(StoryChapterData chapter, IStoryHost? sim) =>
        sim is not null && chapter.Section == sim.Section ? Math.Max(0, sim.SectionStops) : 0;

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

             if (chapter.Section != sim.Section)
            return new EmotionUnlockResult(false, EmotionUnlockFailure.WrongSection, null, false);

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

             if (!string.IsNullOrWhiteSpace(tr.AfterStoryConfirmed))
        {
            if (!TryGetStoryConfirmedStop(tr.AfterStoryConfirmed, out int confirmedAt)) return false;
            if (sim.SectionStops < confirmedAt + Math.Max(1, tr.StopsAfterConfirm)) return false;
        }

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
             if (isAmbientTier)
            RecordEventConfirmed(ev.Id, sim);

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
