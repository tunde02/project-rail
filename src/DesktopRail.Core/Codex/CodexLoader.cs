using System.Text.Json;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Codex;

/// <summary>
/// 도감 JSON 로더 및 StoryChapterData 교차 무결성 검증기(Godot 비의존).
/// 존재하지 않는 targetId, 범위 밖 stepIndex, 중복 entry.id, 잘못된 category/type을 즉시 탐지한다.
/// </summary>
public static class CodexLoader
{
    public static CodexChapterData LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Codex JSON must not be empty.");

        CodexChapterData? data;
        try
        {
            data = JsonSerializer.Deserialize<CodexChapterData>(json, SnapshotJson.Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Failed to parse codex JSON: {ex.Message}", ex);
        }

        if (data is null)
            throw new InvalidDataException("Codex JSON deserialized to null.");

        var errors = ValidateStructure(new[] { data });
        if (errors.Count > 0)
            throw new InvalidDataException($"Codex JSON validation failed ({errors.Count} errors):\n- " + string.Join("\n- ", errors));

        return data;
    }

    public static CodexChapterData LoadFromStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = new StreamReader(stream, leaveOpen: true);
        return LoadFromJson(reader.ReadToEnd());
    }

    public static IReadOnlyList<string> Validate(
        IReadOnlyList<CodexChapterData> codexChapters,
        IReadOnlyList<StoryChapterData> storyChapters)
    {
        var errors = new List<string>();
        if (codexChapters is null)
        {
            errors.Add("codexChapters is null.");
            return errors;
        }
        if (storyChapters is null)
        {
            errors.Add("storyChapters is null.");
            return errors;
        }

        errors.AddRange(ValidateStructure(codexChapters));

        // StoryChapterData에서 교차 검증용 ID 테이블 수집
        var materialIds = new HashSet<string>(StringComparer.Ordinal);
        var storyMap = new Dictionary<string, PassengerStoryDef>(StringComparer.Ordinal);
        var eventIds = new HashSet<string>(StringComparer.Ordinal);
        var flagIds = new HashSet<string>(StringComparer.Ordinal);
        var emotionIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var ch in storyChapters)
        {
            if (ch is null) continue;

            if (ch.Emotion is { } emo)
            {
                if (!string.IsNullOrWhiteSpace(emo.Id))
                    emotionIds.Add(emo.Id);
                foreach (var mat in emo.RequiredMaterials ?? new())
                    if (!string.IsNullOrWhiteSpace(mat)) materialIds.Add(mat);
            }

            foreach (var ev in ch.Events ?? new())
            {
                if (ev is null) continue;
                if (!string.IsNullOrWhiteSpace(ev.Id))
                    eventIds.Add(ev.Id);
                CollectEffectTargets(ev.Effects, materialIds, flagIds);
            }

            foreach (var st in ch.PassengerStories ?? new())
            {
                if (st is null) continue;
                if (!string.IsNullOrWhiteSpace(st.Id))
                    storyMap.TryAdd(st.Id, st);
                foreach (var step in st.Steps ?? new())
                {
                    if (step is null) continue;
                    CollectEffectTargets(step.Effects, materialIds, flagIds);
                }
            }
        }

        foreach (var ch in codexChapters)
        {
            if (ch is null) continue;
            foreach (var entry in ch.Entries ?? new())
            {
                if (entry is null) continue;

                if (!string.IsNullOrWhiteSpace(entry.RelatedStoryId) && !storyMap.ContainsKey(entry.RelatedStoryId))
                    errors.Add($"codex entry '{entry.Id}' relatedStoryId '{entry.RelatedStoryId}' does not exist in story chapters.");

                if (entry.UnlockCondition is not { } cond || string.IsNullOrWhiteSpace(cond.TargetId))
                    continue;

                switch (cond.Type)
                {
                    case CodexUnlockConditionType.HasMaterial:
                        if (!materialIds.Contains(cond.TargetId))
                            errors.Add($"codex entry '{entry.Id}' references unknown material '{cond.TargetId}'.");
                        break;

                    case CodexUnlockConditionType.CompletedStory:
                        if (!storyMap.ContainsKey(cond.TargetId))
                            errors.Add($"codex entry '{entry.Id}' references unknown story '{cond.TargetId}'.");
                        break;

                    case CodexUnlockConditionType.StoryStepReached:
                        if (!storyMap.TryGetValue(cond.TargetId, out var story))
                        {
                            errors.Add($"codex entry '{entry.Id}' references unknown story '{cond.TargetId}'.");
                        }
                        else if (cond.StepIndex is not { } stepIdx || stepIdx < 1)
                        {
                            errors.Add($"codex entry '{entry.Id}' storyStepReached requires stepIndex >= 1.");
                        }
                        else if (!(story.Steps ?? new()).Any(s => s is not null && s.StepIndex == stepIdx))
                        {
                            errors.Add($"codex entry '{entry.Id}' references missing stepIndex {stepIdx} in story '{cond.TargetId}'.");
                        }
                        break;

                    case CodexUnlockConditionType.FiredEvent:
                        if (!eventIds.Contains(cond.TargetId))
                            errors.Add($"codex entry '{entry.Id}' references unknown event '{cond.TargetId}'.");
                        break;

                    case CodexUnlockConditionType.HasFlag:
                        if (!flagIds.Contains(cond.TargetId))
                            errors.Add($"codex entry '{entry.Id}' references unknown flag '{cond.TargetId}'.");
                        break;

                    case CodexUnlockConditionType.UnlockedEmotion:
                        if (!emotionIds.Contains(cond.TargetId))
                            errors.Add($"codex entry '{entry.Id}' references unknown emotion '{cond.TargetId}'.");
                        break;
                }
            }
        }

        return errors;
    }

    private static List<string> ValidateStructure(IReadOnlyList<CodexChapterData> chapters)
    {
        var errors = new List<string>();
        var seenChapterIds = new HashSet<string>(StringComparer.Ordinal);
        var seenEntryIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var ch in chapters)
        {
            if (ch is null)
            {
                errors.Add("CodexChapterData is null.");
                continue;
            }

            if (ch.SchemaVersion != 1)
                errors.Add($"Unsupported codex schemaVersion: {ch.SchemaVersion}.");
            if (string.IsNullOrWhiteSpace(ch.ChapterId))
                errors.Add("codex chapterId must not be empty.");
            else if (!seenChapterIds.Add(ch.ChapterId))
                errors.Add($"Duplicate codex chapterId: '{ch.ChapterId}'.");

            if (ch.Section < 0 || ch.Section >= EconomyRules.SectionDistances.Length)
                errors.Add($"codex chapter '{ch.ChapterId}' section {ch.Section} is out of range (0..{EconomyRules.SectionDistances.Length - 1}).");

            foreach (var entry in ch.Entries ?? new())
            {
                if (entry is null)
                {
                    errors.Add($"codex chapter '{ch.ChapterId}' contains null entry.");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(entry.Id))
                {
                    errors.Add($"codex chapter '{ch.ChapterId}' has entry with empty id.");
                    continue;
                }
                if (!seenEntryIds.Add(entry.Id))
                    errors.Add($"Duplicate codex entry id: '{entry.Id}'.");
                if (!Enum.IsDefined(entry.Category))
                    errors.Add($"codex entry '{entry.Id}' has invalid category '{entry.Category}'.");
                if (string.IsNullOrWhiteSpace(entry.Name))
                    errors.Add($"codex entry '{entry.Id}' has empty name.");
                if (string.IsNullOrWhiteSpace(entry.IconKey))
                    errors.Add($"codex entry '{entry.Id}' has empty iconKey.");

                if (entry.UnlockCondition is null)
                {
                    errors.Add($"codex entry '{entry.Id}' unlockCondition must not be null.");
                }
                else
                {
                    if (!Enum.IsDefined(entry.UnlockCondition.Type))
                        errors.Add($"codex entry '{entry.Id}' has invalid unlockCondition.type '{entry.UnlockCondition.Type}'.");
                    if (string.IsNullOrWhiteSpace(entry.UnlockCondition.TargetId))
                        errors.Add($"codex entry '{entry.Id}' unlockCondition.targetId must not be empty.");
                    if (entry.UnlockCondition.Type == CodexUnlockConditionType.StoryStepReached
                        && (entry.UnlockCondition.StepIndex is null || entry.UnlockCondition.StepIndex < 1))
                        errors.Add($"codex entry '{entry.Id}' storyStepReached requires stepIndex >= 1.");
                }
            }
        }

        return errors;
    }

    private static void CollectEffectTargets(
        List<StoryEffectDef>? effects,
        HashSet<string> materialIds,
        HashSet<string> flagIds)
    {
        if (effects is null) return;
        foreach (var eff in effects)
        {
            if (eff is null || string.IsNullOrWhiteSpace(eff.TargetId)) continue;
            if (eff.Type == StoryEffectType.GrantMaterial)
                materialIds.Add(eff.TargetId);
            else if (eff.Type == StoryEffectType.SetFlag)
                flagIds.Add(eff.TargetId);
        }
    }
}
