using System;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>Control UI 장면 프레임 배치·상태 동기화(Main.ControlUi.cs에서 분리, 동작 변경 없음).</summary>
public partial class Main
{
    private void UpdateControlUiLayout(float dt = 0f)
    {
        if (_controlLayer is null || _session is null) return;

        double now = _clock.Elapsed.TotalSeconds;
        var winVec = new Vector2(_winSize.X, _winSize.Y);
        bool isCollapsedVisible = _state == DockState.Collapsed;
        bool isMediumVisible = !_cutscene.IsActive && _state == DockState.Medium;
        bool isStandardOrCutscene = _state is not (DockState.Collapsed or DockState.Medium);
        bool canShowStandardLayer = !_cutscene.IsActive && isStandardOrCutscene;
        _controlLayer.Visible = true;

        if (_miniTabPanel is not null)
        {
            _miniTabPanel.Visible = isCollapsedVisible;
            if (isCollapsedVisible)
            {
                bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
                int passiveCount = UnreadDialogueBadgeCount() + _session.UnseenMilestoneCount + (hasOffline ? 1 : 0) + QuestAlertCount;
                _miniTabPanel.UpdateState(
                    winVec,
                    _scale,
                    Sim,
                    _buffs,
                    now,
                    _collapsedHovered,
                    Story.PendingStoryDialogueCount,
                    Story.PendingCutsceneCount,
                    passiveCount,
                    QuestAlertCount);
            }
        }

        if (_mediumOverlay is not null)
        {
            _mediumOverlay.Visible = isMediumVisible;
            if (isMediumVisible)
            {
                int pendingDialogue = Story.PendingStoryDialogueCount;
                int urgentCount = pendingDialogue
                    + Story.CountPendingCutscenes(CutsceneDisplayMode.Forced)
                    + PendingNotificationCutsceneCount();
                bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
                int passiveCount = UnreadDialogueBadgeCount() + _session.UnseenMilestoneCount + (hasOffline ? 1 : 0);
                _mediumOverlay.UpdateState(
                    winVec,
                    _scale,
                    Sim,
                    _buffs,
                    now,
                    _exterior.TrainBounds,
                    pendingDialogue,
                    urgentCount,
                    passiveCount,
                    QuestAlertCount);
            }
        }

        // UI-03: 컴팩트 HUD (일반 뷰·컷신 중 표시, 최소화/중간/확장 5탭/순수 외부 뷰에서 숨김)
        UpdateRoomDetailLayout();
        bool showCompactHud = isStandardOrCutscene && _hudRect.Size.X > 1f;
        if (_compactHud is not null)
        {
            _compactHud.Visible = showCompactHud;
            if (showCompactHud)
            {
                var (stayLabel, staying) = GetStayButtonVisual(compact: true);
                _compactHud.UpdateState(
                    _hudRect,
                    _scale,
                    Sim,
                    _buffs,
                    _barDisplay,
                    _barPeak,
                    BarsPerGroup,
                    SegmentCount,
                    now,
                    FormatMotionShort(),
                    _state == DockState.Docked,
                    stayLabel,
                    staying,
                    _view == ActiveView.ExteriorView,
                    CanOpenGirlChat);
            }
        }

        // UI-08: 통합 중앙 팝업(4탭 슬림 허브 [열차 | 자원 | 승무원 | 기록]) + [기록] 하위 칩 바
        Vector2 popupOverlayPos = IsFixedCanvasActive ? new Vector2(0, -_canvasOffsetY) : Vector2.Zero;
        Vector2 popupOverlaySize = IsFixedCanvasActive
            ? new Vector2(_osWinSize.X, _osWinSize.Y)
            : winVec;
        float visibleWorldH = IsFixedCanvasActive ? MathF.Max(1f, _revealAnim.CurrentHeight) : winVec.Y;
        bool showExpandedShell = canShowStandardLayer && _state is DockState.Docked or DockState.Expanded && IsPanelExpandedView && _expandedRect.Size.X > 1f;
        if (_expandedShell is not null)
        {
            if (showExpandedShell)
            {
                // 미확인 승차권 스탬프는 일지/기록 배지에 합산한다(COMPANION_V2_TECH 7.2절).
                int unreadDialogue = UnreadDialogueBadgeCount();
                int unseenStamps = _session.UnseenMilestoneCount;
                int unreadCodex = _session.Codex.CountUnread(Story);
                int unassignedCrew = 0;
                for (int i = 0; i < Sim.Crew.Count; i++)
                    if (!Sim.Crew[i].IsAssigned) unassignedCrew++;
                bool fuelStalled = Sim.MotionState == TrainMotionState.StalledOutOfFuel;

                string[] tabLabels =
                {
                    "열차",
                    "자원",
                    unassignedCrew > 0 ? $"승무원 (!{unassignedCrew})" : "승무원",
                    "기록",
                };
                bool[] tabDots = { IsTunerReady(), fuelStalled, unassignedCrew > 0, (unreadDialogue + unseenStamps + unreadCodex) > 0 };
                string[] subLabels =
                {
                    unreadDialogue > 0 ? $"일지 ({unreadDialogue})" : "일지",
                    unreadCodex > 0 ? $"도감 ({unreadCodex})" : "도감",
                    unseenStamps > 0 ? $"스탬프 ({unseenStamps})" : "스탬프",
                };
                bool[] subDots = { unreadDialogue > 0, unreadCodex > 0, unseenStamps > 0 };
                int activeTabIdx = _view switch
                {
                    ActiveView.InteriorView => 0,
                    ActiveView.ResourceView => 1,
                    ActiveView.CrewView => 2,
                    ActiveView.JournalView or ActiveView.CodexView => 3,
                    _ => 0,
                };
                int activeSubIdx = _view == ActiveView.CodexView
                    ? 1
                    : (_journalTab?.IsStampViewOpen == true ? 2 : 0);
                string summary = $"{Sim.Coins:N0}G | 톱니 {Sim.Gears:0} | 연료 {Sim.TankRatio * 100:0}%";
                string? activeToast = (_statusToastText != null && now <= _statusToastUntil) ? _statusToastText : null;

                string? errText = _storyLoadError is not null
                    ? $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}"
                    : _saveReadOnlyReason is not null
                        ? $"⚠ {_saveReadOnlyReason}"
                        : _listenerError is not null
                            ? $"⚠ 키보드 감지 실패: {_listenerError}"
                            : null;
                Color errCol = _storyLoadError is not null
                    ? new Color(1f, 0.55f, 0.32f)
                    : _saveReadOnlyReason is not null ? UiStyle.AlertAmber : new Color(1f, 0.45f, 0.42f);

                _expandedShell.UpdateState(
                    _expandedRect, popupOverlayPos, popupOverlaySize, visibleWorldH, _scale,
                    activeTabIdx, activeSubIdx, tabLabels, tabDots, subLabels, subDots,
                    summary, activeToast, _devStoryMode, errText, errCol,
                    showDim: !IsRoomDetailOpen);
            }
            else
            {
                _expandedShell.Visible = false;
            }
        }

        if (_journalTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.JournalView)
                _journalTab.UpdateState(_expandedContentRect, _session, _scale);
            else
                _journalTab.Visible = false;
        }
        if (_crewTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.CrewView)
                _crewTab.UpdateState(_expandedContentRect, _session, now, _scale);
            else
                _crewTab.Visible = false;
        }
        if (_resourceTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.ResourceView)
                _resourceTab.UpdateState(_expandedContentRect, _session, _buffs, _barDisplay, _barPeak, now, _scale);
            else
                _resourceTab.Visible = false;
        }
        if (_codexTab is not null)
        {
            if (showExpandedShell && _view == ActiveView.CodexView)
                _codexTab.UpdateState(_expandedContentRect, _session, now, _scale);
            else
                _codexTab.Visible = false;
        }
        bool showInteriorUi = showExpandedShell && _view == ActiveView.InteriorView;
        if (showInteriorUi)
            _interior.UpdateViewportRect(_expandedContentRect, _scale);
        if (_interiorCanvasHost is not null)
        {
            _interiorCanvasHost.Visible = showInteriorUi;
            if (showInteriorUi)
            {
                _interiorCanvasHost.Position = _interior.ViewportRect.Position;
                _interiorCanvasHost.Size = _interior.ViewportRect.Size;
                _interiorCanvasHost.QueueRedraw();
            }
        }
        if (_interiorPanel is not null)
        {
            if (showInteriorUi)
                _interiorPanel.UpdateState(_expandedContentRect, _interior, Sim, _buffs, now, _scale);
            else
                _interiorPanel.Visible = false;
        }
        if (_tunerCard is not null)
        {
            if (showInteriorUi && IsTunerCardVisible)
            {
                _tunerCard.SetWeatherState(BuildWeatherTunerCardState());
                _tunerCard.UpdateState(_interior.ViewportRect, EmotionTunerPanel.Evaluate(Story, Sim), now, _scale);
            }
            else
                _tunerCard.Visible = false;
        }

        // UI-07: 공통 호버 툴팁 Control (일반 뷰 중앙 팝업 위에서도 음수 Y 클램핑이 되지 않도록 OS 캔버스 전체 영역 기준 배치)
        if (_tooltipPanel is not null)
        {
            if (canShowStandardLayer && _tooltip.IsVisible)
                _tooltipPanel.UpdateState(_tooltip, popupOverlayPos, popupOverlaySize, _scale);
            else
                _tooltipPanel.Visible = false;
        }

        // UI-04: 알림 배지 3종 + 토스트/오류 배너 + 외부 뷰 [◀ 패널] + [DEV] 버튼
        if (_hudOverlays is not null)
        {
            _hudOverlays.Visible = isStandardOrCutscene;
            if (isStandardOrCutscene)
            {
                bool isPureExterior = !_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior;
                ComputeStatusBanner(now, out string? bannerText, out Color bannerColor, out Rect2 bannerRect);
                Rect2 effectiveDevRect = _devBtnRect;
                if (showExpandedShell && _devStoryMode && _expandedShell is not null)
                {
                    Rect2 spacerRect = _expandedShell.DevSpacerRect;
                    if (spacerRect.Size.X > 1f)
                    {
                        float devW = Px(64), devH = Px(22);
                        effectiveDevRect = new Rect2(
                            spacerRect.Position.X + (spacerRect.Size.X - devW) * 0.5f,
                            _expandedRect.Position.Y + Px(9),
                            devW,
                            devH);
                    }
                }
                int incompleteTodos = 0;
                for (int i = 0; i < _session.TodoItems.Count; i++)
                    if (!_session.TodoItems[i].IsCompleted) incompleteTodos++;
                _hudOverlays.UpdateState(
                    winVec,
                    _scale,
                    now,
                    _dialogueBadgeRect,
                    Story.PendingStoryDialogueCount,
                    ShouldShowDialogueBadge,
                    isPureExterior ? new Rect2() : _sceneBadgeRect,
                    isPureExterior ? 0 : PendingNotificationCutsceneCount(),
                    isPureExterior ? new Rect2() : _journalBadgeRect,
                    isPureExterior ? 0 : UnreadDialogueBadgeCount(),
                    _exteriorReturnBtnRect,
                    _exteriorTalkBtnRect,
                    _exteriorMemoBtnRect,
                    incompleteTodos,
                    _exteriorReturnAlpha,
                    !_cutscene.IsActive && _view == ActiveView.ExteriorView,
                    isPureExterior,
                    CanOpenGirlChat,
                    isPureExterior,
                    effectiveDevRect,
                    _simSpeedScale,
                    _devStoryMode,
                    isPureExterior ? null : bannerText,
                    bannerColor,
                    bannerRect);
            }
        }

        // UI-05: 스토리 대화 말풍선 (Collapsed/Medium/컷신 활성 시 Visible=false 보장)
        if (_bubblePanel is not null)
        {
            if (canShowStandardLayer && _bubble.IsVisible)
            {
                bool isPureExterior = _view == ActiveView.ExteriorView && _hideHudInExterior;
                bool panelCoversCenter = !isPureExterior && IsPanelExpandedView;
                _bubblePanel.UpdateState(
                    _bubble,
                    winVec,
                    _exterior.TrainBounds,
                    isPureExterior ? new Rect2() : _hudRect,
                    panelCoversCenter,
                    _scale,
                    _expandedRect);
            }
            else
            {
                _bubblePanel.Visible = false;
            }
        }

        // UI-06: 컷신 오버레이 카드 + 2D 무대 클릭 차단기 (중앙 별도 팝업)
        if (_cutscenePanel is not null)
        {
            if (_cutscene.IsActive && isStandardOrCutscene)
                _cutscenePanel.UpdateState(_cutscene, popupOverlayPos, popupOverlaySize, visibleWorldH, _scale);
            else
                _cutscenePanel.Visible = false;
        }

        if (!canShowStandardLayer)
        {
            _offlineBadge?.HideReport();
            _soundPanel?.CloseImmediate();
            if (_focusChip is not null) _focusChip.Visible = false;
            if (_miniChatter is not null) _miniChatter.Visible = false;
            HideCompanionUi();
            return;
        }

        if (_focusChip is not null)
        {
            float rightX = _winSize.X - Px(12);
            if (_devStoryMode && _devBtnRect.Size.X > 1f && _devBtnRect.Position.Y < Px(30) && _devBtnRect.Position.X > _winSize.X * 0.5f)
                rightX = MathF.Min(rightX, _devBtnRect.Position.X - Px(8));
            if (_offlineBadge is { Visible: true })
                rightX = MathF.Min(rightX, _offlineBadge.Position.X - Px(8));
            _focusChipRightX = rightX;
            _focusChip.UpdateState(_session.FocusTimer, DateTimeOffset.UtcNow, winVec, _scale, rightX);
        }

        if (_miniChatter is not null)
        {
            bool canShowMiniChatter = _view is ActiveView.NormalBar or ActiveView.ExteriorView
                && !_cutscene.IsActive
                && !_bubble.IsOpen
                && !_bubble.IsCasualOpen;
            if (canShowMiniChatter && _ambientChatterScheduler.IsActive)
            {
                bool isPureExterior = _view == ActiveView.ExteriorView && _hideHudInExterior;
                _miniChatter.UpdateState(
                    _ambientChatterScheduler,
                    winVec,
                    _exterior.TrainBounds,
                    isPureExterior ? new Rect2() : _hudRect,
                    _focusChip?.ChipRect ?? new Rect2(),
                    _scale);
            }
            else
            {
                _miniChatter.Visible = false;
            }
        }

        if (_offlineBadge is not null)
        {
            bool hasReportableOffline = _view != ActiveView.ExteriorView
                && Sim.HasPendingOfflineRewards
                && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;

            if (!hasReportableOffline)
            {
                _offlineBadge.HideReport();
            }
            else
            {
                _offlineBadge.ApplyScale(_scale);
                _offlineBadge.ShowReport(Sim.PendingOfflineSeconds, Sim.PendingOfflineFuel, Sim.PendingOfflineGears, Sim.PendingOfflineCoins);

                Vector2 size = _offlineBadge.GetCombinedMinimumSize();
                float x = MathF.Max(Px(8), _winSize.X - size.X - Px(10));
                float y = Px(10);
                // 말풍선이 우측에 떠 있을 때 오프라인 배지와 겹치지 않도록 말풍선 왼쪽으로 밀어 배치한다(교차 검토 3-5).
                if (_bubblePanel is { Visible: true })
                {
                    Rect2 bRect = _bubblePanel.BubbleRect;
                    var candidate = new Rect2(x, y, size.X, size.Y);
                    if (candidate.Intersects(bRect))
                    {
                        float shiftedX = bRect.Position.X - size.X - Px(8);
                        if (shiftedX >= Px(8))
                            x = shiftedX;
                    }
                }
                _offlineBadge.Position = new Vector2(x, y);
            }
        }

        if (_soundPanel is { IsOpen: true })
        {
            bool compact = _state == DockState.Docked;
            _soundPanel.SyncMusicBox(
                _session.IsCompanionUnlocked,
                _session.CompanionSettings.UnlockedTrackIds,
                _session.CompanionSettings.SelectedTrackId,
                Sim.Coins);
            // 확장 5탭 뷰에서는 탭 내용 영역 안에, 확장 외부 뷰·일반 바는 창 높이 안에 맞춘다(단위 ②).
            Rect2? soundContentRect = !compact && IsPanelExpandedView && _expandedContentRect.Size.Y > 1f
                ? _expandedContentRect
                : null;
            _soundPanel.UpdateSlideAndLayout(dt, winVec, _scale, compact, soundContentRect);
        }

        UpdateCompanionUi(dt, winVec);
    }
}
