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
        bool wasCollapsed = _state == DockState.Collapsed;
        _state = state;
        _tooltip.Hide();
        int screen = DisplayServer.GetPrimaryScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        _scale = DisplayServer.ScreenGetDpi(screen) / 96f;
        if (Taskbar.IsAutoHide())
            usable = new Rect2I(usable.Position, usable.Size.X, usable.Size.Y - AutoHideGap);

        int collapsed = Px(CollapsedDp);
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

        Rect2I win = state switch
        {
            DockState.Collapsed => ResolveMiniTabRect(collapsed, usable, _session.UiSettings.CollapsedTabX, _session.UiSettings.CollapsedTabY),
            DockState.Expanded => BottomStrip(usable, expandedH),
            _ => BottomStrip(usable, dockedH),
        };
        _winSize = win.Size;
        ApplyWindowRect(win);

        // 10.3절: 접힘 중 지난 도착은 감속 연출 없이 즉시 스냅하고 대기 말풍선을 바로 표시한다
        if (wasCollapsed && state != DockState.Collapsed)
            _exterior.SnapToCurrentState(Sim, _scale, new Vector2(_winSize.X, _winSize.Y));

        // 모든 확장/외부/보조 히트박스를 매 전환마다 명시적으로 초기화(H4 유령 클릭·M1 탭 잔류 차단)
        _expandedRect = _expandedContentRect = _expandedCloseRect = new Rect2();
        _panelStayBtnRect = _panelExteriorBtnRect = _exteriorReturnBtnRect = new Rect2();
        _tabInteriorRect = _tabJournalRect = _tabCrewRect = _tabResourceRect = _tabCodexRect = new Rect2();
        _devBtnRect = new Rect2();

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsed, collapsed);
            _handleRect = _hudRect;
            _stayBtnRect = _exteriorBtnRect = new Rect2();
        }
        else
        {
            bool isPanelExpanded = state == DockState.Expanded && IsPanelExpandedView && !_cutscene.IsActive;
            bool isPureExterior = !_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior;
            bool showCompactHud = !isPanelExpanded && !isPureExterior;

            if (showCompactHud)
            {
                var hud = HudDp * _scale;
                _hudRect = new Rect2(Px(MarginDp), Mathf.Max(Px(4), win.Size.Y - hud.Y - Px(8)), hud.X, hud.Y);
                float handle = Px(HandleDp);
                _handleRect = new Rect2(_hudRect.End.X - handle - Px(6), _hudRect.Position.Y + Px(6), handle, handle);

                float btnW = Px(62), btnH = Px(23);
                _stayBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _handleRect.End.Y + Px(5), btnW, btnH);
                _exteriorBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _stayBtnRect.End.Y + Px(5), btnW, btnH);
            }
            else
            {
                // H4: 컴팩트 HUD 숨김 시 모든 HUD 버튼 히트박스를 비워 유령 클릭 0건 보장
                _hudRect = _handleRect = _stayBtnRect = _exteriorBtnRect = new Rect2();
            }

            if (isPanelExpanded)
            {
                float panelW = Mathf.Min(win.Size.X - Px(MarginDp) * 2, Px(920));
                float topPad = Px(10);
                float bottomPad = Px(8);
                float panelH = Mathf.Max(Px(120), win.Size.Y - topPad - bottomPad);
                _expandedRect = new Rect2(Px(MarginDp), topPad, panelW, panelH);

                // M-2: 지속 오류(_storyLoadError/_listenerError)가 있으면 탭 바 아래 20dp 전용 스트립을 할당해 본문(푸터·도감 2행) 가림 0px 보장
                float contentTopOffset = HasPersistentError ? Px(66) : Px(46);
                _expandedContentRect = new Rect2(
                    _expandedRect.Position.X,
                    _expandedRect.Position.Y + contentTopOffset,
                    _expandedRect.Size.X,
                    Mathf.Max(Px(60), _expandedRect.Size.Y - contentTopOffset));

                float hdrY = _expandedRect.Position.Y + Px(7);
                float hdrH = Px(26);
                float closeW = Px(HandleDp);
                float extW = Px(70);
                float stayW = Px(82);
                float btnGap = Px(5);

                _expandedCloseRect = new Rect2(_expandedRect.End.X - closeW - Px(8), hdrY, closeW, hdrH);
                _panelExteriorBtnRect = new Rect2(_expandedCloseRect.Position.X - extW - btnGap, hdrY, extW, hdrH);
                _panelStayBtnRect = new Rect2(_panelExteriorBtnRect.Position.X - stayW - btnGap, hdrY, stayW, hdrH);

                // L-7: 개발 모드 [DEV] 버튼 폭을 헤더에서 먼저 확보해 본문 우측 상단(도감 [다음 ▶])과의 겹침 제거
                float devReserve = _devStoryMode ? Px(64) + Px(10) : 0f;
                float tabStartX = _expandedRect.Position.X + Px(12);
                float tabGap = Px(5);
                float availTabsW = Mathf.Max(Px(160), _panelStayBtnRect.Position.X - devReserve - tabStartX - Px(8));
                float tabW = Mathf.Clamp((availTabsW - tabGap * 4f) / 5f, Px(30), Px(80));

                _tabInteriorRect = new Rect2(tabStartX, hdrY, tabW, hdrH);
                _tabJournalRect = new Rect2(_tabInteriorRect.End.X + tabGap, hdrY, tabW, hdrH);
                _tabCrewRect = new Rect2(_tabJournalRect.End.X + tabGap, hdrY, tabW, hdrH);
                _tabResourceRect = new Rect2(_tabCrewRect.End.X + tabGap, hdrY, tabW, hdrH);
                _tabCodexRect = new Rect2(_tabResourceRect.End.X + tabGap, hdrY, tabW, hdrH);
            }

            if (!_cutscene.IsActive && _view == ActiveView.ExteriorView)
            {
                _exteriorReturnBtnRect = new Rect2(_winSize.X - Px(88), Px(10), Px(76), Px(24));
            }

            if (_devStoryMode)
            {
                float devW = Px(64), devH = Px(22);
                if (isPanelExpanded)
                {
                    float devX = Mathf.Max(_tabCodexRect.End.X + Px(4), _panelStayBtnRect.Position.X - devW - Px(6));
                    _devBtnRect = new Rect2(devX, _expandedRect.Position.Y + Px(9), devW, devH);
                }
                else if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && _exteriorReturnBtnRect.Size.X > 1f)
                {
                    _devBtnRect = new Rect2(_exteriorReturnBtnRect.Position.X - devW - Px(6), Px(11), devW, devH);
                }
                else if (state == DockState.Expanded)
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

        _cutscene.UpdateLayout(new Vector2(_winSize.X, _winSize.Y), _hudRect, _scale);
        UpdateBadgeLayout();
        ApplyOverlayStyle();
        _clickThrough = false;
        UpdateHoverAndClickThrough(0.1f, force: true);
        UpdateMenus();
        QueueRedraw();
        PerfNoteApply(oldWinSize, Stopwatch.GetElapsedTime(applyStart).TotalMilliseconds);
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
        _sceneBadgeRect = _journalBadgeRect = _offlineBadgeRect = _dialogueBadgeRect = new Rect2();
        if (_state == DockState.Collapsed) return;

        bool hasHud = _hudRect.Size.X > 1f;
        bool isPanelExpanded = !hasHud && _expandedRect.Size.X > 1f && IsPanelExpandedView && !_cutscene.IsActive;
        bool showDialogueBadge = ShouldShowDialogueBadge;
        if (!hasHud && !isPanelExpanded)
        {
            // 외부 주행 뷰(HUD 숨김): 우측 하단 조작 힌트 위에 대화 알림만 띄운다
            if (showDialogueBadge && !_cutscene.IsActive && _view == ActiveView.ExteriorView)
            {
                float w = Mathf.Min(Px(150), _winSize.X - Px(24));
                _dialogueBadgeRect = new Rect2(_winSize.X - w - Px(12), Mathf.Max(Px(40), _winSize.Y - Px(28) - Px(30)), w, Px(28));
            }
            return;
        }

        Rect2 anchor = hasHud ? _hudRect : _expandedRect;
        float rightStartX = anchor.End.X + Px(8);
        float maxRightX = _winSize.X - Px(8);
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

        // 다른 UI 수령 경로가 없는 밤사이 정산 배지를 최우선 배치
        if (Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds)
            _offlineBadgeRect = PlaceBadge(Px(108));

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

    private bool IsOverNotificationBadge(Vector2 local) =>
        (_dialogueBadgeRect.Size.X > 1f && _dialogueBadgeRect.HasPoint(local))
        || (_bubble.IsVisible && _bubble.HitRect.HasPoint(local))
        || (_sceneBadgeRect.Size.X > 1f && _sceneBadgeRect.HasPoint(local))
        || (_journalBadgeRect.Size.X > 1f && _journalBadgeRect.HasPoint(local))
        || (_offlineBadgeRect.Size.X > 1f && _offlineBadgeRect.HasPoint(local));

    /// <summary>대기 중인 스토리 대화 말풍선을 연다(대화 알림 클릭). 비강제 컷신이 열려 있으면 먼저 닫는다.</summary>
    private void OpenStoryDialogue()
    {
        DismissNonForcedCutsceneIfOpen();
        if (_bubble.Open(Story))
            _bubble.Update(0f, Story, canDisplay: _state != DockState.Collapsed && !_cutscene.IsActive);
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
        _view = ActiveView.NormalBar;
        _hideHudInExterior = false;
        ApplyState(DockState.Docked);
    }

    private void SwitchToExteriorView(bool expanded, bool hideHud = true)
    {
        DismissNonForcedCutsceneIfOpen();
        if (IsPanelExpandedView)
            _lastPanelView = _view;
        _view = ActiveView.ExteriorView;
        _hideHudInExterior = hideHud;
        ApplyState(expanded ? DockState.Expanded : DockState.Docked);
    }

    private void SwitchToPanelView(ActiveView panelView)
    {
        DismissNonForcedCutsceneIfOpen();
        _view = panelView;
        _lastPanelView = panelView;
        _hideHudInExterior = false;
        ApplyState(DockState.Expanded);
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
    /// - 컷신 재생 중: 컷신 카드·HUD·배지·[DEV] 영역만 클릭 수신하고 바깥은 투과.
    /// - 일반 뷰(NormalBar)·외부 주행 뷰(ExteriorView): 창 전체 클릭 수신(외부 뷰는 커서 진입 시 우상단 [◀ 패널] 페이드인).
    /// - 확장 5탭(40~60% 공용): 패널·배지·[DEV] 영역만 클릭 수신하고 바깥 여백은 투과(HUD 숨김).
    /// </summary>
    private void UpdateHoverAndClickThrough(float dt, bool force = false)
    {
        Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        var windowRect = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        bool cursorInWindow = windowRect.HasPoint(local);
        bool overHudRect = _hudRect.Size.X > 1f && _hudRect.HasPoint(local);
        bool overBadge = IsOverNotificationBadge(local);
        bool overDevBtn = _devStoryMode && _devBtnRect.Size.X > 1f && _devBtnRect.HasPoint(local);

        _collapsedHovered = _state == DockState.Collapsed && overHudRect;

        float returnTarget = (!_cutscene.IsActive && _state != DockState.Collapsed && _view == ActiveView.ExteriorView && cursorInWindow)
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
        else if (_cutscene.IsActive)
        {
            clickThrough = !(_cutscene.PanelRect.HasPoint(local) || _cutscene.IsOverStage(local) || overHudRect || overBadge || overDevBtn);
        }
        else if (IsPanelExpandedView && _state == DockState.Expanded)
        {
            clickThrough = !_interior.IsDragging && !(overHudRect || _expandedRect.HasPoint(local) || overBadge || overDevBtn);
        }
        else
        {
            clickThrough = false;
        }

        bool restored = WindowStyles.SetClickThrough(NativeHandle(), clickThrough);
        if (restored && (_devDiag || _devStrokes))
            GD.Print($"style: overlay style was stripped and restored (state={_state})");
        if (_devDiag && (force || clickThrough != _clickThrough))
            GD.Print($"clickThrough -> {clickThrough} view={_view} cut={_cutscene.IsActive} mouseLocal={local}");
        _clickThrough = clickThrough;

        UpdateHoverTooltip(dt, local, cursorInWindow, _clock.Elapsed.TotalSeconds);
    }

    private void UpdateHoverTooltip(float dt, Vector2 localMouse, bool cursorInWindow, double now)
    {
        if (!cursorInWindow || _clickThrough || _state == DockState.Collapsed || _cutscene.IsActive || _interior.IsDragging)
        {
            _tooltip.Hide();
            return;
        }

        // 11.3절: 헤더/컴팩트 HUD의 [머무르기] 버튼 호버 시 이벤트 대화 자동 정차 안내
        bool overStayBtn = (_state == DockState.Expanded && IsPanelExpandedView && _panelStayBtnRect.Size.X > 1f && _panelStayBtnRect.HasPoint(localMouse))
            || (_hudRect.Size.X > 1f && _stayBtnRect.Size.X > 1f && _stayBtnRect.HasPoint(localMouse));
        if (overStayBtn)
        {
            string live = Sim.IsEventHoldActive
                ? (Sim.StayOnNextStation ? "현재 상태: 대화 확인 대기 중 · 확인 후 역 머무름 예약됨" : "현재 상태: 대화 확인 대기 중 · 대화를 끝까지 확인하면 자동 출발")
                : (Sim.MotionState == TrainMotionState.StayingAtStation ? "현재 상태: 역에 머무르는 중 · 클릭하면 즉시 출발" : (Sim.StayOnNextStation ? "현재 상태: 다음 역 머무름 예약됨" : "현재 상태: 역에서 기본 정차 후 자동 출발"));
            var stayContent = new TooltipContent(
                "btn_stay_station",
                "역 머무르기",
                "운행 제어",
                "스토리 대화가 도착하면 대화 알림을 눌러 끝까지 확인할 때까지 역에 머무릅니다. 클릭하면 확인 후에도 계속 머무를지 예약할 수 있습니다.",
                "우클릭 메뉴의 '즉시 출발'로 대화 중에도 바로 출발할 수 있습니다.",
                live);
            _tooltip.Update(dt, localMouse, hasTarget: true, stayContent);
            return;
        }

        if (_state == DockState.Expanded && IsPanelExpandedView && _expandedRect.HasPoint(localMouse))
        {
            TooltipContent content = default;
            bool found = _view switch
            {
                ActiveView.InteriorView => !(IsTunerCardVisible && _tuner.CardRect.HasPoint(localMouse))
                    && _interior.TryGetHoverTooltip(localMouse, Sim, _buffs, _glossary, now, out content),
                ActiveView.ResourceView => _resourceView.TryGetHoverTooltip(localMouse, _session, _buffs, _glossary, now, out content),
                _ => false,
            };
            _tooltip.Update(dt, localMouse, found, content);
            return;
        }

        _tooltip.Hide();
    }
}
