using System;
using System.Collections.Generic;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 동반자 v2 단위 ③: 단편 승객 퀘스트 팝업·이야기 듣기·3뷰 배지 배선(COMPANION_V2_TECH 6장).
/// - 규칙·타이머·보상은 GameSession.Quest(코어)가 맡고, 여기서는 팝업 배치·버튼 처리·토스트만 한다.
/// - 해금(기쁨) 전에는 여는 버튼·확장 셸 버튼·배지·메뉴를 모두 숨기거나 끈다.
/// - [이야기 듣기]는 팝업을 닫고 같은 말풍선(일상 대화 경로)에 SourceId "quest:{instanceId}"로 연다.
///   마지막 줄을 넘겨 닫힌 경우에만 완독으로 본다(Main.Narrative.OnDialogueBubbleAdvance).
/// </summary>
public partial class Main
{
    private const string QuestPopupScenePath = "res://ui/QuestPopupPanel.tscn";
    private const int ViewMenuQuestId = 291;

    private QuestPopupPanel? _questPanel;

    /// <summary>해금 후 의뢰 알림 수(제안 + 완료 가능). 해금 전·엔진 없음이면 0.</summary>
    private int QuestAlertCount => _session?.QuestAlertCount ?? 0;

    private bool IsQuestFeatureAvailable => _session is { IsCompanionUnlocked: true, HasQuestEngine: true };

    private void InitQuests(DateTimeOffset utcNow)
    {
        _session.QuestReady += OnQuestReady;
        _session.QuestCompleted += OnQuestCompleted;
        _session.AttachQuests(LoadQuestCatalog(), utcNow);
    }

    private static PassengerQuestCatalog LoadQuestCatalog()
    {
        try
        {
            string? json = TryReadResOrAdjacentJson("res://data/passenger_quests.json", "passenger_quests.json");
            if (string.IsNullOrWhiteSpace(json))
            {
                GD.PushWarning("승객 의뢰 파일(passenger_quests.json)을 찾을 수 없습니다.");
                return PassengerQuestCatalog.Empty;
            }
            return PassengerQuestCatalog.LoadFromJson(json);
        }
        catch (Exception e)
        {
            GD.PushWarning($"승객 의뢰 카탈로그 로드 실패(비활성): {e.Message}");
            return PassengerQuestCatalog.Empty;
        }
    }

    private void SetupQuestUi()
    {
        if (_controlLayer is null) return;
        var packed = ResourceLoader.Load<PackedScene>(QuestPopupScenePath);
        if (packed is null)
        {
            GD.PushWarning($"의뢰 팝업 장면 로드 실패: {QuestPopupScenePath}");
        }
        else
        {
            _questPanel = packed.Instantiate<QuestPopupPanel>();
            _questPanel.Theme = ArtAssets.LoadUiTheme();
            _questPanel.OpenTogglePressed += ToggleQuestPanel;
            _questPanel.CloseRequested += OnQuestCloseRequested;
            _questPanel.AcceptRequested += OnQuestAcceptRequested;
            _questPanel.DeclineRequested += OnQuestDeclineRequested;
            _questPanel.AbandonRequested += OnQuestAbandonRequested;
            _questPanel.CompleteRequested += OnQuestCompleteRequested;
            _questPanel.StoryRequested += TryStartQuestStory;
            _questPanel.ContextMenuRequested += ShowViewContextMenu;
            _questPanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_questPanel);
            // 메모 팝업과 같은 층(말풍선·칩보다 위, 사운드 패널·툴팁보다 아래)
            if (_soundPanel is not null)
                _controlLayer.MoveChild(_questPanel, _soundPanel.GetIndex());
        }
        if (_expandedShell is not null) _expandedShell.QuestPressed += ToggleQuestPanel;
    }

    private void TeardownQuestUi()
    {
        if (_session is not null)
        {
            _session.QuestReady -= OnQuestReady;
            _session.QuestCompleted -= OnQuestCompleted;
        }
        if (_questPanel is not null)
        {
            _questPanel.OpenTogglePressed -= ToggleQuestPanel;
            _questPanel.CloseRequested -= OnQuestCloseRequested;
            _questPanel.AcceptRequested -= OnQuestAcceptRequested;
            _questPanel.DeclineRequested -= OnQuestDeclineRequested;
            _questPanel.AbandonRequested -= OnQuestAbandonRequested;
            _questPanel.CompleteRequested -= OnQuestCompleteRequested;
            _questPanel.StoryRequested -= TryStartQuestStory;
            _questPanel.ContextMenuRequested -= ShowViewContextMenu;
            _questPanel.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_expandedShell is not null) _expandedShell.QuestPressed -= ToggleQuestPanel;
    }

    /// <summary>_Process에서 SyncTunedWeather 뒤에 부른다. 비배속 실경과(AppliedWallDeltaSeconds)만 넘긴다.</summary>
    private void UpdateQuestsFrame(double wallDt)
    {
        _session.UpdateQuests(wallDt, _state is DockState.Collapsed or DockState.Medium, _weatherDirector.ActiveKind);
    }

    private void LayoutQuestPanel(Vector2 winVec)
    {
        _expandedShell?.SetQuestState(IsQuestFeatureAvailable, QuestAlertCount);
        if (_questPanel is null) return;
        if (!IsQuestFeatureAvailable)
        {
            _questPanel.HideAll();
            _questPanel.Visible = false;
            return;
        }

        // [의뢰]는 [메모] 왼쪽. 메모 버튼이 없으면(말풍선 표시 중 등) 메모와 같은 기준점을 쓴다.
        var memoRect = _todoPanel?.OpenButtonRect ?? new Rect2();
        float openRight = memoRect.Size.X > 1f
            ? memoRect.Position.X - Px(6)
            : (_focusChip is { Visible: true } && _focusChip.ChipRect.Size.X > 1f
                ? _focusChip.ChipRect.Position.X - Px(6)
                : (_focusChipRightX > 0f ? _focusChipRightX : winVec.X - Px(12)));
        var (showOpenButton, right, dock, width, maxH) = ComputeRightDockLayout(winVec, openRight);

        _questPanel.UpdateState(
            _session.OfferedQuests,
            _session.ActiveQuests,
            QuestAlertCount,
            winVec,
            _scale,
            showOpenButton,
            right,
            Px(10),
            dock,
            width,
            maxH,
            _clock.Elapsed.TotalSeconds);
    }

    /// <summary>중간 뷰 [의뢰 N] 배지: 일반 뷰로 돌린 뒤 의뢰 팝업을 연다.</summary>
    private void OnMediumQuestBadgePressed()
    {
        if (_state != DockState.Medium || !IsQuestFeatureAvailable) return;
        SwitchToNormalBar();
        OpenQuestPanel();
    }

    private void HideQuestPanel()
    {
        if (_questPanel is null) return;
        _questPanel.Close();
        _questPanel.Visible = false;
    }

    private void OpenQuestPanel()
    {
        if (_questPanel is null || !IsQuestFeatureAvailable || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium) return;
        if (!_questPanel.IsOpen) _questPanel.Open();
        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void CloseQuestPanel() => _questPanel?.Close();

    private void ToggleQuestPanel()
    {
        if (_questPanel is null || !IsQuestFeatureAvailable || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium) return;
        AudioController.TryPlaySfx("ui_click");
        if (_questPanel.IsOpen)
        {
            CloseQuestPanel();
            UpdateMenus();
            UpdateControlUiLayout(0f);
            QueueRedraw();
        }
        else
        {
            OpenQuestPanel();
        }
    }

    private void OnQuestCloseRequested()
    {
        CloseQuestPanel();
        UpdateMenus();
        UpdateControlUiLayout(0f);
    }

    private void OnQuestAcceptRequested(string instanceId)
    {
        if (_session.AcceptQuest(instanceId))
            AudioController.TryPlaySfx("ui_click");
        else
            QuestDenied("지금은 이 의뢰를 받을 수 없습니다.");
    }

    private void OnQuestDeclineRequested(string instanceId)
    {
        if (_session.DeclineQuest(instanceId))
            AudioController.TryPlaySfx("page_turn");
    }

    private void OnQuestAbandonRequested(string instanceId)
    {
        if (_session.AbandonQuest(instanceId))
            AudioController.TryPlaySfx("page_turn");
    }

    private void OnQuestCompleteRequested(string instanceId)
    {
        if (_session.CompleteQuest(instanceId, DateTimeOffset.UtcNow, out string? failReason) is null)
            QuestDenied(failReason ?? "아직 마칠 수 없는 의뢰입니다.");
    }

    private void QuestDenied(string message)
    {
        AudioController.TryPlaySfx("denied");
        _questPanel?.ShowStatus(message, _clock.Elapsed.TotalSeconds, 4.0);
    }

    /// <summary>[이야기 듣기]: 팝업을 닫고 승객 이야기를 말풍선으로 연다. 스토리 대화가 열려 있으면 열지 않는다.</summary>
    private void TryStartQuestStory(string instanceId)
    {
        var q = _session.FindActiveQuest(instanceId);
        if (q is null || q.Kind != QuestKind.ListenStory || q.State != QuestState.Active
            || q.Def.StoryLines is not { Count: > 0 } lines)
            return;
        if (_cutscene.IsActive || _bubble.IsOpen || _state is DockState.Collapsed or DockState.Medium)
        {
            QuestDenied("다른 대화를 마친 뒤에 이야기를 들을 수 있어요.");
            return;
        }

        var pres = new NarrativePresentation(
            EntryId: $"quest:{instanceId}:story",
            SourceId: DialogueBubblePanel.QuestStorySourcePrefix + instanceId,
            Kind: NarrativeKind.Bubble,
            DisplayMode: CutsceneDisplayMode.Notification,
            Title: q.Def.Title,
            Lines: lines,
            PlayAlertSound: false,
            OccurredAtElapsedSeconds: Sim.ElapsedSeconds,
            Priority: 0,
            Presentation: DialoguePresentation.Ambient,
            Choices: q.Def.StoryChoices);

        CloseQuestPanel();
        if (_bubble.OpenCasual(pres, Story.GirlMoodState, Story.PendingStoryDialogueCount))
        {
            AudioController.TryPlaySfx("page_turn");
            _bubble.Update(0f, _session, canDisplay: true);
        }
        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    /// <summary>열려 있는 말풍선이 승객 의뢰 이야기면 그 인스턴스 id(선택지 답으로 이어진 뒤에도 같다).</summary>
    private string? PeekOpenQuestStoryInstanceId()
    {
        if (!_bubble.IsCasualOpen) return null;
        string? source = _bubble.CasualSourceId;
        const string prefix = DialogueBubblePanel.QuestStorySourcePrefix;
        return source is not null && source.StartsWith(prefix, StringComparison.Ordinal) && source.Length > prefix.Length
            ? source[prefix.Length..]
            : null;
    }

    /// <summary>마지막 줄을 넘겨 이야기 말풍선이 닫혔을 때만 부른다. QuestReady 토스트가 따라 나간다.</summary>
    private void CompleteQuestStory(string instanceId) => _session.CompleteListenStoryQuest(instanceId);

    private void OnQuestReady(QuestViewItem q)
    {
        AudioController.TryPlaySfx("unlock", 0.3f);
        ShowStatusToast($"승객 의뢰 「{q.Def.Title}」 달성 — [의뢰]에서 [완료]를 눌러 보상을 받으세요.", _clock.Elapsed.TotalSeconds, 5.0);
    }

    private void OnQuestCompleted(QuestCompletionRewardResult r)
    {
        AudioController.TryPlaySfx("coin");
        var parts = new List<string>(3);
        if (r.Coins >= 0.5) parts.Add($"금화 +{r.Coins:N0}");
        if (r.FuelAdded >= 0.05) parts.Add($"연료 +{r.FuelAdded:0.#}");
        else if (r.Def.Reward.FuelRatio > 0) parts.Add("연료 탱크 가득");
        if (r.Gears >= 0.05) parts.Add($"톱니 +{r.Gears:0.#}");
        string reward = parts.Count > 0 ? $" ({string.Join(" · ", parts)})" : "";
        string note = string.IsNullOrWhiteSpace(r.Def.CompletionNote) ? "" : $" {r.Def.CompletionNote}";
        ShowStatusToast($"의뢰 「{r.Def.Title}」 완료{reward}.{note}", _clock.Elapsed.TotalSeconds, 6.0);
    }

    // ── 보기 메뉴(Main.Menus.cs는 호출 3줄만 둔다) ──

    private void AddQuestMenuItem() => _viewMenu?.AddItem("승객 의뢰 열기/닫기", ViewMenuQuestId);

    private void UpdateQuestMenuItem()
    {
        if (_viewMenu is null) return;
        int idx = _viewMenu.GetItemIndex(ViewMenuQuestId);
        if (idx < 0) return;
        _viewMenu.SetItemDisabled(idx, !IsQuestFeatureAvailable);
        _viewMenu.SetItemText(idx, QuestAlertCount > 0 ? $"승객 의뢰 열기/닫기 ({QuestAlertCount})" : "승객 의뢰 열기/닫기");
    }

    private bool HandleQuestMenuId(long id)
    {
        if (id != ViewMenuQuestId) return false;
        if (_state is DockState.Collapsed or DockState.Medium) SwitchToNormalBar();
        ToggleQuestPanel();
        return true;
    }
}
