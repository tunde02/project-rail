using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 대화 말풍선·컷신 재생 흐름 제어 및 상태 배너·토스트 표시 계산.
/// </summary>
public partial class Main
{
    private double _casualClosedAtSec = -10.0;
    private const double CasualReopenCooldownSec = 0.35;

    private bool CanOpenGirlChat =>
        !_cutscene.IsActive
        && _state is not (DockState.Collapsed or DockState.Medium)
        && !_bubble.IsOpen
        && _girlChat.Entries.Count > 0;

    private GirlChatContext BuildGirlChatContext()
    {
        var crewIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Sim.Crew.Count; i++)
            crewIds.Add(Sim.Crew[i].Id);

        return new GirlChatContext(
            GirlMoodState: Story.GirlMoodState,
            MotionState: Sim.MotionState,
            Section: Sim.Section,
            Flags: Story.Flags,
            CrewIds: crewIds,
            // 단위 ②: 대사 시간대도 하늘과 같은 게임 내 시각을 쓴다(개발 옵션 --dev-time 우선).
            LocalHour: (int)Math.Floor(_devTimeHours ?? _session.GameTimeHours));
    }

    private void OpenGirlCasualChat()
    {
        if (!CanOpenGirlChat)
            return;

        double now = _clock.Elapsed.TotalSeconds;
        if (_bubble.IsCasualOpen)
        {
            AudioController.TryPlaySfx("page_turn");
            OnDialogueBubbleAdvance();
            if (!_bubble.IsCasualOpen)
                _casualClosedAtSec = now;
            return;
        }

        if (now - _casualClosedAtSec < CasualReopenCooldownSec)
            return;

        // 5.4절: 알림 점이 붙은 선택지 대화가 있으면 그것을 먼저 연다.
        if (TryOpenChatPrompt())
            return;

        var ctx = BuildGirlChatContext();

        var entry = _girlChat.PickNext(ctx, _rng);
        if (entry is null)
        {
            ShowStatusToast("태엽 소녀가 조용히 창밖을 바라보고 있습니다.", now, 3.0);
            UpdateControlUiLayout(0f);
            QueueRedraw();
            return;
        }

        var presentation = _girlChat.ToPresentation(entry, Sim.ElapsedSeconds);
        if (_bubble.OpenCasual(presentation, Story.GirlMoodState, Story.PendingStoryDialogueCount))
        {
            AudioController.TryPlaySfx("ui_click");
            _bubble.Update(0f, _session, canDisplay: true);
            UpdateBadgeLayout();
            UpdateControlUiLayout(0f);
            UpdateHoverAndClickThrough(0.1f, force: true);
            QueueRedraw();
        }
    }

    private void OnFocusTimerCompleted()
    {
        double now = _clock.Elapsed.TotalSeconds;
        AudioController.TryPlaySfx("station_bell");
        // 통계·보상과 같은 값: 시작할 때 고정한 세션 길이(도중 프리셋 변경 무시)
        int mins = _session.FocusTimer.SessionWorkMinutes;
        int brk = _session.FocusTimer.SessionBreakMinutes;
        var reward = _session.LastFocusReward;
        bool granted = reward is { Granted: true };
        bool hasCoins = granted && reward!.Coins >= 0.5;
        bool hasFuel = granted && reward!.FuelAdded >= 0.5;
        string rewardToast = (hasCoins, hasFuel) switch
        {
            (true, true) => $" 금화 +{reward!.Coins:N0} · 연료 +{reward.FuelAdded:N0}.",
            (true, false) => $" 금화 +{reward!.Coins:N0} (연료 탱크 가득).",
            (false, true) => $" 연료 +{reward!.FuelAdded:N0}.",
            _ => reward is { TimeCheckPassed: false, Blocks: > 0 } ? " 실제 집중 시간이 짧아 보상은 없습니다." : "",
        };
        ShowStatusToast($"★ 집중 주행 {mins}분 완료!{rewardToast} {brk}분 휴식을 시작합니다.", now, 6.0);

        if (CanOpenGirlChat && !_bubble.IsCasualOpen)
        {
            bool unlocked = _session.IsCompanionUnlocked;
            string rewardLine = (hasCoins, hasFuel) switch
            {
                (true, true) => $" 금화 {reward!.Coins:N0}, 연료 {reward.FuelAdded:N0}을 실었어요.",
                (true, false) => $" 금화 {reward!.Coins:N0}을 챙겼어요 (연료 탱크는 이미 가득 찼네요).",
                (false, true) => $" 연료 {reward!.FuelAdded:N0}을 실었어요.",
                _ => "",
            };
            string text = unlocked
                ? $"{mins}분 동안 정말 집중해서 달려오셨네요!{rewardLine} 잠깐 어깨도 펴고 {brk}분만 숨 돌리고 가요."
                : $"{mins}분 집중 구간이 끝났어요.{rewardLine} {brk}분 동안 잠시 휴식하는 편이 좋겠어요.";
            var line = new DialogueLine
            {
                Speaker = "girl",
                Mood = unlocked ? "smile" : "neutral",
                Text = text,
            };
            var pres = new NarrativePresentation(
                EntryId: $"casual:focus_done#{_session.DailyStats.FocusSessionsCompleted}",
                SourceId: "focus_done",
                Kind: NarrativeKind.Bubble,
                DisplayMode: CutsceneDisplayMode.Notification,
                Title: "집중 주행 완료",
                Lines: new[] { line },
                PlayAlertSound: false,
                OccurredAtElapsedSeconds: Sim.ElapsedSeconds,
                Priority: 0,
                Presentation: DialoguePresentation.Ambient);
            if (_bubble.OpenCasual(pres, Story.GirlMoodState, Story.PendingStoryDialogueCount))
                _bubble.Update(0f, _session, canDisplay: true);
        }
        else if (_session.IsCompanionUnlocked && _session.CompanionSettings.AutonomousChatterEnabled)
        {
            _ambientChatterScheduler.RequestTrigger("focus_completed");
        }

        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void OnFocusBreakCompleted()
    {
        AudioController.TryPlaySfx("ui_click");
        ShowStatusToast("휴식 시간이 끝났습니다. 원하실 때 다음 집중 주행을 시작해 보세요.", _clock.Elapsed.TotalSeconds, 5.0);
        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void OnDialogueBubbleAdvance()
    {
        if (_cutscene.IsActive) return;
        // 마지막 줄을 넘겨 닫힌 경우만 완독이다(Dismiss·뷰 전환으로 닫힌 것은 아니다).
        string? questStoryId = PeekOpenQuestStoryInstanceId();
        if (_bubble.Advance(_session))
        {
            if (questStoryId is not null && !_bubble.IsCasualOpen) CompleteQuestStory(questStoryId);
            UpdateBadgeLayout();
            UpdateControlUiLayout(0f);
            QueueRedraw();
        }
    }

    private void OnCutsceneAdvance()
    {
        if (!_cutscene.IsActive) return;
        _cutscene.AdvanceOrComplete(out var completedCut, out bool wasReplay);
        CompleteOrRefreshCutscene(completedCut, dismissed: false, wasReplay);
    }

    private void OnCutsceneSkip()
    {
        if (!_cutscene.IsActive) return;
        _cutscene.Skip(out var completedCut, out bool wasReplay);
        CompleteOrRefreshCutscene(completedCut, dismissed: false, wasReplay);
    }

    private void OnCutsceneLater()
    {
        if (!_cutscene.IsActive) return;
        if (_cutscene.DismissLater())
            CompleteOrRefreshCutscene(null, dismissed: true, wasReplay: false);
    }

    private void CompleteOrRefreshCutscene(NarrativePresentation? completedCut, bool dismissed, bool wasReplay)
    {
        if (completedCut is not null)
        {
            if (!wasReplay)
            {
                _session.CompleteCutscene(completedCut.SourceId);
                _session.MarkJournalRead(completedCut.EntryId);
            }
            FinishCutsceneSession();
        }
        else if (dismissed)
        {
            FinishCutsceneSession();
        }
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void ComputeStatusBanner(double now, out string? text, out Color color, out Rect2 rect)
    {
        text = null;
        color = UiStyle.BrassBright;
        rect = new Rect2();

        bool hasActiveToast = _statusToastText != null && now <= _statusToastUntil;
        if (hasActiveToast)
        {
            text = _statusToastText;
            color = UiStyle.BrassBright;
        }
        else if (_storyLoadError != null)
        {
            text = $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}";
            color = new Color(1f, 0.55f, 0.32f);
        }
        else if (_saveReadOnlyReason != null)
        {
            text = $"⚠ {_saveReadOnlyReason}";
            color = UiStyle.AlertAmber;
        }
        else if (_listenerError != null)
        {
            text = $"키보드 감지 실패: {_listenerError}";
            color = new Color(1f, 0.4f, 0.4f);
        }

        if (text is null) return;

        var font = ArtAssets.LoadUiFont();
        if (_hudRect.Size.X > 1f)
        {
            int fs = Fs(FontDp - 1);
            float maxBannerW = Mathf.Max(Px(120), _winSize.X - Px(40));
            float textW = Mathf.Min(maxBannerW - Px(16), font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X);
            float bannerH = Px(22);
            float bannerW = textW + Px(18);
            // 720p 등 HUD 위 여백이 배너보다 좁으면 HUD 윗줄을 덮지 않도록 HUD 오른쪽 상단으로 옮긴다(교차 검토 3-6).
            if (_hudRect.Position.Y >= bannerH + Px(6))
            {
                rect = new Rect2(_hudRect.Position.X, _hudRect.Position.Y - bannerH - Px(4), bannerW, bannerH);
            }
            else
            {
                float rightX = _hudRect.End.X + Px(8);
                float availW = Mathf.Max(Px(80), _winSize.X - rightX - Px(8));
                rect = new Rect2(rightX, Px(6), Mathf.Min(bannerW, availW), bannerH);
            }
        }
        else if (_expandedRect.Size.X > 1f)
        {
            if (!hasActiveToast || (_expandedShell?.HeaderToastDrawn ?? false))
            {
                text = null;
                return;
            }
            float bannerH = Px(22);
            float bannerW = Mathf.Min(_expandedRect.Size.X - Px(24), Px(460));
            rect = new Rect2(_expandedRect.Position.X + Px(12), _expandedContentRect.Position.Y + Px(2), bannerW, bannerH);
        }
        else
        {
            text = null;
        }
    }

    private void OnCabinQueueProcessed(ZoneType zone, bool succeeded)
    {
        double now = _clock.Elapsed.TotalSeconds;
        string zoneName = TrainSkin.Active[zone].Name;
        if (succeeded)
        {
            int cabins = Sim.ZoneOf(zone).Cabins;
            ShowStatusToast($"★ {zoneName} 예약 선실 증설 완료 (선실 {cabins}개)", now, 5.0);
        }
        else
        {
            ShowStatusToast($"⚠ {zoneName} 예약 선실 증설 보류(자원 부족 — 정차 중 취소 가능)", now, 5.0);
        }
    }
}
