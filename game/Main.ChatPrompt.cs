using System;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 선택지 일상 대화와 조용한 알림 점(COMPANION_V2_TECH 5.4절).
/// - ChatPromptScheduler가 15~30분마다 말 걸 대화 하나를 대기시키면 [대화] 버튼에 알림 점만 붙인다(자동으로 열지 않는다).
/// - 사용자가 [대화]를 누르면 묶어 둔 메모를 다시 확인해 {task} 조사를 렌더링한 뒤 말풍선으로 열고,
///   마지막 줄에서 선택지를 고르면 답 대사와 제안 행동(start_focus·complete_task)을 처리한다.
/// </summary>
public partial class Main
{
    private readonly ChatPromptScheduler _chatPrompt = new();
    private string? _activePromptTaskId;

    private void UpdateChatPrompt(float dt)
    {
        if (dt <= 0f || _session is null) return;
        // 집중·휴식 중에는 말을 걸지 않는다(집중 방해 방지, start_focus 선택지가 헛도는 것도 막는다).
        bool paused = _cutscene.IsActive || _bubble.IsOpen || _bubble.IsCasualOpen || _girlChat.Entries.Count == 0
            || _session.FocusTimer.State != FocusTimerState.Idle;
        _chatPrompt.Update(dt, paused, _girlChat, BuildGirlChatContext, _session.TodoItems);
    }

    /// <summary>알림 점이 붙어 있으면 그 대화를 연다. 열었으면 true(일반 무작위 대화는 열지 않는다).</summary>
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
                // 오너 피드백(2026-12-21): 소녀와의 대화에서 집중한다고 답했을 때 포모도로 타이머를 멋대로 시작하지 않는다.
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
        _expandedShell?.SetTalkPrompt(pending);
    }
}
