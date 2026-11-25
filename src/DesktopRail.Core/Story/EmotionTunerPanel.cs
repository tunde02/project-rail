namespace DesktopRail.Core.Story;

/// <summary>공방 감정 조율 장치 UI의 표시 단계(docs/PHASE3_TECH.md 4.2절).</summary>
public enum EmotionTunerPhase
{
    /// <summary>현재 구간에 조율할 감정이 없고, 해금한 감정도 없다(대본 미로드 등).</summary>
    None,
    /// <summary>사연·재료·정차·톱니 중 하나 이상이 부족하다.</summary>
    Gathering,
    /// <summary>모든 조건이 갖춰져 [감정 조율 실행]을 누를 수 있다.</summary>
    Ready,
    /// <summary>방금 해금했고 클라이맥스 장면이 아직 컷신 큐에 남아 있다([장면 보기]).</summary>
    AwaitingScene,
    /// <summary>해금과 장면 확인이 끝났다(다음 장 대본이 아직 없는 구간 포함).</summary>
    Completed,
}

/// <summary>공방 감정 조율 장치 UI가 한 프레임에 그릴 내용.</summary>
public sealed record EmotionTunerPanelState(
    EmotionTunerPhase Phase,
    string? EmotionId,
    string? EmotionName,
    EmotionTunerStatus? Status,
    string? ClimaxEventId,
    int MaxUnlockedSection)
{
    public static readonly EmotionTunerPanelState Empty = new(EmotionTunerPhase.None, null, null, null, null, 0);
}

/// <summary>
/// 조율 장치 표시 단계 판정(Gathering → Ready → AwaitingScene → Completed).
/// 해금 직후에는 열차가 다음 구간으로 넘어가 GetEmotionTunerStatus가 null(다음 장 대본 없음)이 되므로,
/// 그때는 가장 최근에 해금한 감정과 그 클라이맥스 컷신의 대기 여부로 단계를 정한다.
/// </summary>
public static class EmotionTunerPanel
{
    public static EmotionTunerPanelState Evaluate(StoryEngine story, TrainSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(story);
        ArgumentNullException.ThrowIfNull(sim);

        var status = story.GetEmotionTunerStatus(sim);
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

        // 현재 구간 감정이 이미 해금됐거나(6구간 등) 다음 장 대본이 없으면 가장 최근 해금 감정을 보여 준다.
        StoryChapterData? latest = null;
        foreach (var chapter in story.GetLoadedChapters())
        {
            if (chapter.Emotion is { } emo && story.UnlockedEmotionIds.Contains(emo.Id)
                && (latest is null || chapter.Section > latest.Section))
                latest = chapter;
        }
        if (latest?.Emotion is not { } done)
            return EmotionTunerPanelState.Empty;

        bool scenePending = story.PendingCutsceneIds.Contains(done.ClimaxEventId);
        return new EmotionTunerPanelState(
            scenePending ? EmotionTunerPhase.AwaitingScene : EmotionTunerPhase.Completed,
            done.Id,
            done.Name,
            status,
            done.ClimaxEventId,
            sim.MaxUnlockedSection);
    }

    /// <summary>[장면 보기]로 열 클라이맥스 컷신을 큐에서 찾는다(비파괴 조회, 완료 처리는 컷신 종료 경로가 한다).</summary>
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

    /// <summary>로드된 장의 감정 클라이맥스 이벤트 ID 목록(컷신 오버레이의 해금 연출 대상 판정용).</summary>
    public static IReadOnlySet<string> ClimaxEventIds(StoryEngine story)
    {
        ArgumentNullException.ThrowIfNull(story);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chapter in story.GetLoadedChapters())
        {
            if (chapter.Emotion is { ClimaxEventId: { Length: > 0 } id })
                ids.Add(id);
        }
        return ids;
    }

    /// <summary>
    /// 해금 클라이맥스 연출의 2막(파티 공개) 시작 줄. 두 번째 해설(narrator) 줄, 없으면 대사 절반 지점.
    /// 대본 문구 대신 줄 구조로 박자를 잡아 대본이 다듬어져도 연출 코드를 고치지 않게 한다.
    /// </summary>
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
