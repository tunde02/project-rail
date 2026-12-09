using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 스토리 대화 말풍선 상태·진행 컨트롤러(docs/PHASE3_TECH.md 3.2·4.1절, PHASE3B2_TECH 15.2절).
/// 실제 렌더링·입력은 Control 장면(game/ui/DialogueBubble.tscn + DialogueBubblePanel.cs, UI-05)이 전담한다.
/// - 자동으로 넘기지 않는다. 사용자가 대화 알림을 눌러 Open()한 뒤 말풍선을 클릭해 한 줄씩 넘기고,
///   마지막 줄 다음 클릭에서 닫으며 AcknowledgeBubble(확인 완료)을 호출한다. 대기 중인 대화가 더 있으면 이어서 연다.
/// </summary>
public sealed class DialogueBubble
{
    private const float FadeInSec = 0.22f;

    private string? _activeEntryId;
    private int _lineIndex;
    private float _lineElapsed;
    private NarrativePresentation? _current;
    private NarrativePresentation? _casualEntry;
    private string? _casualGirlMoodState;
    private int _casualOpenedPendingStoryCount;
    private bool _open;

    /// <summary>현재 화면에 표시되는 중인지(열림 + 표시 가능 상태).</summary>
    public bool IsVisible => _current is not null;

    /// <summary>사용자가 스토리 대화 알림을 눌러 확인을 시작한 상태인지. 접힘·컷신으로 잠시 숨겨져도 유지된다.</summary>
    public bool IsOpen => _open;

    /// <summary>태엽 소녀와의 일상 대화가 열려 있는지.</summary>
    public bool IsCasualOpen => _casualEntry is not null;

    /// <summary>열린 일상 대화의 출처 id(승객 의뢰 이야기는 "quest:{instanceId}"). 선택지 답으로 이어져도 유지된다.</summary>
    public string? CasualSourceId => _casualEntry?.SourceId;

    /// <summary>
    /// 선택지 일상 대화의 마지막 줄에서 선택을 기다리는 중인지(COMPANION_V2_TECH 5.4절).
    /// 이때는 본문 클릭으로 넘기거나 닫지 않는다(선택지 건너뛰기 방지).
    /// </summary>
    public bool IsAwaitingChoice =>
        !_open
        && _casualEntry is { Choices.Count: > 0 } casual
        && _lineIndex + 1 >= casual.Lines.Count;

    public IReadOnlyList<GirlChatChoice>? PendingChoices => IsAwaitingChoice ? _casualEntry!.Choices : null;

    public NarrativePresentation? Current => _current;
    public int LineIndex => _lineIndex;
    public float FadeAlpha => Mathf.Clamp(0.35f + 0.65f * (_lineElapsed / FadeInSec), 0.35f, 1f);

    /// <summary>대기 중인 스토리 대화를 연다(대화 알림 클릭). 대기 항목이 없으면 false.</summary>
    public bool Open(StoryEngine story)
    {
        if (!story.TryPeekBubble(out var bubble) || bubble is null)
            return false;
        _casualEntry = null;
        _casualGirlMoodState = null;
        _open = true;
        BeginEntry(bubble);
        return true;
    }

    /// <summary>태엽 소녀와의 일상 대화를 연다. 스토리 대화가 이미 열려 있으면 false.</summary>
    public bool OpenCasual(NarrativePresentation casual, string girlMoodState, int pendingStoryCount)
    {
        if (_open || casual is null || casual.Lines.Count == 0)
            return false;
        _casualEntry = casual;
        _casualGirlMoodState = girlMoodState;
        _casualOpenedPendingStoryCount = pendingStoryCount;
        BeginEntry(casual);
        return true;
    }

    /// <summary>
    /// 열린 말풍선의 표시 상태를 갱신한다. 시간이 지나도 줄을 넘기지 않는다(페이드인만 진행).
    /// canDisplay=false(접기·중간 뷰·컷신 재생 중)면 숨기되 열림 상태와 현재 줄은 유지한다.
    /// </summary>
    public void Update(float dt, GameSession session, bool canDisplay)
    {
        var story = session.Story;
        if (!_open)
        {
            if (_casualEntry is null)
            {
                Hide();
                return;
            }
            // 일상 대화는 컷신·접기·중간 뷰 전환, 소녀 감정 상태 변경, 새 스토리 대화 도착 시 자동 종료한다(교차 검토 #1·#3).
            bool moodChanged = !string.Equals(_casualGirlMoodState, story.GirlMoodState, StringComparison.Ordinal);
            bool newStoryArrived = story.PendingStoryDialogueCount > _casualOpenedPendingStoryCount;
            if (!canDisplay || moodChanged || newStoryArrived)
            {
                Close();
                return;
            }
            _current = _casualEntry;
            _lineElapsed += MathF.Max(0f, dt);
            return;
        }

        if (!story.TryPeekBubble(out var bubble) || bubble is null)
        {
            Close();
            return;
        }

        if (bubble.Lines.Count == 0)
        {
            session.AcknowledgeBubble(bubble.EntryId);
            return;
        }

        if (!string.Equals(_activeEntryId, bubble.EntryId, StringComparison.Ordinal))
            BeginEntry(bubble);

        if (!canDisplay)
        {
            Hide();
            return;
        }

        _current = bubble;
        _lineElapsed += MathF.Max(0f, dt);
    }

    /// <summary>
    /// 말풍선 클릭 진행: 다음 줄로 넘기거나, 마지막 줄이면 확인 완료(AcknowledgeBubble) 후 다음 대기 대화를 연다.
    /// 일상 대화는 스토리·일지에 부작용 없이 마지막 줄 클릭 시 닫는다.
    /// </summary>
    public bool Advance(GameSession session)
    {
        var story = session.Story;
        if (_current is null)
            return false;

        if (_lineIndex + 1 < _current.Lines.Count)
        {
            _lineIndex++;
            _lineElapsed = 0f;
            return true;
        }

        if (IsAwaitingChoice)
            return false;

        if (_casualEntry is not null && !_open)
        {
            Close();
            return true;
        }

        // 사연 단계 확인(효과·완료)은 GameSession 경로로만 한다(PHASE3E_TECH 3.1a절).
        session.AcknowledgeBubble(_current.EntryId);
        if (story.TryPeekBubble(out var next) && next is not null)
            BeginEntry(next);
        else
            Close();
        return true;
    }

    private void BeginEntry(NarrativePresentation bubble)
    {
        _activeEntryId = bubble.EntryId;
        _lineIndex = 0;
        _lineElapsed = 0f;
        _current = bubble;
    }

    /// <summary>
    /// 선택지를 고르면 같은 말풍선에서 그 선택지의 답 대사를 이어서 보여 준다. 답 대사가 없으면 닫는다.
    /// 선택을 기다리는 중이 아니거나 id가 없으면 null.
    /// </summary>
    public GirlChatChoice? SelectChoice(string choiceId)
    {
        if (!IsAwaitingChoice) return null;
        var casual = _casualEntry!;
        GirlChatChoice? choice = null;
        foreach (var c in casual.Choices!)
        {
            if (string.Equals(c.Id, choiceId, StringComparison.Ordinal)) { choice = c; break; }
        }
        if (choice is null) return null;

        if (choice.ReplyLines.Count == 0)
        {
            Close();
            return choice;
        }
        var reply = casual with
        {
            EntryId = $"{casual.EntryId}:reply:{choice.Id}",
            Lines = choice.ReplyLines,
            Choices = null,
        };
        _casualEntry = reply;
        BeginEntry(reply);
        return choice;
    }

    /// <summary>우측 도킹 슬롯을 다른 팝업에 내줄 때 닫는다. 스토리 대화는 확인하지 않은 채 대기열에 남는다(알림 배지 유지).</summary>
    public void Dismiss() => Close();

    private void Hide() => _current = null;

    private void Close()
    {
        _open = false;
        _casualEntry = null;
        _casualGirlMoodState = null;
        _casualOpenedPendingStoryCount = 0;
        _activeEntryId = null;
        _lineIndex = 0;
        _lineElapsed = 0f;
        Hide();
    }
}
