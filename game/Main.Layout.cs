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

public partial class Main
{
 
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
             int minDockedH = Mathf.CeilToInt((HudDp.Y + 16f) * _scale);
        int dockedH = Mathf.Min(usable.Size.Y, Mathf.Max((int)(screenSize.Y * DockedHeightRatio), minDockedH));
        _dockedHeightPx = dockedH;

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

             _expandedRect = _expandedContentRect = new Rect2();
        _exteriorReturnBtnRect = _exteriorTalkBtnRect = _exteriorMemoBtnRect = _devBtnRect = _mediumRect = new Rect2();

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsedSize.X, collapsedSize.Y);
        }
        else if (state == DockState.Medium)
        {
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
                             _hudRect = new Rect2();
            }

            if (isPanelExpanded)
            {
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

         private void UpdateBadgeLayout()
    {
        _sceneBadgeRect = _journalBadgeRect = _dialogueBadgeRect = new Rect2();
        if (_state is DockState.Collapsed or DockState.Medium) return;

        bool hasHud = _hudRect.Size.X > 1f;
        bool isPanelExpanded = !hasHud && _expandedRect.Size.X > 1f && IsPanelExpandedView && !_cutscene.IsActive;
        bool showDialogueBadge = ShouldShowDialogueBadge;
        if (!hasHud && !isPanelExpanded)
        {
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
                             float w = Mathf.Min(preferredW, _expandedRect.Size.X - Px(24));
                var rect = new Rect2(_expandedRect.End.X - w - Px(10), Mathf.Max(_expandedContentRect.Position.Y + Px(4), innerFallbackY), w, bh);
                innerFallbackY -= bh + rowGap;
                return rect;
            }

                     float fallbackY = Mathf.Max(Px(4), _hudRect.Position.Y - bh - rowGap);
            float fallbackW = Mathf.Min(preferredW, _winSize.X - Px(16));
            return new Rect2(Px(MarginDp), fallbackY, fallbackW, bh);
        }

             if (showDialogueBadge)
            _dialogueBadgeRect = PlaceBadge(Px(150));

        if (PendingNotificationCutsceneCount() > 0)
            _sceneBadgeRect = PlaceBadge(Px(108));

        if (hasHud && UnreadDialogueBadgeCount() > 0)
            _journalBadgeRect = PlaceBadge(Px(112));
    }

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

     private bool ShouldShowDialogueBadge => Story.PendingStoryDialogueCount > 0 && !_bubble.IsOpen;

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
             ApplyState(_panelOpenedFromExterior ? DockState.Expanded : DockState.Docked);
    }

    private void OnExpandedPanelCloseLeft()
    {
        if (_panelOpenedFromExterior)
            SwitchToExteriorView(expanded: true, hideHud: _lastExteriorHideHud);
        else
            SwitchToNormalBar();
    }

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

     private int Fs(float baseDp) => UiStyle.FontPx(baseDp, _scale);

     private static float CenteredBaseline(Rect2 r, int fontSize) => r.Position.Y + (r.Size.Y + fontSize * 0.72f) * 0.5f;

    private static Rect2I BottomStrip(Rect2I usable, int height) =>
        new(usable.Position.X, usable.End.Y - height, usable.Size.X, height);

    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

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
