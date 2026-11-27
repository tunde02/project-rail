namespace DesktopRail.Core.Story;

/// <summary>StoryEngine 상태와 StoryStateSnapshot 사이의 변환(캡처와 대본 변경 정합 복원).</summary>
public sealed partial class StoryEngine
{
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
                EventConfirmedAtStop = new Dictionary<string, int>(prog.EventConfirmedAtStop, StringComparer.Ordinal),
                PendingCoreEntryId = prog.PendingCoreEntryId,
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
            prog.EventConfirmedAtStop.Clear();
            prog.PendingCoreEntryId = null;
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
            // D7: 판정은 일지 읽음 상태로 하므로 ID만 되살린다(읽음·없는 항목이면 다음 도착 때 비워진다)
            prog.PendingCoreEntryId = string.IsNullOrWhiteSpace(savedProg.PendingCoreEntryId) ? null : savedProg.PendingCoreEntryId;
            foreach (var (eventId, stop) in savedProg.EventConfirmedAtStop ?? new())
            {
                if (!string.IsNullOrWhiteSpace(eventId) && _eventsById.ContainsKey(eventId))
                    prog.EventConfirmedAtStop[eventId] = Math.Max(0, stop);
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
                    if (sim is not null)
                        prog.StoryConfirmedAtStop.TryAdd(active.StoryId, ConfirmedStopFor(pair.Chapter, sim));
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
                ev.Priority), emitAlert: false);
        }

        // 15.4절: 확인 대기 중이던 스토리 대화를 큐 순서대로 되살린다(일지에 미확인으로 남은 항목만, 고아·읽음 ID는 폐기).
        foreach (var rawId in snapshot.PendingStoryDialogueIds ?? new())
        {
            if (string.IsNullOrWhiteSpace(rawId)) continue;
            EnqueueBubbleFromJournal(rawId.Trim());
        }

        // #5 복원 방어: 수동·손상 스냅샷에서 PendingCoreEntryId가 미읽음 일반 대화인데 큐에 빠져 있으면 복구해 D7 교착을 막는다.
        foreach (var prog in _chapterProgress.Values)
        {
            if (prog.PendingCoreEntryId is { } pendingId)
                EnqueueBubbleFromJournal(pendingId);
        }

        // 3.1a절 교착 방지: 확인 대기 중인 사연 단계의 일지 항목이 이미 읽음이거나 없으면 다시 읽을 길이 없으므로 확인 처리한다(sim이 없어도 동작).
        foreach (var prog in _chapterProgress.Values.ToList())
        {
            if (prog.ActiveStory is not { IsCurrentStepConfirmed: false } active) continue;
            string entryId = StoryStepEntryId(active.StoryId, active.CurrentStep);
            var entry = _journal.FirstOrDefault(j => string.Equals(j.EntryId, entryId, StringComparison.Ordinal));
            if (entry is null || entry.IsRead)
                ConfirmStoryEntry(entryId, sim);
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
}
