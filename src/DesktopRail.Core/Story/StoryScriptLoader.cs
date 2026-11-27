using System.Text.Json;

namespace DesktopRail.Core.Story;

/// <summary>
/// 외부 스토리 JSON 로더 및 무결성 검증기(Godot 비의존).
/// EconomyRules 단일 권위 출처 교차 검증(M1, M-3), null 필드 방어(L-6), 스키마 정규화(L7), 사연·전조 일정 충돌 검사(L8)를 수행한다.
/// </summary>
public static class StoryScriptLoader
{
    public static readonly IReadOnlySet<string> AllowedSpeakers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "scientist", "girl", "passenger", "crew", "narrator",
    };

    public static readonly IReadOnlySet<string> AllowedMoods = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "neutral", "cynical", "curious", "warm", "smile", "surprised",
    };

    public static StoryChapterData LoadFromJson(string json, bool validateEconomySchedule = true)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Story JSON must not be empty.");

        StoryChapterData? data;
        try
        {
            data = JsonSerializer.Deserialize<StoryChapterData>(json, SnapshotJson.Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Failed to parse story JSON: {ex.Message}", ex);
        }

        if (data is null)
            throw new InvalidDataException("Story JSON deserialized to null.");

        var errors = Validate(data, validateEconomySchedule);
        if (errors.Count > 0)
            throw new InvalidDataException($"Story JSON validation failed ({errors.Count} errors):\n- " + string.Join("\n- ", errors));

        return data;
    }

    public static StoryChapterData LoadFromStream(Stream stream, bool validateEconomySchedule = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = new StreamReader(stream, leaveOpen: true);
        return LoadFromJson(reader.ReadToEnd(), validateEconomySchedule);
    }

    public static IReadOnlyList<string> Validate(StoryChapterData data, bool validateEconomySchedule = true)
    {
        var errors = new List<string>();
        if (data is null)
        {
            errors.Add("StoryChapterData is null.");
            return errors;
        }

        if (data.SchemaVersion != 1)
            errors.Add($"Unsupported story schemaVersion: {data.SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(data.ChapterId))
            errors.Add("chapterId must not be empty.");
        if (string.IsNullOrWhiteSpace(data.Title))
            errors.Add("title must not be empty.");

        bool validSection = data.Section >= 0 && data.Section < EconomyRules.SectionDistances.Length;
        if (!validSection)
            errors.Add($"section {data.Section} is out of range (0..{EconomyRules.SectionDistances.Length - 1}).");

        // 1. CrewDefs 검증 (L-6 null 방어)
        var crewIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var crew in data.CrewDefs ?? new())
        {
            if (crew is null)
            {
                errors.Add("crewDefs contains null entry.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(crew.Id))
                errors.Add("crewDef has empty id.");
            else if (!crewIds.Add(crew.Id))
                errors.Add($"Duplicate crewDef id: '{crew.Id}'.");

            if (string.IsNullOrWhiteSpace(crew.Name))
                errors.Add($"crewDef '{crew.Id}' has empty name.");
        }

        // 2. PassengerStories 검증 + 지급 재료 수집 + 일정 겹침·EconomyRules 정합 검사(M-3, L8)
        var storyMap = new Dictionary<string, PassengerStoryDef>(StringComparer.Ordinal);
        var grantedMaterials = new HashSet<string>(StringComparer.Ordinal);
        int maxSectionStops = validSection ? EconomyRules.RequiredSectionStops(data.Section) : int.MaxValue;

        foreach (var story in data.PassengerStories ?? new())
        {
            if (story is null)
            {
                errors.Add("passengerStories contains null entry.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(story.Id))
            {
                errors.Add("passengerStory has empty id.");
                continue;
            }
            if (!storyMap.TryAdd(story.Id, story))
                errors.Add($"Duplicate passengerStory id: '{story.Id}'.");
            if (string.IsNullOrWhiteSpace(story.Title))
                errors.Add($"passengerStory '{story.Id}' has empty title.");
            if (string.IsNullOrWhiteSpace(story.PassengerName))
                errors.Add($"passengerStory '{story.Id}' has empty passengerName.");
            if (story.StartAtSectionStop < 1)
                errors.Add($"passengerStory '{story.Id}' startAtSectionStop must be >= 1.");
            if (story.Steps is null || story.Steps.Count == 0)
            {
                errors.Add($"passengerStory '{story.Id}' must have at least one step.");
                continue;
            }

            for (int i = 0; i < story.Steps.Count; i++)
            {
                var step = story.Steps[i];
                if (step is null)
                {
                    errors.Add($"passengerStory '{story.Id}' step[{i}] is null.");
                    continue;
                }
                if (step.StepIndex != i + 1)
                    errors.Add($"passengerStory '{story.Id}' step[{i}] has stepIndex {step.StepIndex}, expected {i + 1}.");
                ValidateLines(step.Lines, $"story '{story.Id}' step {step.StepIndex}", errors);
                ValidateEffects(step.Effects, crewIds, grantedMaterials, $"story '{story.Id}' step {step.StepIndex}", errors);
            }

            int endStop = story.StartAtSectionStop + story.Steps.Count - 1;
            if (endStop > maxSectionStops)
                errors.Add($"passengerStory '{story.Id}' ends at stop {endStop}, exceeding RequiredSectionStops({data.Section}) = {maxSectionStops}.");
        }

        var sortedStories = storyMap.Values.OrderBy(s => s.StartAtSectionStop).ToList();
        for (int i = 0; i + 1 < sortedStories.Count; i++)
        {
            var curr = sortedStories[i];
            var next = sortedStories[i + 1];
            int currEnd = curr.StartAtSectionStop + (curr.Steps?.Count ?? 0) - 1;
            if (currEnd >= next.StartAtSectionStop)
                errors.Add($"passengerStory schedule overlap: '{curr.Id}' (stops {curr.StartAtSectionStop}..{currEnd}) overlaps '{next.Id}' (starts at {next.StartAtSectionStop}).");
        }

        // M-3: EconomyRules 단일 권위 일정 정합 교차 검증
        if (validateEconomySchedule && validSection)
        {
            int expectedStoryCount = EconomyRules.SectionCoreStoryCounts[data.Section];
            int expectedStoryLen = EconomyRules.SectionStoryLengths[data.Section];
            if (sortedStories.Count != expectedStoryCount)
            {
                errors.Add($"passengerStories count ({sortedStories.Count}) does not match EconomyRules.SectionCoreStoryCounts[{data.Section}] = {expectedStoryCount}.");
            }
            else
            {
                for (int i = 0; i < sortedStories.Count; i++)
                {
                    var st = sortedStories[i];
                    int stepCount = st.Steps?.Count ?? 0;
                    if (stepCount != expectedStoryLen)
                        errors.Add($"passengerStory '{st.Id}' step count ({stepCount}) does not match EconomyRules.SectionStoryLengths[{data.Section}] = {expectedStoryLen}.");

                    int expectedStart = i * EconomyRules.StoryCycleMultiplier * expectedStoryLen + 1;
                    if (st.StartAtSectionStop != expectedStart)
                        errors.Add($"passengerStory '{st.Id}' startAtSectionStop ({st.StartAtSectionStop}) does not match canonical EconomyRules schedule stop {expectedStart}.");
                }

                if (sortedStories.Count > 0)
                {
                    var last = sortedStories[^1];
                    int lastEnd = last.StartAtSectionStop + (last.Steps?.Count ?? 0) - 1;
                    if (lastEnd != maxSectionStops)
                        errors.Add($"last passengerStory '{last.Id}' ends at stop {lastEnd}, expected EconomyRules.RequiredSectionStops({data.Section}) = {maxSectionStops}.");
                }
            }
        }

        // 3. Events 검증 + 전조/사연 충돌 및 승무원 합류 이벤트 검사(M-3, L-6, L8, PHASE3E_TECH 3.3절)
        var eventMap = new Dictionary<string, StoryEventDef>(StringComparer.Ordinal);
        bool hasCrewJoinEvent = false;
        var allEventIds = (data.Events ?? new())
            .Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Id))
            .Select(e => e.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var ev in data.Events ?? new())
        {
            if (ev is null)
            {
                errors.Add("events contains null entry.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(ev.Id))
            {
                errors.Add("event has empty id.");
                continue;
            }
            if (!eventMap.TryAdd(ev.Id, ev))
                errors.Add($"Duplicate event id: '{ev.Id}'.");
            if (string.IsNullOrWhiteSpace(ev.Title))
                errors.Add($"event '{ev.Id}' has empty title.");

            ValidateLines(ev.Lines, $"event '{ev.Id}'", errors);
            ValidateEffects(ev.Effects, crewIds, grantedMaterials, $"event '{ev.Id}'", errors);

            // 15.1절: 컷신·튜토리얼은 화면 표시가 정해진 스토리 채널이므로 일상 대화 등급을 허용하지 않는다
            if (ev.Kind is NarrativeKind.Cutscene or NarrativeKind.Tutorial && ev.Presentation == DialoguePresentation.Ambient)
                errors.Add($"event '{ev.Id}' kind {ev.Kind} must not use presentation 'ambient'.");

            if (ev.Trigger is null)
            {
                errors.Add($"event '{ev.Id}' trigger must not be null.");
                continue;
            }

            if (ev.Trigger.MaxSectionStops is { } maxS && ev.Trigger.MinSectionStops is { } minS && maxS < minS)
                errors.Add($"event '{ev.Id}' maxSectionStops ({maxS}) < minSectionStops ({minS}).");

            if (ev.Effects?.Any(e => e?.Type == StoryEffectType.AddCrew) == true)
                hasCrewJoinEvent = true;

            // 3.3절: 사연 확인 기준 트리거는 실제 정차 번호가 확인 시점에 따라 달라지므로 정차 번호 충돌 검사 대신 참조·간격만 검사한다
            bool isStoryConfirmTrigger = !string.IsNullOrWhiteSpace(ev.Trigger.AfterStoryConfirmed);
            bool isEventConfirmTrigger = !string.IsNullOrWhiteSpace(ev.Trigger.AfterEventConfirmed);
            if (isStoryConfirmTrigger && isEventConfirmTrigger)
                errors.Add($"event '{ev.Id}' must not set both afterStoryConfirmed and afterEventConfirmed.");
            if (isStoryConfirmTrigger || isEventConfirmTrigger)
            {
                if (isStoryConfirmTrigger && !storyMap.ContainsKey(ev.Trigger.AfterStoryConfirmed!))
                    errors.Add($"event '{ev.Id}' afterStoryConfirmed references story '{ev.Trigger.AfterStoryConfirmed}' that is not in this chapter.");
                if (isEventConfirmTrigger)
                {
                    if (string.Equals(ev.Trigger.AfterEventConfirmed, ev.Id, StringComparison.Ordinal))
                        errors.Add($"event '{ev.Id}' afterEventConfirmed must not reference itself.");
                    else if (!allEventIds.Contains(ev.Trigger.AfterEventConfirmed!))
                        errors.Add($"event '{ev.Id}' afterEventConfirmed references event '{ev.Trigger.AfterEventConfirmed}' that is not in this chapter.");
                }
                if (ev.Trigger.StopsAfterConfirm < 1)
                    errors.Add($"event '{ev.Id}' stopsAfterConfirm ({ev.Trigger.StopsAfterConfirm}) must be >= 1.");
            }
            else if (ev.Kind == NarrativeKind.Foreshadow && ev.Trigger.Type == StoryTriggerType.OnStationArrival && ev.Trigger.MinSectionStops is { } fStop)
            {
                foreach (var st in sortedStories)
                {
                    int stEnd = st.StartAtSectionStop + (st.Steps?.Count ?? 0) - 1;
                    if (fStop >= st.StartAtSectionStop && fStop <= stEnd)
                        errors.Add($"foreshadow event '{ev.Id}' stop {fStop} collides with story '{st.Id}' stops {st.StartAtSectionStop}..{stEnd}.");
                }
            }
        }

        if (validateEconomySchedule && validSection && !hasCrewJoinEvent)
        {
            errors.Add($"chapter '{data.ChapterId}' has no crew join event (an event with an addCrew effect).");
        }

        // 4. Emotion 검증 + EconomyRules 교차 검증(M1, L-6, L7)
        if (data.Emotion is { } emo)
        {
            if (string.IsNullOrWhiteSpace(emo.Id))
                errors.Add("emotion.id must not be empty.");
            else if (validSection && !string.Equals(emo.Id, EconomyRules.EmotionIds[data.Section], StringComparison.Ordinal))
                errors.Add($"emotion.id '{emo.Id}' does not match EconomyRules.EmotionIds[{data.Section}] = '{EconomyRules.EmotionIds[data.Section]}'.");

            if (string.IsNullOrWhiteSpace(emo.Name))
                errors.Add("emotion.name must not be empty.");

            if (emo.TunerGearCost is { } customCost && validSection)
            {
                double authCost = EconomyRules.EmotionTunerCost(data.Section);
                if (Math.Abs(customCost - authCost) > 1e-6)
                    errors.Add($"emotion.tunerGearCost ({customCost}) does not match EconomyRules.EmotionTunerCost({data.Section}) = {authCost}.");
            }

            if (emo.MinSectionStops is { } minStops && (minStops < 0 || minStops > maxSectionStops))
                errors.Add($"emotion.minSectionStops ({minStops}) is out of range 0..{maxSectionStops}.");

            var reqStories = emo.RequiredStoryIds ?? new();
            if (reqStories.Count == 0)
                errors.Add("emotion.requiredStoryIds must not be empty.");
            foreach (var reqStory in reqStories)
            {
                if (string.IsNullOrWhiteSpace(reqStory) || !storyMap.ContainsKey(reqStory))
                    errors.Add($"emotion.requiredStoryIds references missing story '{reqStory}'.");
            }

            foreach (var reqMat in emo.RequiredMaterials ?? new())
            {
                if (string.IsNullOrWhiteSpace(reqMat) || !grantedMaterials.Contains(reqMat))
                    errors.Add($"emotion.requiredMaterials '{reqMat}' is never granted by any story or event effect.");
            }

            if (string.IsNullOrWhiteSpace(emo.ClimaxEventId) || !eventMap.TryGetValue(emo.ClimaxEventId, out var climaxEv))
                errors.Add($"emotion.climaxEventId '{emo.ClimaxEventId}' does not exist in events.");
            else
            {
                if (climaxEv.Kind != NarrativeKind.Cutscene)
                    errors.Add($"climax event '{climaxEv.Id}' must have kind 'cutscene'.");
                if (!string.IsNullOrWhiteSpace(emo.GirlStateAfter) && !string.IsNullOrWhiteSpace(climaxEv.GirlStateAfter))
                    errors.Add($"girlStateAfter is duplicated on both emotion '{emo.Id}' and climax event '{climaxEv.Id}' (L7).");
            }

            if (!string.IsNullOrWhiteSpace(emo.RewardCrewId) && !crewIds.Contains(emo.RewardCrewId))
                errors.Add($"emotion.rewardCrewId '{emo.RewardCrewId}' does not exist in crewDefs.");
        }

        // 5. AmbientPools 검증 (L-6 null 방어)
        var poolIds = new HashSet<string>(StringComparer.Ordinal);
        int stationCount = validSection ? EconomyRules.SectionStationCounts[data.Section] : 0;
        foreach (var pool in data.AmbientPools ?? new())
        {
            if (pool is null)
            {
                errors.Add("ambientPools contains null entry.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(pool.Id))
                errors.Add("ambientPool has empty id.");
            else if (!poolIds.Add(pool.Id))
                errors.Add($"Duplicate ambientPool id: '{pool.Id}'.");

            var entries = pool.Entries ?? new();
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry is null)
                {
                    errors.Add($"ambientPool '{pool.Id}' entry[{i}] is null.");
                    continue;
                }
                if (entry.StationIndex is { } stIdx && (stIdx < 0 || stIdx >= stationCount))
                    errors.Add($"ambientPool '{pool.Id}' entry[{i}] stationIndex {stIdx} out of range 0..{stationCount - 1}.");
                ValidateLine(entry.Line, $"ambientPool '{pool.Id}' entry[{i}]", errors);
            }
        }

        return errors;
    }

    private static void ValidateLines(List<DialogueLine>? lines, string context, List<string> errors)
    {
        if (lines is null || lines.Count == 0)
        {
            errors.Add($"{context}: must have at least one dialogue line.");
            return;
        }
        for (int i = 0; i < lines.Count; i++)
            ValidateLine(lines[i], $"{context} line[{i}]", errors);
    }

    private static void ValidateLine(DialogueLine? line, string context, List<string> errors)
    {
        if (line is null)
        {
            errors.Add($"{context}: line is null.");
            return;
        }
        if (string.IsNullOrWhiteSpace(line.Speaker) || !AllowedSpeakers.Contains(line.Speaker))
            errors.Add($"{context}: invalid speaker '{line.Speaker}'.");
        if (!string.IsNullOrWhiteSpace(line.Mood) && !AllowedMoods.Contains(line.Mood))
            errors.Add($"{context}: invalid mood '{line.Mood}'.");
        if (string.IsNullOrWhiteSpace(line.Text))
            errors.Add($"{context}: text must not be empty.");
        if (line.DurationSec is { } dur && (double.IsNaN(dur) || double.IsInfinity(dur) || dur <= 0.0))
            errors.Add($"{context}: durationSec must be positive finite.");
    }

    private static void ValidateEffects(
        List<StoryEffectDef>? effects,
        HashSet<string> crewIds,
        HashSet<string> grantedMaterials,
        string context,
        List<string> errors)
    {
        if (effects is null) return;
        foreach (var eff in effects)
        {
            if (eff is null)
            {
                errors.Add($"{context}: effect entry is null.");
                continue;
            }
            switch (eff.Type)
            {
                case StoryEffectType.SetFlag:
                    if (string.IsNullOrWhiteSpace(eff.TargetId))
                        errors.Add($"{context}: setFlag effect requires targetId.");
                    break;
                case StoryEffectType.AddCrew:
                    if (string.IsNullOrWhiteSpace(eff.TargetId) || !crewIds.Contains(eff.TargetId))
                        errors.Add($"{context}: addCrew effect references missing crew '{eff.TargetId}'.");
                    break;
                case StoryEffectType.GrantMemoryFragments:
                    if (eff.Amount <= 0)
                        errors.Add($"{context}: grantMemoryFragments amount must be > 0.");
                    break;
                case StoryEffectType.GrantMaterial:
                    if (string.IsNullOrWhiteSpace(eff.TargetId))
                        errors.Add($"{context}: grantMaterial effect requires targetId.");
                    else
                        grantedMaterials.Add(eff.TargetId);
                    break;
            }
        }
    }
}
