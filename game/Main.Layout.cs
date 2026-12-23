using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 창 상태 전환·레이아웃·배지 배치·뷰 전환, 호버 반투명·클릭 투과·툴팁.
/// </summary>
public partial class Main
{
    // ---- 창 상태 & 레이아웃 ----

    private void ApplyState(DockState state)
    {
        long applyStart = Stopwatch.GetTimestamp();
        Vector2I oldWinSize = _winSize;
        Vector2I oldOsWinSize = _osWinSize;
        DockState prevState = _state;
        bool wasCollapsed = _state == DockState.Collapsed;
        bool wasMedium = _state == DockState.Medium;
        bool isMedium = state == DockState.Medium;
        _state = state;
        if (oldWinSize.X > 0 && prevState != state)
            AudioController.TryPlaySfx("view_switch");
        _tooltip.Hide();
        int screen = DisplayServer.GetPrimaryScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        _scale = DisplayServer.ScreenGetDpi(screen) / 96f;
        if (Taskbar.IsAutoHide())
            usable = new Rect2I(usable.Position, usable.Size.X, usable.Size.Y - AutoHideGap);
        ApplyDevScreenOverride(ref usable, ref screenSize);

        var collapsedSize = new Vector2I(Px(CollapsedSizeDp.X), Px(CollapsedSizeDp.Y));
        var legacyCollapsedSize = new Vector2I(Px(LegacyCollapsedDp), Px(LegacyCollapsedDp));
        var mediumSize = new Vector2I(Px(MediumSizeDp.X), Px(MediumSizeDp.Y));
        // L-C: 720p·125% 등 작은 화면·고DPI에서 18% 높이가 HUD(108dp+여백)보다 작아 _hudRect.Y가 음수가 되지 않게 최소 높이 보장
        int minDockedH = Mathf.CeilToInt((HudDp.Y + 16f) * _scale);
        int dockedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * DockedHeightRatio), minDockedH));
        _dockedHeightPx = dockedH;

        // D2/M6/D6: 강제 컷신은 55% 고정 유지, 패널 5탭과 외부 주행 뷰는 40~60%(기본 45%) 공용 설정 적용
        int expandedH;
        if (_cutscene.IsActive)
        {
            expandedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * ExpandedHeightRatio), minDockedH));
        }
        else
        {
            int maxLegacyH = (int)(screenSize.Y * ExpandedHeightRatio);
            int targetH = (int)(screenSize.Y * (_exteriorHeightPercent / 100f));
            int minFloor = IsPanelExpandedView ? Mathf.Min(maxLegacyH, Px(340)) : minDockedH;
            expandedH = Mathf.Min(usable.Size.Y, Mathf.Max(targetH, minFloor));
            _expandedHeightPx = Math.Max(_expandedHeightPx, expandedH);
        }

        // 교차 검토 #5: 논리 뷰 크기(logicalRect)와 OS 창 크기(osRect)를 명시적으로 분리한다.
        Rect2I logicalRect = state switch
        {
            DockState.Collapsed => ResolveCompactWindowRect(collapsedSize, usable, _session.UiSettings.CollapsedTabX, _session.UiSettings.CollapsedTabY, legacyCollapsedSize),
            DockState.Medium => ResolveCompactWindowRect(mediumSize, usable, _session.UiSettings.MediumViewX, _session.UiSettings.MediumViewY),
            DockState.Expanded => BottomStrip(usable, expandedH),
            _ => BottomStrip(usable, dockedH),
        };

        Rect2I osRect;
        if (IsFixedCanvasMode && state is DockState.Docked or DockState.Expanded)
        {
            // 교차 검토 #11: 상태와 무관한 고정 캔버스 높이 계산
            int fixedCanvasH = FixedCanvasPolicy.ComputeFixedCanvasHeight(
                usable.Size.Y, screenSize.Y, ExpandedHeightRatio, _exteriorHeightPercent, Px(340), minDockedH);
            osRect = BottomStrip(usable, fixedCanvasH);
            _expandedHeightPx = Math.Max(_expandedHeightPx, fixedCanvasH);
        }
        else
        {
            osRect = logicalRect;
        }

        _winSize = logicalRect.Size;
        _osWinSize = osRect.Size;
        _canvasOffsetY = _osWinSize.Y - _winSize.Y;
        _fullViewportWidthPx = usable.Size.X;
        ApplyWindowRect(osRect);

        // 교차 검토 #1·#16: 위치 오프셋은 상태 전환 시 1회 고정하고, 노출(클립) 높이만 애니메이션한다.
        Position = new Vector2(0, _canvasOffsetY);
        if (_controlLayer is not null)
            _controlLayer.Offset = new Vector2(0, _canvasOffsetY);

        if (IsFixedCanvasActive)
        {
            bool animate = _devAnimEnabled && !wasCollapsed && !wasMedium && oldWinSize.X > 0;
            _revealAnim.SetTarget(_winSize.Y, animate);
        }
        else
        {
            _revealAnim.Snap(_winSize.Y);
        }
        ApplyFixedCanvasClipAndFade();

        // 10.3절: 오래 접혀 있던 뒤(5초 이상) 펼칠 때만 누적 연출 없이 현재 상태로 스냅한다.
        // 휠클릭 4단계 순환(일반→확대→최소화→중간)으로 최소화를 잠깐 통과할 때는 스냅하지 않아
        // 도착 연출 진행도가 순간이동하지 않고 100% 연속된다(실기 피드백 B-5).
        if (state == DockState.Collapsed && !wasCollapsed)
        {
            _collapsedEnteredSec = _clock.Elapsed.TotalSeconds;
        }
        else if (wasCollapsed && state != DockState.Collapsed)
        {
            _exterior.ClearSteamPuffs();
            if (_clock.Elapsed.TotalSeconds - _collapsedEnteredSec >= 5.0)
            {
                var snapSize = IsFixedCanvasActive
                    ? new Vector2(_osWinSize.X, _osWinSize.Y)
                    : new Vector2(_winSize.X, _winSize.Y);
                _exterior.SnapToCurrentState(Sim, _scale, snapSize, _fullViewportWidthPx);
            }
        }
        else if (wasMedium != isMedium)
        {
            _exterior.ClearSteamPuffs();
        }

        // 모든 확장/외부/중간/보조 히트박스를 매 전환마다 명시적으로 초기화(H4·검토 #2 유령 클릭 차단)
        _expandedRect = _expandedContentRect = new Rect2();
        _exteriorReturnBtnRect = _exteriorTalkBtnRect = _exteriorMemoBtnRect = _devBtnRect = _mediumRect = new Rect2();

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsedSize.X, collapsedSize.Y);
        }
        else if (state == DockState.Medium)
        {
            // 검토 #2: 중간 뷰는 전용 _mediumRect를 쓰고 일반/확장/외부 HUD 히트박스를 전부 비워 유령 클릭을 원천 차단한다
            _mediumRect = new Rect2(0, 0, _winSize.X, _winSize.Y);
            _hudRect = new Rect2();
        }
        else
        {
            bool isPanelExpanded = state is DockState.Docked or DockState.Expanded && IsPanelExpandedView && !_cutscene.IsActive;
            bool isPureExterior = !_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior;
            bool showCompactHud = !isPureExterior && (!isPanelExpanded || state == DockState.Docked);

            if (showCompactHud)
            {
                var hud = HudDp * _scale;
                _hudRect = new Rect2(Px(MarginDp), Mathf.Max(Px(4), _winSize.Y - hud.Y - Px(8)), hud.X, hud.Y);
            }
            else
            {
                // H4: 컴팩트 HUD 숨김 시 _hudRect를 비워 CompactHud Control과 배치 기준을 숨긴다
                _hudRect = new Rect2();
            }

            if (isPanelExpanded)
            {
                // 통일 중앙 별도 팝업: OS 캔버스(_osWinSize) 중앙에 배치한다(Main 로컬 좌표로 _canvasOffsetY 보정).
                float osW = IsFixedCanvasActive ? _osWinSize.X : _winSize.X;
                float osH = IsFixedCanvasActive ? _osWinSize.Y : _winSize.Y;
                float marginX = Px(24);
                float marginY = Px(18);
                float panelW = Mathf.Min(osW - marginX * 2f, Px(920));
                float panelH = Mathf.Clamp(osH - marginY * 2f, Px(260), Px(540));
                float popupX = Mathf.Round((osW - panelW) * 0.5f);
                float popupOsY = Mathf.Round((osH - panelH) * 0.5f);
                float popupLocalY = IsFixedCanvasActive ? (popupOsY - _canvasOffsetY) : popupOsY;
                _expandedRect = new Rect2(popupX, popupLocalY, Mathf.Round(panelW), Mathf.Round(panelH));

                // [기록] 탭은 하위 칩 바([일지 | 도감 | 스탬프]) 높이(30dp)를 추가로 확보한다.
                bool hasSubBar = _view is ActiveView.JournalView or ActiveView.CodexView;
                float contentTopOffset = Px(42) + (hasSubBar ? Px(30) : 0f) + (HasPersistentError ? Px(24) : 0f);
                _expandedContentRect = new Rect2(
                    _expandedRect.Position.X + Px(2),
                    _expandedRect.Position.Y + contentTopOffset,
                    Mathf.Max(Px(60), _expandedRect.Size.X - Px(4)),
                    Mathf.Max(Px(60), _expandedRect.Size.Y - contentTopOffset - Px(2)));
            }

            if (!_cutscene.IsActive && _view == ActiveView.ExteriorView)
            {
                _exteriorReturnBtnRect = new Rect2(Px(12), Px(10), Px(76), Px(24));
                _exteriorTalkBtnRect = new Rect2(_exteriorReturnBtnRect.End.X + Px(6), Px(10), Px(68), Px(24));
                _exteriorMemoBtnRect = new Rect2(_exteriorTalkBtnRect.End.X + Px(6), Px(10), Px(74), Px(24));
            }

            if (_devStoryMode)
            {
                float devW = Px(64), devH = Px(22);
                if (isPanelExpanded)
                {
                    // 초기 폴백 위치(실제 렌더링 시 ExpandedShell.DevSpacerRect 실좌표로 정밀 동기화, 교차 검토 #5)
                    float devX = _expandedRect.End.X - Px(312);
                    _devBtnRect = new Rect2(devX, _expandedRect.Position.Y + Px(9), devW, devH);
                }
                else if (state == DockState.Expanded || (!_cutscene.IsActive && _view == ActiveView.ExteriorView))
                {
                    _devBtnRect = new Rect2(_winSize.X - devW - Px(14), Px(10), devW, devH);
                }
                else if (_hudRect.Size.X > 1f)
                {
                    float aboveY = _hudRect.Position.Y - devH - Px(4);
                    _devBtnRect = aboveY >= Px(2)
                        ? new Rect2(_hudRect.End.X - devW, aboveY, devW, devH)
                        : new Rect2(_hudRect.End.X + Px(8), _hudRect.Position.Y, devW, devH);
                }
            }
        }

        Vector2 cutWinSize = IsFixedCanvasActive ? new Vector2(_osWinSize.X, _osWinSize.Y) : new Vector2(_winSize.X, _winSize.Y);
        float cutOffsetY = IsFixedCanvasActive ? -_canvasOffsetY : 0f;
        _cutscene.UpdateLayout(cutWinSize, _hudRect, _scale, cutOffsetY);
        UpdateBadgeLayout();
        UpdateControlUiLayout(0f);
        ApplyOverlayStyle();
        _clickThrough = false;
        UpdateHoverAndClickThrough(0.1f, force: true);
        UpdateMenus();
        QueueRedraw();
        PerfNoteApply(oldOsWinSize, Stopwatch.GetElapsedTime(applyStart).TotalMilliseconds);
    }

    private int UnreadDialogueBadgeCount()
    {
        if (!_unreadCacheDirty)
            return _cachedUnreadDialogueCount;

        // 15.2절: 대화 알림(확인 대기 스토리 대화)·새 장면으로 이미 알리는 항목은 놓친 대사에서 빼 중복 집계를 막는다.
        int count = 0;
        var journal = Story.Journal;
        var pending = Story.PendingCutsceneIds;
        _pendingCutsceneIdScratch.Clear();
        for (int i = 0; i < pending.Count; i++)
            _pendingCutsceneIdScratch.Add(pending[i]);

        for (int i = 0; i < journal.Count; i++)
        {
            var entry = journal[i];
            if (entry.IsRead || _pendingCutsceneIdScratch.Contains(entry.SourceId)) continue;
            if (Story.PendingStoryDialogueCount > 0 && Story.IsPendingStoryDialogue(entry.EntryId)) continue;
            count++;
        }

        _cachedUnreadDialogueCount = count;
        _unreadCacheDirty = false;
        return count;
    }

    /// <summary>
    /// L-C / H4: 컴팩트 HUD 표시 중에는 HUD 우측에 3종 배지를 배치하고,
    /// 패널형 확장 뷰에서 HUD가 숨겨진 경우에는 패널 우측 하단(여유 부족 시 패널 우측 하단 안쪽 폴백)에
    /// 밤사이 정산·새 장면 배지를 배치한다(놓친 대사는 상단 일지 탭 배지로 대체).
    /// </summary>
    private void UpdateBadgeLayout()
    {
        _sceneBadgeRect = _journalBadgeRect = _dialogueBadgeRect = new Rect2();
        if (_state is DockState.Collapsed or DockState.Medium) return;

        bool hasHud = _hudRect.Size.X > 1f;
        bool isPanelExpanded = !hasHud && _expandedRect.Size.X > 1f && IsPanelExpandedView && !_cutscene.IsActive;
        bool showDialogueBadge = ShouldShowDialogueBadge;
        if (!hasHud && !isPanelExpanded)
        {
            // 외부 주행 뷰(HUD 숨김): 좌측 상단 [◀ 패널][대화][메모] 바로 아래에 대화 알림을 띄워 시선 이동을 줄인다.
            if (showDialogueBadge && !_cutscene.IsActive && _view == ActiveView.ExteriorView)
            {
                float w = Mathf.Min(Px(150), _winSize.X - Px(24));
                float badgeY = Px(40);
                if (_bubblePanel is { Visible: true })
                {
                    float belowBubble = _bubblePanel.BubbleRect.End.Y + Px(6);
                    if (belowBubble + Px(28) <= _winSize.Y - Px(8))
                        badgeY = MathF.Max(badgeY, belowBubble);
                }
                _dialogueBadgeRect = new Rect2(Px(12), badgeY, w, Px(28));
            }
            return;
        }

        Rect2 anchor = hasHud ? _hudRect : _expandedRect;
        float rightStartX = anchor.End.X + Px(8);
        // 720p 등 좁은 화면에서 일반 뷰 말풍선(우측 하단 도킹)이 배지를 덮지 않도록 배지 우측 한계를 말풍선 왼쪽으로 제한한다(교차 검토 3-4).
        float maxRightX = _winSize.X - Px(8);
        if (hasHud && _bubblePanel is { Visible: true })
        {
            float bubbleLeft = _bubblePanel.BubbleRect.Position.X;
            if (bubbleLeft > rightStartX + Px(72))
                maxRightX = Mathf.Min(maxRightX, bubbleLeft - Px(6));
        }
        float bh = Px(28);
        float rowGap = Px(4);
        float colGap = Px(6);

        float bx = rightStartX;
        float by = anchor.End.Y - bh;
        float innerFallbackY = anchor.End.Y - bh - Px(8);

        Rect2 PlaceBadge(float preferredW)
        {
            float availRowW = maxRightX - rightStartX;
            if (availRowW >= Px(72))
            {
                float w = Mathf.Min(preferredW, availRowW);
                if (bx + w > maxRightX)
                {
                    float nextY = by - bh - rowGap;
                    if (nextY >= Px(4))
                    {
                        by = nextY;
                        bx = rightStartX;
                    }
                    else
                    {
                        w = Mathf.Max(Px(60), maxRightX - bx);
                    }
                }
                if (bx + Px(48) <= maxRightX)
                {
                    var rect = new Rect2(bx, by, Mathf.Min(w, maxRightX - bx), bh);
                    bx = rect.End.X + colGap;
                    return rect;
                }
            }

            if (isPanelExpanded)
            {
                // H4: 패널 우측 여유가 부족하면 패널 우측 하단 안쪽 플로팅 배지로 폴백
                float w = Mathf.Min(preferredW, _expandedRect.Size.X - Px(24));
                var rect = new Rect2(_expandedRect.End.X - w - Px(10), Mathf.Max(_expandedContentRect.Position.Y + Px(4), innerFallbackY), w, bh);
                innerFallbackY -= bh + rowGap;
                return rect;
            }

            // 극단적으로 좁은 창 폴백: HUD 좌측 상단 위로 배치
            float fallbackY = Mathf.Max(Px(4), _hudRect.Position.Y - bh - rowGap);
            float fallbackW = Mathf.Min(preferredW, _winSize.X - Px(16));
            return new Rect2(Px(MarginDp), fallbackY, fallbackW, bh);
        }

        // 15.2절: 열차를 세워 두는 대화 알림을 가장 먼저 배치한다
        if (showDialogueBadge)
            _dialogueBadgeRect = PlaceBadge(Px(150));

        if (PendingNotificationCutsceneCount() > 0)
            _sceneBadgeRect = PlaceBadge(Px(108));

        if (hasHud && UnreadDialogueBadgeCount() > 0)
            _journalBadgeRect = PlaceBadge(Px(112));
    }

    /// <summary>
    /// [▶ 새 장면] 배지가 열 알림 컷신. 지금 재생 중인 장면은 큐에 남아 있어도 빼서,
    /// 재생 중 배지를 눌러 같은 장면이 1줄부터 다시 시작되지 않게 한다(교차 검토 H2).
    /// </summary>
    private NarrativePresentation? NextNotificationCutscene()
    {
        foreach (var item in Story.PendingCutscenes)
        {
            if (item.DisplayMode == CutsceneDisplayMode.Notification && !IsPlayingCutscene(item))
                return item;
        }
        return null;
    }

    private int PendingNotificationCutsceneCount()
    {
        int count = 0;
        foreach (var item in Story.PendingCutscenes)
        {
            if (item.DisplayMode == CutsceneDisplayMode.Notification && !IsPlayingCutscene(item))
                count++;
        }
        return count;
    }

    private bool IsPlayingCutscene(NarrativePresentation item) =>
        _cutscene.Current is { } cur
        && (string.Equals(cur.EntryId, item.EntryId, StringComparison.Ordinal)
            || string.Equals(cur.SourceId, item.SourceId, StringComparison.Ordinal));

    /// <summary>확인 대기 스토리 대화가 있고 말풍선을 아직 열지 않았으면 대화 알림을 띄운다.</summary>
    private bool ShouldShowDialogueBadge => Story.PendingStoryDialogueCount > 0 && !_bubble.IsOpen;

    /// <summary>대기 중인 스토리 대화 말풍선을 연다(대화 알림 클릭). 비강제 컷신이 열려 있으면 먼저 닫는다.</summary>
    private void OpenStoryDialogue()
    {
        DismissNonForcedCutsceneIfOpen();
        if (_bubble.Open(Story))
            _bubble.Update(0f, _session, canDisplay: _state is not (DockState.Collapsed or DockState.Medium) && !_cutscene.IsActive);
        UpdateBadgeLayout();
        UpdateHoverAndClickThrough(0.1f, force: true);
        QueueRedraw();
    }

    private void DismissNonForcedCutsceneIfOpen()
    {
        if (_cutscene.IsActive && !_cutscene.IsForcedActive)
        {
            _cutscene.CloseWithoutComplete();
            _preCutsceneState = null;
        }
    }

    private void SwitchToNormalBar()
    {
        DismissNonForcedCutsceneIfOpen();
        _panelOpenedFromExterior = false;
        _view = ActiveView.NormalBar;
        _hideHudInExterior = false;
        ApplyState(DockState.Docked);
    }

    private void SwitchToExteriorView(bool expanded, bool hideHud = true)
    {
        DismissNonForcedCutsceneIfOpen();
        _panelOpenedFromExterior = false;
        if (IsPanelExpandedView)
            _lastPanelView = _view;
        if (expanded)
        {
            _lastExpandedTarget = ExpandedViewTarget.Exterior;
            _lastExteriorHideHud = hideHud;
        }
        _view = ActiveView.ExteriorView;
        _hideHudInExterior = hideHud;
        ApplyState(expanded ? DockState.Expanded : DockState.Docked);
    }

    private void SwitchToPanelView(ActiveView panelView)
    {
        DismissNonForcedCutsceneIfOpen();
        if (_view == ActiveView.ExteriorView && _state == DockState.Expanded)
            _panelOpenedFromExterior = true;
        else if (!IsPanelExpandedView)
            _panelOpenedFromExterior = false;
        _view = panelView;
        _lastPanelView = panelView;
        _lastExpandedTarget = ExpandedViewTarget.Panel;
        _hideHudInExterior = false;
        // 일반 뷰에서 패널을 열면 배경 뷰 높이(Docked)를 그대로 유지한 채 중앙 별도 팝업만 띄운다.
        ApplyState(_panelOpenedFromExterior ? DockState.Expanded : DockState.Docked);
    }

    private void OnExpandedPanelCloseLeft()
    {
        if (_panelOpenedFromExterior)
            SwitchToExteriorView(expanded: true, hideHud: _lastExteriorHideHud);
        else
            SwitchToNormalBar();
    }

    /// <summary>휠클릭 4단계 순환(일반 → 확대 → 최소화 → 중간 → 일반, docs/V1_V2_TECH.md 2.2·3.5절).</summary>
    private void CycleViewByMiddleClick()
    {
        var current = _state switch
        {
            DockState.Docked => ViewCycleStage.Normal,
            DockState.Expanded => ViewCycleStage.Expanded,
            DockState.Collapsed => ViewCycleStage.Collapsed,
            DockState.Medium => ViewCycleStage.Medium,
            _ => ViewCycleStage.Normal,
        };
        var decision = ViewCycle.ResolveMiddleClick(
            current,
            _lastExpandedTarget,
            isDraggingCompact: _miniTabDragging,
            isCompactPressed: _miniTabPressed,
            isCutsceneActive: _cutscene.IsActive);

        if (decision.Ignore) return;
        if (decision.CancelPendingPress)
            _miniTabPressed = false;

        switch (decision.TargetStage)
        {
            case ViewCycleStage.Expanded:
                // 오너 피드백(2026-11-29): 휠클릭 순환(일반 → 확대)은 직전 패널 열림 여부를 유지하지 않고 항상 확대 외부 주행 뷰를 연다.
                SwitchToExteriorView(expanded: true, hideHud: _lastExteriorHideHud);
                break;
            case ViewCycleStage.Collapsed:
                CollapseToMiniTab();
                break;
            case ViewCycleStage.Medium:
                SwitchToMediumView();
                break;
            case ViewCycleStage.Normal:
                SwitchToNormalBar();
                SyncForcedCutscene();
                break;
        }
    }

    private void SwitchToInteriorView() => SwitchToPanelView(ActiveView.InteriorView);
    private void SwitchToJournalView() => SwitchToPanelView(ActiveView.JournalView);
    private void SwitchToCrewView() => SwitchToPanelView(ActiveView.CrewView);
    private void SwitchToResourceView() => SwitchToPanelView(ActiveView.ResourceView);
    private void SwitchToCodexView() => SwitchToPanelView(ActiveView.CodexView);

    private void SwitchToLastPanelView()
    {
        ActiveView target = _lastPanelView is ActiveView.InteriorView or ActiveView.JournalView
            or ActiveView.CrewView or ActiveView.ResourceView or ActiveView.CodexView
            ? _lastPanelView
            : ActiveView.InteriorView;
        SwitchToPanelView(target);
    }

    private int Px(float dp) => Mathf.RoundToInt(dp * _scale);

    /// <summary>글자 크기(기준 dp + 피드백 2차 +2pt)를 픽셀로 바꾼다.</summary>
    private int Fs(float baseDp) => UiStyle.FontPx(baseDp, _scale);

    /// <summary>사각형 안에서 글자를 세로 가운데에 두는 기준선 Y(글자 크기와 무관하게 잘림 방지).</summary>
    private static float CenteredBaseline(Rect2 r, int fontSize) => r.Position.Y + (r.Size.Y + fontSize * 0.72f) * 0.5f;

    private static Rect2I BottomStrip(Rect2I usable, int height) =>
        new(usable.Position.X, usable.End.Y - height, usable.Size.X, height);

    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

    /// <summary>
    /// 창 상태 × 뷰 모드 × 클릭 투과 규칙(PHASE3B2_TECH 3.3·3.5·12.2절, 2026-11-26 반투명 제거). 창은 늘 불투명이다.
    /// - 최소화 뷰(Collapsed): 64×64 미니 탭 위만 클릭 수신(드래그 중에는 계속 수신).
    /// - 일반 뷰(NormalBar)·외부 주행 뷰(ExteriorView)·확장 5탭·컷신 재생 중: 창 전체 클릭 수신(외부 뷰는 커서 진입 시 좌상단 [◀ 패널] 페이드인).
    ///   패널·컷신 카드 바깥 여백도 불투명한 풍경이 그려지므로 투과하지 않는다(2026-11-27 오너 버그 보고, 반투명 시절 규칙의 잔재).
    /// </summary>
    private void UpdateHoverAndClickThrough(float dt, bool force = false)
    {
        Vector2 osLocal = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        Vector2 local = osLocal - new Vector2(0, _canvasOffsetY);
        var logicalWindowRect = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        bool cursorInWindow = logicalWindowRect.HasPoint(local);
        bool cursorInOsWindow = new Rect2(Vector2.Zero, new Vector2(_osWinSize.X, _osWinSize.Y)).HasPoint(osLocal);
        bool cursorInActiveArea = cursorInWindow || (HasAnyModalPopup && cursorInOsWindow);
        bool overHudRect = _hudRect.Size.X > 1f && _hudRect.HasPoint(local);

        _collapsedHovered = _state == DockState.Collapsed && overHudRect;
        _mediumHovered = _state == DockState.Medium && _mediumRect.Size.X > 1f && _mediumRect.HasPoint(local);

        float returnTarget = (!_cutscene.IsActive && _state is not (DockState.Collapsed or DockState.Medium) && _view == ActiveView.ExteriorView && cursorInWindow)
            ? 1.0f : 0.0f;
        float returnBlend = force ? 1f : (1f - Mathf.Exp(-dt * 14f));
        _exteriorReturnAlpha = Mathf.Lerp(_exteriorReturnAlpha, returnTarget, returnBlend);
        if (Mathf.Abs(_exteriorReturnAlpha - returnTarget) < 0.01f)
            _exteriorReturnAlpha = returnTarget;

        bool clickThrough;

        if (_state == DockState.Collapsed)
        {
            clickThrough = !overHudRect && !_miniTabPressed;
        }
        else if (HasAnyModalPopup)
        {
            // 통일 별도 팝업(객실 내부 UI · 컷신 · 자원/열차 4탭 허브)이 열린 동안에는 바깥 클릭 닫기 수신을 위해 전체 OS 캔버스를 활성화한다.
            clickThrough = false;
        }
        else if (IsFixedCanvasActive)
        {
            bool isDragging = _interior.IsDragging || (_soundPanel?.IsDragging ?? false);
            clickThrough = FixedCanvasPolicy.ShouldPassClickThrough(
                isFixedCanvasActive: true,
                isDragging: isDragging,
                osMouseX: osLocal.X,
                osMouseY: osLocal.Y,
                osWidth: _osWinSize.X,
                osHeight: _osWinSize.Y,
                currentVisibleHeight: _revealAnim.CurrentHeight);
        }
        else
        {
            clickThrough = false;
        }

        bool restored = WindowStyles.SetClickThrough(NativeHandle(), clickThrough);
        if (restored && (_devDiag || _devStrokes))
            GD.Print($"style: overlay style was stripped and restored (state={_state})");
        if (_devDiag && (force || clickThrough != _clickThrough))
            GD.Print($"clickThrough -> {clickThrough} view={_view} cut={_cutscene.IsActive} osMouse={osLocal} mouseLocal={local}");
        _clickThrough = clickThrough;
        UpdateModalPopupGuard();

        // 외부 열차 칸 호버 테두리 UI 강조 갱신
        bool canHoverTrain = cursorInWindow
            && !_clickThrough
            && !IsRoomDetailOpen
            && !_cutscene.IsActive
            && _state is not (DockState.Collapsed or DockState.Medium)
            && !_interior.IsDragging
            && !(_soundPanel?.IsDragging ?? false)
            && !overHudRect
            && !(IsPanelExpandedView && _expandedRect.HasPoint(local));
        if (canHoverTrain)
        {
            float revealH = IsFixedCanvasActive ? MathF.Max(1f, _revealAnim.CurrentHeight) : _winSize.Y;
            Vector2 worldMouse = local - new Vector2(0, _winSize.Y - revealH);
            if (_exterior.HitTestCar(worldMouse) is { } hit)
                _exterior.HoveredCar = (hit.Zone, hit.VisualIndex);
            else
                _exterior.HoveredCar = null;
        }
        else
        {
            _exterior.HoveredCar = null;
        }

        UpdateHoverTooltip(dt, local, cursorInActiveArea, _clock.Elapsed.TotalSeconds);
    }

    private void UpdateHoverTooltip(float dt, Vector2 localMouse, bool cursorInWindow, double now)
    {
        if (!cursorInWindow || _clickThrough || IsRoomDetailOpen || _state is DockState.Collapsed or DockState.Medium || _cutscene.IsActive || _interior.IsDragging || (_soundPanel?.IsDragging ?? false))
        {
            _resourceTab?.ClearHoverHighlight();
            _tooltip.Hide();
            return;
        }

        // 컴팩트 HUD의 [머무르기] 버튼 호버 안내(PHASE3E_TECH 3.5절: 스토리 대화는 정차를 늘리지 않는다)
        Rect2 compactStayRect = _compactHud?.StayButtonRect ?? new Rect2();
        bool overStayBtn = compactStayRect.Size.X > 1f && compactStayRect.HasPoint(localMouse);
        if (overStayBtn)
        {
            string live = Sim.MotionState == TrainMotionState.StayingAtStation
                ? "현재 상태: 역에 머무르는 중 · 클릭하면 즉시 출발"
                : (Sim.StayOnNextStation ? "현재 상태: 다음 역 머무름 예약됨" : "현재 상태: 역에서 기본 정차 후 자동 출발");
            var stayContent = new TooltipContent(
                "btn_stay_station",
                "역 머무르기",
                "운행 제어",
                "정류장에 머물며 연료 구매·풍경 감상. 정차 중이면 그 역에 계속 머물고, 달리는 중이면 다음 역 머무름을 예약합니다.",
                "스토리 대화는 열차를 세우지 않습니다. 대화 알림은 언제든 눌러 읽을 수 있고, 사연은 읽어야 다음 단계로 이어집니다.",
                live);
            _tooltip.Update(dt, localMouse, hasTarget: true, stayContent);
            return;
        }

        if (IsPanelExpandedView && _expandedRect.HasPoint(localMouse))
        {
            TooltipContent content = default;
            bool found = _view switch
            {
                ActiveView.InteriorView => !(IsTunerCardVisible && (_tunerCard?.CardRect.HasPoint(localMouse) ?? false))
                    && ((_interiorPanel is not null && _interiorPanel.TryGetHoverTooltip(localMouse, _interior, Sim, _buffs, _glossary, now, out content))
                        || _interior.TryGetHoverTooltip(localMouse, Sim, _buffs, _glossary, now, out content)),
                ActiveView.ResourceView => _resourceTab is not null
                    && _resourceTab.TryGetHoverTooltip(localMouse, _session, _buffs, _glossary, now, out content),
                _ => false,
            };
            _tooltip.Update(dt, localMouse, found, content);
            return;
        }

        _tooltip.Hide();
    }
}
