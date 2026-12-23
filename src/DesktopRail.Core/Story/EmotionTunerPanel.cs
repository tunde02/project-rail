namespace DesktopRail.Core.Story;

public enum EmotionTunerPhase
{
     None,
     Gathering,
     Ready,
     AwaitingScene,
     Completed,
}

public sealed record EmotionTunerPanelState(
    EmotionTunerPhase Phase,
    string? EmotionId,
    string? EmotionName,
    EmotionTunerStatus? Status,
    string? ClimaxEventId,
    int MaxUnlockedSection,
    bool OpenedNextSection = false)
{
    public static readonly EmotionTunerPanelState Empty = new(EmotionTunerPhase.None, null, null, null, null, 0);
}

public static class EmotionTunerPanel
{
    public static EmotionTunerPanelState Evaluate(StoryEngine story, IStoryHost sim)
    {
        ArgumentNullException.ThrowIfNull(story);
        ArgumentNullException.ThrowIfNull(sim);

                  var latest = LatestUnlockedChapter(story);
        var status = story.GetEmotionTunerStatus(sim);
        if (latest?.Emotion is { } pending && story.PendingCutsceneIds.Contains(pending.ClimaxEventId))
            return UnlockedState(EmotionTunerPhase.AwaitingScene, latest, status, sim);

        if (status is { IsUnlocked: false })
        {
            var current = FindChapterByEmotion(story, status.EmotionId);
            return new EmotionTunerPanelState(
                status.CanUnlock ? EmotionTunerPhase.Ready : EmotionTunerPhase.Gathering,
                status.EmotionId,
                status.EmotionName,
                status,
                current?.Emotion?.ClimaxEventId,
                sim.MaxUnlockedSection);
        }

             if (latest?.Emotion is null)
            return EmotionTunerPanelState.Empty;
        return UnlockedState(EmotionTunerPhase.Completed, latest, status, sim);
    }

     public static NarrativePresentation? FindPendingClimax(StoryEngine story, EmotionTunerPanelState state)
    {
        ArgumentNullException.ThrowIfNull(story);
        if (state.Phase != EmotionTunerPhase.AwaitingScene || state.ClimaxEventId is null)
            return null;
        foreach (var item in story.PendingCutscenes)
        {
            if (string.Equals(item.SourceId, state.ClimaxEventId, StringComparison.Ordinal))
                return item;
        }
        return null;
    }

     public const string CelebrationEmotionId = "joy";

        public static IReadOnlySet<string> CelebrationEventIds(StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(story);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chapter in story.GetLoadedChapters())
        {
            if (chapter.Emotion is { ClimaxEventId: { Length: > 0 } id } emo
                && string.Equals(emo.Id, CelebrationEmotionId, StringComparison.Ordinal))
                ids.Add(id);
        }
        return ids;
    }

        public static int DisplayedGears(EmotionTunerStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return (int)Math.Floor(Math.Min(status.CurrentGears + 1e-9, status.RequiredGears));
    }

        public static int CelebrationRevealLineIndex(IReadOnlyList<DialogueLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        int narrators = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            if (string.Equals(lines[i].Speaker, "narrator", StringComparison.OrdinalIgnoreCase) && ++narrators == 2)
                return i;
        }
        return lines.Count / 2;
    }

    private static StoryChapterData? LatestUnlockedChapter(StoryEngine story)
    {
        StoryChapterData? latest = null;
        foreach (var chapter in story.GetLoadedChapters())
        {
            if (chapter.Emotion is { } emo && story.UnlockedEmotionIds.Contains(emo.Id)
                && (latest is null || chapter.Section > latest.Section))
                latest = chapter;
        }
        return latest;
    }

     private static EmotionTunerPanelState UnlockedState(
        EmotionTunerPhase phase, StoryChapterData chapter, EmotionTunerStatus? status, IStoryHost sim)
    {
        var emo = chapter.Emotion!;
        return new EmotionTunerPanelState(
            phase,
            emo.Id,
            emo.Name,
            status,
            emo.ClimaxEventId,
            sim.MaxUnlockedSection,
            sim.MaxUnlockedSection > chapter.Section);
    }

    private static StoryChapterData? FindChapterByEmotion(StoryEngine story, string emotionId)
    {
        foreach (var chapter in story.GetLoadedChapters())
        {
            if (chapter.Emotion is { } emo && string.Equals(emo.Id, emotionId, StringComparison.Ordinal))
                return chapter;
        }
        return null;
    }
}
