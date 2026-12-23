using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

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

     public bool IsVisible => _current is not null;

     public bool IsOpen => _open;

     public bool IsCasualOpen => _casualEntry is not null;

     public string? CasualSourceId => _casualEntry?.SourceId;

        public bool IsAwaitingChoice =>
        !_open
        && _casualEntry is { Choices.Count: > 0 } casual
        && _lineIndex + 1 >= casual.Lines.Count;

    public IReadOnlyList<GirlChatChoice>? PendingChoices => IsAwaitingChoice ? _casualEntry!.Choices : null;

    public NarrativePresentation? Current => _current;
    public int LineIndex => _lineIndex;
    public float FadeAlpha => Mathf.Clamp(0.35f + 0.65f * (_lineElapsed / FadeInSec), 0.35f, 1f);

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
