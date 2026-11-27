namespace DesktopRail.Core.Story;

/// <summary>정류장 도착 평가와 핵심 사연 진행(전달·확인·완료, PHASE3E_TECH 3.1~3.4절), 일반 정차 앰비언트.</summary>
public sealed partial class StoryEngine
{
    /// <summary>
    /// 정류장 도착 시 핵심 대화(승무원 합류·전조·컷신·그 밖의 정류장 이벤트·사연 단계)를 우선순위대로 하나만 띄우고,
    /// 일상 대화 등급 이벤트와 일반 정차 앰비언트를 평가한다(PHASE3E_TECH 3.4절, A5).
    /// 고르지 못한 핵심 대화는 발동 조건이 그대로 남아 다음 도착에서 다시 평가된다. 정차는 늘리지 않는다(3.1절).
    /// D7: 앞서 띄운 핵심 대화를 아직 읽지 않았으면 이 도착에서는 새 핵심 대화를 띄우지 않는다(일반 정차로 본다).
    /// </summary>
    public StationArrivalNarrativeResult OnStationArrived(TrainSimulation sim, StationArrivalEventArgs arrival)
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
            // ④ 사연 단계는 다른 핵심 대화가 없는(D7: 안 읽은 핵심 대화도 없는) 도착에서만 전달한다.
            // 일상 대화 등급 사연은 대화를 띄우지 않으므로 겹쳐도 된다.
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

        // 사연·정차 이벤트가 하나도 뜨지 않은 일반 정차에만 앰비언트 대사 출력 (M8: 해당 구간 장에서만)
        // D7로 핵심 대화를 미룬 도착도 일반 정차다.
        if (!storyDelivered && coreEntryId is null && ambientTierEvents.Count == 0)
            EmitAmbientLine(chapter, sim, arrival.StationIndex);

        var result = coreEntryId is null
            ? StationArrivalNarrativeResult.Empty
            : new StationArrivalNarrativeResult(coreEntryId);
        LastStationArrivalResult = result;
        return result;
    }

    /// <summary>
    /// D7(PHASE3E_TECH 3.4절): 이 장에서 마지막으로 띄운 핵심 대화를 아직 읽지 않았는지.
    /// 판정은 그 항목의 일지 읽음 상태 하나로 한다. 말풍선 넘김·일지 읽음·모두 읽음·컷신 완료가 모두 일지를 읽음으로 바꾸므로
    /// 어느 경로로 확인해도 풀린다. 일지 항목이 이미 읽음이거나 없으면(복원·손상) 확인된 것으로 보고 기록을 비운다(교착 방지).
    /// </summary>
    /// <summary>개발 점프용: 해당 구간 장에서 D7 대기를 걸고 있는 핵심 대화 항목 ID(없거나 이미 읽었으면 null).</summary>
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
    private bool ConfirmStoryEntry(string entryId, TrainSimulation? sim)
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
}
