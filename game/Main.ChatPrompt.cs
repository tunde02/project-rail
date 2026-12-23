using System;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

public partial class Main
{
    private readonly ChatPromptScheduler _chatPrompt = new();
    private string? _activePromptTaskId;

    private void UpdateChatPrompt(float dt)
    {
        if (dt <= 0f || _session is null) return;
             bool paused = _cutscene.IsActive || _bubble.IsOpen || _bubble.IsCasualOpen || _girlChat.Entries.Count == 0
            || _session.FocusTimer.State != FocusTimerState.Idle;
        _chatPrompt.Update(dt, paused, _girlChat, BuildGirlChatContext, _session.TodoItems);
    }

     private bool TryOpenChatPrompt()
    {
        if (!_chatPrompt.HasPending) return false;
        var resolution = _chatPrompt.Consume(_girlChat, BuildGirlChatContext(), _session.TodoItems);
        if (resolution is null) return false;

        var entry = GirlChatCatalog.RenderWithTask(resolution.Entry, resolution.Task?.Text);
        var presentation = _girlChat.ToPresentation(entry, Sim.ElapsedSeconds);
        if (!_bubble.OpenCasual(presentation, Story.GirlMoodState, Story.PendingStoryDialogueCount))
            return false;

        _activePromptTaskId = resolution.Task?.Id;
        AudioController.TryPlaySfx("ui_click");
        _bubble.Update(0f, _session, canDisplay: true);
        UpdateBadgeLayout();
        UpdateControlUiLayout(0f);
        UpdateHoverAndClickThrough(0.1f, force: true);
        QueueRedraw();
        return true;
    }

    private void OnDialogueChoiceSelected(string choiceId)
    {
        if (_cutscene.IsActive) return;
        var choice = _bubble.SelectChoice(choiceId);
        if (choice is null) return;

        double now = _clock.Elapsed.TotalSeconds;
        switch (choice.SuggestedAction)
        {
            case "start_focus":
                             break;
            case "complete_task":
                if (_activePromptTaskId is not null && _session.SetTodoCompleted(_activePromptTaskId, true, DateTimeOffset.UtcNow))
                    ShowStatusToast("메모 하나를 완료로 표시했습니다.", now, 3.0);
                break;
        }
        _activePromptTaskId = null;

        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void UpdateTalkPromptIndicators()
    {
        bool pending = _chatPrompt.HasPending && CanOpenGirlChat;
        _compactHud?.SetTalkPrompt(pending);
        _hudOverlays?.SetTalkPrompt(pending);
    }
}
