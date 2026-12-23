namespace DesktopRail.Core.Story;

public sealed partial class StoryEngine
{
          public StationArrivalNarrativeResult OnStationArrived(IStoryHost sim, StationArrivalEventArgs arrival)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!_chaptersBySection.TryGetValue(arrival.Section, out var chapter))
        {
            LastStationArrivalResult = StationArrivalNarrativeResult.Empty;
            return StationArrivalNarrativeResult.Empty;
        }

        var prog = GetOrCreateProgress(chapter.ChapterId);
        bool corePending = IsCoreDialoguePending(prog);
        var arrivalEvents = chapter.Events
            .Where(e => e.Trigger.Type == StoryTriggerType.OnStationArrival && CanFireEvent(e, sim))
            .ToList();
        var coreEvent = corePending ? null : arrivalEvents
            .Where(e => CoreDialogueRank(e) is not null)
            .OrderBy(e => CoreDialogueRank(e))
            .ThenByDescending(e => e.Priority)
            .FirstOrDefault();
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
                              if (!isStoryTier || (coreEntryId is null && !corePending))
            {
                string entryId = DeliverStoryStep(chapter, next.Story, next.Step, sim);
                storyDelivered = true;
                if (isStoryTier)
                    coreEntryId = entryId;
            }
        }

        foreach (var ev in ambientTierEvents)
            FireEvent(chapter, ev, sim);

        if (coreEntryId is not null)
            prog.PendingCoreEntryId = coreEntryId;

                  if (!storyDelivered && coreEntryId is null && ambientTierEvents.Count == 0)
            EmitAmbientLine(chapter, sim, arrival.StationIndex);

        var result = coreEntryId is null
            ? StationArrivalNarrativeResult.Empty
            : new StationArrivalNarrativeResult(coreEntryId);
        LastStationArrivalResult = result;
        return result;
    }

          internal string? GetPendingCoreEntryId(int section) =>
        _chaptersBySection.TryGetValue(section, out var chapter)
        && _chapterProgress.TryGetValue(chapter.ChapterId, out var prog)
        && IsCoreDialoguePending(prog)
            ? prog.PendingCoreEntryId
            : null;

    private bool IsCoreDialoguePending(MutableChapterProgress prog)
    {
        if (prog.PendingCoreEntryId is not { } id) return false;
        var entry = _journal.FirstOrDefault(j => string.Equals(j.EntryId, id, StringComparison.Ordinal));
        if (entry is not null && !entry.IsRead) return true;
        prog.PendingCoreEntryId = null;
        return false;
    }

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

    private static string StoryStepEntryId(string storyId, int stepIndex) => $"{storyId}#step{stepIndex}";

    private static DialoguePresentation ResolveStoryPresentation(PassengerStoryDef story) =>
        DialoguePresentationRules.Resolve(NarrativeKind.PassengerStory, story.Presentation);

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

     private string DeliverStoryStep(StoryChapterData chapter, PassengerStoryDef story, PassengerStoryStepDef step, IStoryHost sim)
    {
        var prog = GetOrCreateProgress(chapter.ChapterId);
        prog.ActiveStory = new ActiveStoryProgress(story.Id, step.StepIndex, IsCurrentStepConfirmed: false);

        string entryId = StoryStepEntryId(story.Id, step.StepIndex);
        string title = $"{story.Title} ({step.StepIndex}/{story.Steps.Count})";
        bool isStory = ResolveStoryPresentation(story) == DialoguePresentation.Story;
        RecordJournal(entryId, story.Id, NarrativeKind.PassengerStory, title, step.Lines, sim.ElapsedSeconds, isRead: !isStory);

        if (isStory)
        {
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
                     ConfirmStoryEntry(entryId, sim);
        }

        StateMutated?.Invoke();
        return entryId;
    }

         private bool ConfirmStoryEntry(string entryId, IStoryHost? sim)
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
                CompleteStory(prog, pair.Story, ConfirmedStopFor(pair.Chapter, sim));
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

        private string? EmitAmbientLine(StoryChapterData chapter, IStoryHost sim, int stationIndex)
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
}
