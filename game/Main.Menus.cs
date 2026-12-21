using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Audio;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 트레이·외부 뷰 우클릭 메뉴·디버그 메뉴, 입력 기록.
/// </summary>
public partial class Main
{
    private sealed record AudioSubmenuGroup(PopupMenu Root, PopupMenu Asmr, PopupMenu Bgm, PopupMenu Sfx);

    private const int AudioChannelCurrentId = 509;
    private const int AudioChannelMuteId = 510;
    private const int AudioChannelStepBaseId = 520; // 520 + pct (0..100)

    private PopupMenu? _activePopupMenu;
    private IntPtr _popupOpenedForeground;
    private bool _popupPrevMouseDown;

    // ---- 트레이 & 외부 뷰 우클릭 메뉴 ----

    private void SetupMenus()
    {
        _audioMenuGroups.Clear();

        var uiTheme = ArtAssets.LoadUiTheme();

        // 1) 시스템 트레이 메뉴
        _trayMenu = new PopupMenu { Theme = uiTheme };
        AddChild(_trayMenu);
        var trayAudio = BuildAudioSubmenu("TrayAudio");
        _trayMenu.AddChild(trayAudio.Root);
        _traySettingsMenu = new PopupMenu { Name = "TraySettings", Theme = uiTheme };
        _trayHeightMenu = BuildHeightSubmenu("TrayExpandedHeight");
        _traySettingsMenu.AddChild(_trayHeightMenu);
        _traySettingsMenu.AddSubmenuNodeItem("확장 창 높이", _trayHeightMenu, (int)TrayMenuId.HeightSubmenu);
        _traySettingsMenu.AddCheckItem("항상 위", (int)TrayMenuId.AlwaysOnTop);
        _traySettingsMenu.AddCheckItem("Windows 시작 시 자동 실행", (int)TrayMenuId.Autostart);
        _traySettingsMenu.AddCheckItem("입력 기록 (개발용)", (int)TrayMenuId.InputLog);
        _traySettingsMenu.IdPressed += OnTrayMenu;
        _trayMenu.AddChild(_traySettingsMenu);

        _trayMenu.AddRadioCheckItem("일반 뷰", (int)TrayMenuId.ViewNormal);
        _trayMenu.AddRadioCheckItem("확대 뷰", (int)TrayMenuId.ViewExpanded);
        _trayMenu.AddRadioCheckItem("중간 뷰", (int)TrayMenuId.ViewMedium);
        _trayMenu.AddRadioCheckItem("최소화", (int)TrayMenuId.ViewCollapsed);
        _trayMenu.AddSeparator();
        _trayMenu.AddSubmenuNodeItem("소리", trayAudio.Root, (int)TrayMenuId.AudioSubmenu);
        _trayMenu.AddSubmenuNodeItem("설정", _traySettingsMenu, (int)TrayMenuId.SettingsSubmenu);
        _trayMenu.AddSeparator();
        _trayMenu.AddItem("종료", (int)TrayMenuId.Quit);
        _trayMenu.IdPressed += OnTrayMenu;

        _tray = new StatusIndicator { Tooltip = "DesktopRail", Icon = MakeTrayIcon() };
        AddChild(_tray);
        _tray.Menu = _tray.GetPathTo(_trayMenu);

        // 2) 최소화·중간 뷰 우클릭 메뉴 (일반/확대 뷰와 동일한 4그룹 구조)
        _miniMenu = new PopupMenu { Name = "MiniTabMenu", Theme = uiTheme };
        AddChild(_miniMenu);
        _miniFocusMenu = BuildFocusSubmenu("MiniFocusMenu");
        _miniMenu.AddChild(_miniFocusMenu);
        var miniAudio = BuildAudioSubmenu("MiniAudio");
        _miniMenu.AddChild(miniAudio.Root);
        _miniHeightMenu = BuildHeightSubmenu("MiniExpandedHeight");
        _miniSettingsMenu = BuildSettingsSubmenu("MiniSettings", _miniHeightMenu,
            (int)MiniMenuId.HeightSubmenu, (int)MiniMenuId.AlwaysOnTop, (int)MiniMenuId.ToggleHud,
            (int)MiniMenuId.ToggleRealTimeSky, (int)MiniMenuId.ToggleAutonomousChatter, OnMiniMenu);
        _miniMenu.AddChild(_miniSettingsMenu);

        _miniMenu.AddRadioCheckItem("일반 뷰", (int)MiniMenuId.ViewNormal);
        _miniMenu.AddRadioCheckItem("확대 뷰", (int)MiniMenuId.ViewExpanded);
        _miniMenu.AddRadioCheckItem("중간 뷰", (int)MiniMenuId.ViewMedium);
        _miniMenu.AddRadioCheckItem("최소화", (int)MiniMenuId.ViewCollapsed);
        _miniMenu.AddSeparator();
        _miniMenu.AddSubmenuNodeItem("집중 주행", _miniFocusMenu, (int)MiniMenuId.FocusSubmenu);
        _miniMenu.AddSubmenuNodeItem("소리", miniAudio.Root, (int)MiniMenuId.AudioSubmenu);
        _miniMenu.AddSubmenuNodeItem("설정", _miniSettingsMenu, (int)MiniMenuId.SettingsSubmenu);
        _miniMenu.AddSeparator();
        if (_devStoryMode)
        {
            _miniDevMenu = BuildDevMenu("MiniDevMenu");
            _miniMenu.AddChild(_miniDevMenu);
            _miniMenu.AddSubmenuNodeItem("[DEV] 테스트 단축", _miniDevMenu, (int)MiniMenuId.DevSubmenu);
        }
        _miniMenu.AddItem("종료", (int)MiniMenuId.Quit);
        _miniMenu.IdPressed += OnMiniMenu;
        _miniMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();

        // 3) 일반·확대 뷰 우클릭 메뉴 (초심플 4그룹 구조, 뷰 전환 라디오 통일)
        _viewMenu = new PopupMenu { Theme = uiTheme };
        AddChild(_viewMenu);
        _focusMenu = BuildFocusSubmenu("ViewFocusMenu");
        _viewMenu.AddChild(_focusMenu);
        _viewHeightMenu = BuildHeightSubmenu("ViewExpandedHeight");
        _viewSettingsMenu = BuildSettingsSubmenu("ViewSettings", _viewHeightMenu,
            (int)ViewMenuId.HeightSubmenu, (int)ViewMenuId.AlwaysOnTop, (int)ViewMenuId.ToggleHud,
            (int)ViewMenuId.ToggleRealTimeSky, (int)ViewMenuId.ToggleAutonomousChatter, OnViewMenu);
        _viewMenu.AddChild(_viewSettingsMenu);

        _viewMenu.AddRadioCheckItem("일반 뷰", (int)ViewMenuId.ViewNormal);
        _viewMenu.AddRadioCheckItem("확대 뷰", (int)ViewMenuId.ViewExpanded);
        _viewMenu.AddRadioCheckItem("중간 뷰", (int)ViewMenuId.ViewMedium);
        _viewMenu.AddRadioCheckItem("최소화", (int)ViewMenuId.ViewCollapsed);
        _viewMenu.AddSeparator();
        _viewMenu.AddSubmenuNodeItem("집중 주행", _focusMenu, (int)ViewMenuId.FocusSubmenu);
        _viewMenu.AddItem("소리 설정…", (int)ViewMenuId.SoundSettings);
        _viewMenu.AddSubmenuNodeItem("설정", _viewSettingsMenu, (int)ViewMenuId.SettingsSubmenu);
        _viewMenu.AddSeparator();
        if (_devStoryMode)
        {
            _viewDevMenu = BuildDevMenu("ViewDevMenu");
            _viewMenu.AddChild(_viewDevMenu);
            _viewMenu.AddSubmenuNodeItem("[DEV] 테스트 단축", _viewDevMenu, (int)ViewMenuId.DevSubmenu);

            _devMenu = BuildDevMenu("DevMenu");
            AddChild(_devMenu);
            _devMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();
        }
        _viewMenu.AddItem("종료", (int)ViewMenuId.Quit);
        _viewMenu.IdPressed += OnViewMenu;
        _viewMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();

        // 피드백 2차: 메뉴 글자도 기존 테마 크기에서 +2pt 키운다
        var allMenus = new List<PopupMenu?>
        {
            _trayMenu, _traySettingsMenu, _trayHeightMenu,
            _miniMenu, _miniSettingsMenu, _miniHeightMenu, _miniFocusMenu, _miniDevMenu,
            _viewMenu, _viewSettingsMenu, _viewHeightMenu, _focusMenu, _viewDevMenu, _devMenu,
        };
        foreach (var ag in _audioMenuGroups)
        {
            allMenus.Add(ag.Root);
            allMenus.Add(ag.Asmr);
            allMenus.Add(ag.Bgm);
            allMenus.Add(ag.Sfx);
        }
        foreach (var menu in allMenus)
        {
            if (menu is null) continue;
            int baseSize = menu.GetThemeFontSize("font_size");
            menu.AddThemeFontSizeOverride("font_size", baseSize + (int)UiStyle.FontBoostDp); // PopupMenu 테마는 DPI 배율을 따로 받지 않으므로 픽셀 그대로 더한다
            menu.SubmenuPopupDelay = 0.05f; // 하위 메뉴 호버 반응 속도 단축(기본 0.3초 -> 0.05초)
        }
    }

    private AudioSubmenuGroup BuildAudioSubmenu(string prefix)
    {
        var root = new PopupMenu { Name = $"{prefix}Root" };
        var asmr = BuildAudioChannelSubmenu($"{prefix}Asmr", AudioChannel.Asmr);
        var bgm = BuildAudioChannelSubmenu($"{prefix}Bgm", AudioChannel.Bgm);
        var sfx = BuildAudioChannelSubmenu($"{prefix}Sfx", AudioChannel.Sfx);
        root.AddChild(asmr);
        root.AddChild(bgm);
        root.AddChild(sfx);

        root.AddSubmenuNodeItem("환경음", asmr, (int)AudioMenuId.AsmrSubmenu);
        root.AddSubmenuNodeItem("배경음", bgm, (int)AudioMenuId.BgmSubmenu);
        root.AddSubmenuNodeItem("효과음", sfx, (int)AudioMenuId.SfxSubmenu);
        root.AddCheckItem("키 입력 클릭음", (int)AudioMenuId.KeyClickSfx);
        root.IdPressed += id =>
        {
            if (id == (int)AudioMenuId.KeyClickSfx)
            {
                var updated = _session.AudioSettings with { KeyClickSfx = !_session.AudioSettings.KeyClickSfx };
                ApplyAudioSettingsFromUi(updated, commit: true);
            }
        };

        var group = new AudioSubmenuGroup(root, asmr, bgm, sfx);
        _audioMenuGroups.Add(group);
        return group;
    }

    private PopupMenu BuildAudioChannelSubmenu(string name, AudioChannel channel)
    {
        var menu = new PopupMenu { Name = name };
        menu.AddItem("현재: 100%", AudioChannelCurrentId);
        menu.SetItemDisabled(menu.GetItemIndex(AudioChannelCurrentId), true);
        menu.AddCheckItem("음소거", AudioChannelMuteId);
        menu.AddSeparator();
        foreach (int pct in AudioMath.MenuVolumeSteps)
            menu.AddRadioCheckItem($"{pct}%", AudioChannelStepBaseId + pct);

        menu.IdPressed += id =>
        {
            var cur = _session.AudioSettings;
            AudioSettingsSnapshot updated;
            if (id == AudioChannelMuteId)
            {
                updated = AudioMath.WithMuted(cur, channel, !AudioMath.IsMuted(cur, channel));
            }
            else if (id >= AudioChannelStepBaseId && id <= AudioChannelStepBaseId + 100)
            {
                int pct = (int)(id - AudioChannelStepBaseId);
                updated = AudioMath.WithVolume(cur, channel, AudioMath.PercentToLinear(pct));
                if (pct > 0)
                    updated = AudioMath.WithMuted(updated, channel, false);
            }
            else
            {
                return;
            }
            ApplyAudioSettingsFromUi(updated, commit: true);
        };
        return menu;
    }

    private void ApplyAudioSettingsFromUi(AudioSettingsSnapshot updated, bool commit)
    {
        _audio?.ApplySettings(updated);
        if (commit)
        {
            _session.UpdateAudioSettings(updated);
            _soundPanel?.SyncFromSettings(updated);
            UpdateMenus();
        }
    }

    private void ShowContextPopup(PopupMenu? menu)
    {
        if (menu is null) return;
        UpdateMenus();
        Vector2I screenPos = DisplayServer.MouseGetPosition();
        menu.Position = screenPos;
        menu.ResetSize();
        menu.Popup();
        _activePopupMenu = menu;
        _popupOpenedForeground = WindowStyles.GetForegroundWindow();
        _popupPrevMouseDown = WindowStyles.IsAnyMouseButtonDown();
    }

    private void ShowMiniTabContextMenu() => ShowContextPopup(_miniMenu);

    /// <summary>
    /// 비포커스(NOACTIVATE) 오버레이에서 열린 PopupMenu가 다른 앱 전환·메뉴 밖 클릭 시 안 닫히는 Windows 한계를 보완한다.
    /// </summary>
    private void UpdateActivePopupDismiss()
    {
        if (_activePopupMenu is null) return;
        if (!_activePopupMenu.Visible)
        {
            _activePopupMenu = null;
            return;
        }

        // 1) 다른 외부 앱 창으로 포그라운드가 바뀌면 즉시 닫는다
        IntPtr fg = WindowStyles.GetForegroundWindow();
        if (fg != IntPtr.Zero && fg != _popupOpenedForeground && !WindowStyles.IsWindowInCurrentProcess(fg))
        {
            _activePopupMenu.Hide();
            _activePopupMenu = null;
            return;
        }

        // 2) 마우스 버튼이 새로 눌렸을 때 열린 메뉴(하위 서브메뉴 포함) 바깥이면 닫는다
        bool mouseDown = WindowStyles.IsAnyMouseButtonDown();
        bool justPressed = mouseDown && !_popupPrevMouseDown;
        _popupPrevMouseDown = mouseDown;
        if (justPressed && !IsPointInsideVisiblePopupTree(_activePopupMenu, DisplayServer.MouseGetPosition()))
        {
            _activePopupMenu.Hide();
            _activePopupMenu = null;
        }
    }

    private static bool IsPointInsideVisiblePopupTree(PopupMenu menu, Vector2I screenPoint)
    {
        if (menu.Visible)
        {
            var rect = new Rect2I(menu.Position, menu.Size);
            if (rect.HasPoint(screenPoint))
                return true;
        }
        int childCount = menu.GetChildCount();
        for (int i = 0; i < childCount; i++)
        {
            if (menu.GetChild(i) is PopupMenu sub && IsPointInsideVisiblePopupTree(sub, screenPoint))
                return true;
        }
        return false;
    }

    private PopupMenu BuildSettingsSubmenu(
        string name,
        PopupMenu heightMenu,
        int heightId,
        int alwaysOnTopId,
        int toggleHudId,
        int toggleSkyId,
        int toggleChatterId,
        PopupMenu.IdPressedEventHandler handler)
    {
        var menu = new PopupMenu { Name = name };
        menu.AddChild(heightMenu);
        menu.AddSubmenuNodeItem("확장 창 높이", heightMenu, heightId);
        menu.AddCheckItem("항상 위", alwaysOnTopId);
        menu.AddCheckItem("HUD 숨기기", toggleHudId);
        menu.AddCheckItem("하루 시간 흐름", toggleSkyId);
        menu.AddCheckItem("자율 미니 잡담", toggleChatterId);
        menu.IdPressed += handler;
        return menu;
    }

    private void OnMiniMenu(long id)
    {
        switch ((MiniMenuId)id)
        {
            case MiniMenuId.ViewNormal:
                SwitchToNormalBar();
                SyncForcedCutscene();
                break;
            case MiniMenuId.ViewExpanded:
                if (!_cutscene.IsForcedActive)
                    SwitchToExteriorView(expanded: true, hideHud: _lastExteriorHideHud);
                break;
            case MiniMenuId.ViewMedium:
                SwitchToMediumView();
                break;
            case MiniMenuId.ViewCollapsed:
                CollapseToMiniTab();
                break;
            case MiniMenuId.AlwaysOnTop:
                ToggleAlwaysOnTopSetting();
                break;
            case MiniMenuId.ToggleHud:
                ToggleHudSetting();
                break;
            case MiniMenuId.ToggleRealTimeSky:
                ToggleSkyCycleSetting();
                break;
            case MiniMenuId.ToggleAutonomousChatter:
                ToggleAutonomousChatterSetting();
                break;
            case MiniMenuId.Quit:
                Quit();
                return;
        }
        UpdateMenus();
        QueueRedraw();
    }

    private PopupMenu BuildDevMenu(string name)
    {
        var menu = new PopupMenu { Name = name };
        menu.AddRadioCheckItem("배속 1×", (int)DevMenuId.Speed1);
        menu.AddRadioCheckItem("배속 5×", (int)DevMenuId.Speed5);
        menu.AddRadioCheckItem("배속 20×", (int)DevMenuId.Speed20);
        menu.AddRadioCheckItem("배속 40×", (int)DevMenuId.Speed40);
        menu.AddRadioCheckItem("배속 100×", (int)DevMenuId.Speed100);
        menu.AddSeparator();
        menu.AddItem("다음 역 직전으로 이동 (92%)", (int)DevMenuId.Leg92);
        menu.AddItem("다음 역 즉시 도착", (int)DevMenuId.NextStation);
        menu.AddItem("다음 사연/이벤트 정류장으로 점프", (int)DevMenuId.NextStoryStop);
        menu.AddItem("+1시간 경과", (int)DevMenuId.Plus1Hour);
        menu.AddItem("자원 지급 (+5,000G / +500톱니)", (int)DevMenuId.GrantResources);
        menu.AddItem("연료 부족 정지 유발", (int)DevMenuId.TriggerFuelStall);
        menu.AddItem("0구간 사연 4 완료 직전 점프 (28정차)", (int)DevMenuId.SectionClimaxReady);
        menu.IdPressed += OnDevMenu;
        return menu;
    }

    private void ShowDevMenu()
    {
        if (!_devStoryMode || _devMenu == null) return;
        ShowContextPopup(_devMenu);
    }

    private PopupMenu BuildFocusSubmenu(string name)
    {
        var menu = new PopupMenu { Name = name };
        menu.AddItem("25분 집중 / 5분 휴식 시작", (int)FocusMenuId.Start25);
        menu.AddItem("50분 집중 / 10분 휴식 시작", (int)FocusMenuId.Start50);
        menu.AddSeparator();
        menu.AddItem("일시정지", (int)FocusMenuId.TogglePause);
        menu.AddItem("집중 종료", (int)FocusMenuId.Stop);
        menu.IdPressed += OnFocusMenu;
        return menu;
    }

    private void OnFocusMenu(long id)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        double now = _clock.Elapsed.TotalSeconds;
        switch ((FocusMenuId)id)
        {
            case FocusMenuId.Start25:
                _session.FocusTimer.StartFocus(nowUtc, 25, 5);
                _session.UpdateCompanionSettings(_session.CompanionSettings with { FocusWorkMinutes = 25, FocusBreakMinutes = 5 });
                AudioController.TryPlaySfx("ui_click");
                ShowStatusToast("집중 주행 시작 (25분 집중 / 5분 휴식)", now, 3.0);
                break;
            case FocusMenuId.Start50:
                _session.FocusTimer.StartFocus(nowUtc, 50, 10);
                _session.UpdateCompanionSettings(_session.CompanionSettings with { FocusWorkMinutes = 50, FocusBreakMinutes = 10 });
                AudioController.TryPlaySfx("ui_click");
                ShowStatusToast("집중 주행 시작 (50분 집중 / 10분 휴식)", now, 3.0);
                break;
            case FocusMenuId.TogglePause:
                ToggleFocusTimerPause();
                break;
            case FocusMenuId.Stop:
                StopFocusTimer();
                break;
        }
        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void ToggleFocusTimerPause()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var ft = _session.FocusTimer;
        if (ft.State == DesktopRail.Core.Companion.FocusTimerState.Paused)
            ft.Resume(nowUtc);
        else if (ft.State is DesktopRail.Core.Companion.FocusTimerState.Focusing or DesktopRail.Core.Companion.FocusTimerState.Break)
            ft.Pause(nowUtc);
        AudioController.TryPlaySfx("ui_click");
        UpdateMenus();
        UpdateControlUiLayout(0f);
    }

    private void StopFocusTimer()
    {
        if (_session.FocusTimer.State == DesktopRail.Core.Companion.FocusTimerState.Idle) return;
        _session.FocusTimer.Stop();
        AudioController.TryPlaySfx("ui_click");
        ShowStatusToast("집중 주행을 종료했습니다.", _clock.Elapsed.TotalSeconds, 2.5);
        UpdateMenus();
        UpdateControlUiLayout(0f);
    }

    private PopupMenu BuildHeightSubmenu(string name)
    {
        var menu = new PopupMenu { Name = name };
        foreach (int pct in ExteriorHeightOptions)
            menu.AddRadioCheckItem(pct == 45 ? $"{pct}% (기본)" : $"{pct}%", pct);
        menu.IdPressed += OnExteriorHeightSelected;
        return menu;
    }

    private void OnExteriorHeightSelected(long percent)
    {
        _exteriorHeightPercent = SnapshotJson.SanitizeExteriorHeightPercent((int)percent);
        _session.UpdateUiSettings(_session.UiSettings with { ExteriorHeightPercent = _exteriorHeightPercent });
        if ((_view == ActiveView.ExteriorView || IsPanelExpandedView) && _state == DockState.Expanded && !_cutscene.IsActive)
            ApplyState(DockState.Expanded);
        else
            UpdateMenus();
    }

    private static ImageTexture MakeTrayIcon()
    {
        var img = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        var brass = new Color(0.80f, 0.60f, 0.25f);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                float d = new Vector2(x - 7.5f, y - 7.5f).Length();
                img.SetPixel(x, y, d < 7 ? (d > 4.5f ? brass : new Color(0.25f, 0.18f, 0.10f)) : Colors.Transparent);
            }
        return ImageTexture.CreateFromImage(img);
    }

    private void UpdateMenus()
    {
        bool isNormal = _state == DockState.Docked;
        bool isExpanded = _state == DockState.Expanded;
        bool isMedium = _state == DockState.Medium;
        bool isCollapsed = _state == DockState.Collapsed;

        if (_trayMenu != null)
        {
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.ViewNormal), isNormal);
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.ViewExpanded), isExpanded);
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.ViewMedium), isMedium);
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.ViewCollapsed), isCollapsed);
        }
        if (_traySettingsMenu != null)
        {
            _traySettingsMenu.SetItemChecked(_traySettingsMenu.GetItemIndex((int)TrayMenuId.AlwaysOnTop), _alwaysOnTop);
            int autoIdx = _traySettingsMenu.GetItemIndex((int)TrayMenuId.Autostart);
            bool exported = !OS.HasFeature("editor");
            _traySettingsMenu.SetItemDisabled(autoIdx, !exported);
            _traySettingsMenu.SetItemChecked(autoIdx, exported && Autostart.IsEnabled());
            _traySettingsMenu.SetItemChecked(_traySettingsMenu.GetItemIndex((int)TrayMenuId.InputLog), _log != null);
        }
        if (_viewMenu != null)
        {
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ViewNormal), isNormal);
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ViewExpanded), isExpanded);
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ViewMedium), isMedium);
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ViewCollapsed), isCollapsed);
        }
        if (_miniMenu != null)
        {
            _miniMenu.SetItemChecked(_miniMenu.GetItemIndex((int)MiniMenuId.ViewNormal), isNormal);
            _miniMenu.SetItemChecked(_miniMenu.GetItemIndex((int)MiniMenuId.ViewExpanded), isExpanded);
            _miniMenu.SetItemChecked(_miniMenu.GetItemIndex((int)MiniMenuId.ViewMedium), isMedium);
            _miniMenu.SetItemChecked(_miniMenu.GetItemIndex((int)MiniMenuId.ViewCollapsed), isCollapsed);
        }
        SyncSettingsSubmenu(_viewSettingsMenu, (int)ViewMenuId.AlwaysOnTop, (int)ViewMenuId.ToggleHud,
            (int)ViewMenuId.ToggleRealTimeSky, (int)ViewMenuId.ToggleAutonomousChatter);
        SyncSettingsSubmenu(_miniSettingsMenu, (int)MiniMenuId.AlwaysOnTop, (int)MiniMenuId.ToggleHud,
            (int)MiniMenuId.ToggleRealTimeSky, (int)MiniMenuId.ToggleAutonomousChatter);
        foreach (var fm in new[] { _focusMenu, _miniFocusMenu })
        {
            if (fm == null || _session == null) continue;
            var st = _session.FocusTimer.State;
            bool active = st != DesktopRail.Core.Companion.FocusTimerState.Idle;
            int pauseIdx = fm.GetItemIndex((int)FocusMenuId.TogglePause);
            if (pauseIdx >= 0)
            {
                fm.SetItemText(pauseIdx, st == DesktopRail.Core.Companion.FocusTimerState.Paused ? "이어서 진행" : "일시정지");
                fm.SetItemDisabled(pauseIdx, !active);
            }
            fm.SetItemDisabled(fm.GetItemIndex((int)FocusMenuId.Stop), !active);
        }
        if (_session != null)
        {
            var audio = _session.AudioSettings;
            foreach (var ag in _audioMenuGroups)
            {
                ag.Root.SetItemChecked(ag.Root.GetItemIndex((int)AudioMenuId.KeyClickSfx), audio.KeyClickSfx);
                SyncAudioSubmenuLabel(ag.Root, AudioMenuId.AsmrSubmenu, "환경음", audio.AsmrVolume, audio.AsmrMuted);
                SyncAudioSubmenuLabel(ag.Root, AudioMenuId.BgmSubmenu, "배경음", audio.BgmVolume, audio.BgmMuted);
                SyncAudioSubmenuLabel(ag.Root, AudioMenuId.SfxSubmenu, "효과음", audio.SfxVolume, audio.SfxMuted);
                SyncAudioChannelMenu(ag.Asmr, audio.AsmrVolume, audio.AsmrMuted);
                SyncAudioChannelMenu(ag.Bgm, audio.BgmVolume, audio.BgmMuted);
                SyncAudioChannelMenu(ag.Sfx, audio.SfxVolume, audio.SfxMuted);
            }
        }
        foreach (var hm in new[] { _trayHeightMenu, _viewHeightMenu, _miniHeightMenu })
        {
            if (hm == null) continue;
            foreach (int pct in ExteriorHeightOptions)
                hm.SetItemChecked(hm.GetItemIndex(pct), pct == _exteriorHeightPercent);
        }
        foreach (var dm in new[] { _devMenu, _viewDevMenu, _miniDevMenu })
        {
            if (dm == null) continue;
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed1), Math.Abs(_simSpeedScale - 1.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed5), Math.Abs(_simSpeedScale - 5.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed20), Math.Abs(_simSpeedScale - 20.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed40), Math.Abs(_simSpeedScale - 40.0) < 0.01);
            dm.SetItemChecked(dm.GetItemIndex((int)DevMenuId.Speed100), Math.Abs(_simSpeedScale - 100.0) < 0.01);
        }
    }

    private void SyncSettingsSubmenu(PopupMenu? menu, int alwaysOnTopId, int toggleHudId, int toggleSkyId, int toggleChatterId)
    {
        if (menu is null) return;
        menu.SetItemChecked(menu.GetItemIndex(alwaysOnTopId), _alwaysOnTop);
        menu.SetItemChecked(menu.GetItemIndex(toggleHudId), _hideHudInExterior);
        if (_session is null) return;
        bool unlocked = _session.IsCompanionUnlocked;
        int skyIdx = menu.GetItemIndex(toggleSkyId);
        if (skyIdx >= 0)
        {
            bool isCycling = DesktopRail.Core.Companion.CompanionStateSnapshot.IsCyclingSkyMode(_session.CompanionSettings.SkyTimeMode);
            menu.SetItemDisabled(skyIdx, !unlocked);
            menu.SetItemChecked(skyIdx, unlocked && isCycling);
        }
        int chatterIdx = menu.GetItemIndex(toggleChatterId);
        if (chatterIdx >= 0)
        {
            menu.SetItemDisabled(chatterIdx, !unlocked);
            menu.SetItemChecked(chatterIdx, unlocked && _session.CompanionSettings.AutonomousChatterEnabled);
        }
    }

    private static void SyncAudioSubmenuLabel(PopupMenu root, AudioMenuId id, string baseName, float volume, bool muted)
    {
        int idx = root.GetItemIndex((int)id);
        if (idx < 0) return;
        int pct = AudioMath.LinearToPercent(volume);
        string status = (muted || pct == 0) ? "음소거" : $"{pct}%";
        root.SetItemText(idx, $"{baseName} ({status})");
    }

    private static void SyncAudioChannelMenu(PopupMenu menu, float volume, bool muted)
    {
        int pct = AudioMath.LinearToPercent(volume);
        int curIdx = menu.GetItemIndex(AudioChannelCurrentId);
        if (curIdx >= 0)
            menu.SetItemText(curIdx, muted ? $"현재: 음소거 ({pct}%)" : $"현재: {pct}%");
        menu.SetItemChecked(menu.GetItemIndex(AudioChannelMuteId), muted);
        foreach (int step in AudioMath.MenuVolumeSteps)
            menu.SetItemChecked(menu.GetItemIndex(AudioChannelStepBaseId + step), !muted && pct == step);
    }

    private void OnTrayMenu(long id)
    {
        switch ((TrayMenuId)id)
        {
            case TrayMenuId.ViewNormal:
                SwitchToNormalBar();
                SyncForcedCutscene();
                break;
            case TrayMenuId.ViewExpanded:
                if (!_cutscene.IsForcedActive)
                    SwitchToExteriorView(expanded: true, hideHud: _lastExteriorHideHud);
                break;
            case TrayMenuId.ViewMedium:
                SwitchToMediumView();
                break;
            case TrayMenuId.ViewCollapsed:
                CollapseToMiniTab();
                break;
            case TrayMenuId.AlwaysOnTop:
                ToggleAlwaysOnTopSetting();
                break;
            case TrayMenuId.Autostart:
                if (Autostart.IsEnabled()) Autostart.Disable();
                else Autostart.Enable(OS.GetExecutablePath());
                break;
            case TrayMenuId.InputLog:
                ToggleInputLog();
                break;
            case TrayMenuId.Quit:
                Quit();
                return;
        }
        UpdateMenus();
    }

    private void OnViewMenu(long id)
    {
        switch ((ViewMenuId)id)
        {
            case ViewMenuId.ViewNormal:
                SwitchToNormalBar();
                break;
            case ViewMenuId.ViewExpanded:
                if (!_cutscene.IsForcedActive)
                    SwitchToExteriorView(expanded: true, hideHud: _lastExteriorHideHud);
                break;
            case ViewMenuId.ViewMedium:
                SwitchToMediumView();
                break;
            case ViewMenuId.ViewCollapsed:
                CollapseToMiniTab();
                break;
            case ViewMenuId.SoundSettings:
                ToggleSoundPanel();
                break;
            case ViewMenuId.AlwaysOnTop:
                ToggleAlwaysOnTopSetting();
                break;
            case ViewMenuId.ToggleHud:
                ToggleHudSetting();
                break;
            case ViewMenuId.ToggleRealTimeSky:
                ToggleSkyCycleSetting();
                break;
            case ViewMenuId.ToggleAutonomousChatter:
                ToggleAutonomousChatterSetting();
                break;
            case ViewMenuId.Quit:
                Quit();
                return;
        }
        UpdateMenus();
        QueueRedraw();
    }

    private void ToggleAlwaysOnTopSetting()
    {
        _alwaysOnTop = !_alwaysOnTop;
        _session.UpdateUiSettings(_session.UiSettings with { AlwaysOnTop = _alwaysOnTop });
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, _alwaysOnTop);
        ApplyOverlayStyle();
    }

    private void ToggleHudSetting()
    {
        _hideHudInExterior = !_hideHudInExterior;
        if (_view == ActiveView.ExteriorView && _state == DockState.Expanded)
            _lastExteriorHideHud = _hideHudInExterior;
        ApplyState(_state);
    }

    private void ToggleSkyCycleSetting()
    {
        if (!_session.IsCompanionUnlocked) return;
        bool curReal = DesktopRail.Core.Companion.CompanionStateSnapshot.IsCyclingSkyMode(_session.CompanionSettings.SkyTimeMode);
        string nextMode = curReal
            ? DesktopRail.Core.Companion.CompanionStateSnapshot.SkyModeFixedTwilight
            : DesktopRail.Core.Companion.CompanionStateSnapshot.SkyModeGameCycle;
        _session.UpdateCompanionSettings(_session.CompanionSettings with { SkyTimeMode = nextMode });
        ShowStatusToast(curReal ? "하늘을 황혼 고정 모드로 전환했습니다." : "하루 시간 흐름을 켰습니다 (하루 90분).", _clock.Elapsed.TotalSeconds, 3.0);
        QueueRedraw();
    }

    private void ToggleAutonomousChatterSetting()
    {
        if (!_session.IsCompanionUnlocked) return;
        bool next = !_session.CompanionSettings.AutonomousChatterEnabled;
        _session.UpdateCompanionSettings(_session.CompanionSettings with { AutonomousChatterEnabled = next });
        if (!next)
            _ambientChatterScheduler.Dismiss();
        ShowStatusToast(next ? "자율 미니 잡담을 켰습니다." : "자율 미니 잡담을 껐습니다.", _clock.Elapsed.TotalSeconds, 2.5);
    }

    private void OnDevMenu(long id)
    {
        if (!_devStoryMode) return;
        double now = _clock.Elapsed.TotalSeconds;

        switch ((DevMenuId)id)
        {
            case DevMenuId.Speed1:
                _simSpeedScale = 1.0;
                ShowStatusToast("[DEV] 배속 1×", now, 2.5);
                break;
            case DevMenuId.Speed5:
                _simSpeedScale = 5.0;
                ShowStatusToast("[DEV] 배속 5×", now, 2.5);
                break;
            case DevMenuId.Speed20:
                _simSpeedScale = 20.0;
                ShowStatusToast("[DEV] 배속 20×", now, 2.5);
                break;
            case DevMenuId.Speed40:
                _simSpeedScale = 40.0;
                ShowStatusToast("[DEV] 배속 40×", now, 2.5);
                break;
            case DevMenuId.Speed100:
                _simSpeedScale = 100.0;
                ShowStatusToast("[DEV] 배속 100×", now, 2.5);
                break;
            case DevMenuId.Leg92:
                DevJumps.SetLegProgressRatio(_session, 0.92);
                ShowStatusToast($"[DEV] {Sim.NextStationName} 직전(92%) 이동", now, 3.0);
                break;
            case DevMenuId.NextStation:
                DevJumps.JumpToNextStation(_session);
                ShowStatusToast($"[DEV] 다음 역 도착 (정차 {Sim.SectionStops}/{Sim.RequiredStopsForCurrentSection})", now, 3.0);
                break;
            case DevMenuId.NextStoryStop:
                bool found = DevJumps.JumpToNextStoryStop(_session);
                ShowStatusToast(found
                    ? $"[DEV] 사연/이벤트 정류장 도착 (정차 {Sim.SectionStops}/{Sim.RequiredStopsForCurrentSection})"
                    : "[DEV] 추가 사연/이벤트 정류장 없음", now, 3.5);
                break;
            case DevMenuId.Plus1Hour:
                DevJumps.AdvanceElapsed(_session, 3600.0);
                ShowStatusToast($"[DEV] +1시간 경과 (누적 {UiStyle.FormatElapsed(Sim.ElapsedSeconds)})", now, 3.5);
                break;
            case DevMenuId.GrantResources:
                Sim.GrantResources(5_000, 500);
                ShowStatusToast($"[DEV] +5,000G / +500톱니 지급 (보유 {Sim.Coins:0}G, {Sim.Gears:0}톱니)", now, 3.0);
                break;
            case DevMenuId.TriggerFuelStall:
                DevJumps.TriggerFuelStall(_session);
                ShowStatusToast("[DEV] 연료 부족 정지 유발", now, 3.5);
                break;
            case DevMenuId.SectionClimaxReady:
                bool reached = DevJumps.JumpToSectionClimaxReady(_session);
                ShowStatusToast(reached
                    ? $"[DEV] 0구간 사연 4 완료 도달 (정차 {Sim.SectionStops}, 재료 {Story.CollectedMaterials.Count}종)"
                    : "[DEV] 0구간 사연 4 도달 실패", now, 4.0);
                break;
        }

        SyncForcedCutscene();
        UpdateBadgeLayout();
        UpdateMenus();
        QueueRedraw();
    }

    // ---- 입력 기록 ----

    private void ToggleInputLog()
    {
        if (_log != null)
        {
            if (_log.Flush() is { } last) AppendLog(last);
            _log = null;
            return;
        }
        _log = new InputMinuteLog();
        GD.Print($"input log: on, folder {ProjectSettings.GlobalizePath("user://input_log")}");
    }

    private static void AppendLog(MinuteRecord record)
    {
        string dir = ProjectSettings.GlobalizePath("user://input_log");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"{record.Minute:yyyy-MM-dd}.csv");
        bool isNew = !File.Exists(path);
        using var w = new StreamWriter(path, append: true);
        if (isNew) w.WriteLine(InputMinuteLog.CsvHeader);
        w.WriteLine(record.ToCsv());
        GD.Print($"input log: wrote {record.ToCsv()} -> {path}");
    }

    private void DevPrintStrokes(int[] strokes, double delta)
    {
        for (int i = 0; i < 4; i++) _devTotals[i] += strokes[i];
        _devTimer += delta;
        if (_devTimer < 1) return;
        _devTimer = 0;
        if (_devTotals.Any(n => n > 0))
            GD.Print($"strokes {string.Join(",", _devTotals)}");
        _devTotals = new int[4];
    }
}
