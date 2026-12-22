using System;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Control UI 16개 장면(.tscn) 마운트·시그널 연결·프레임 동기화·해제 담당.
/// </summary>
public partial class Main
{
    private const string OfflineBadgeScenePath = "res://ui/OfflineReportBadge.tscn";
    private const string SoundPanelScenePath = "res://ui/SoundPanel.tscn";
    private const string MediumOverlayScenePath = "res://ui/MediumOverlay.tscn";
    private const string MiniTabPanelScenePath = "res://ui/MiniTabPanel.tscn";
    private const string CompactHudScenePath = "res://ui/CompactHud.tscn";
    private const string HudOverlaysScenePath = "res://ui/HudOverlays.tscn";
    private const string DialogueBubbleScenePath = "res://ui/DialogueBubble.tscn";
    private const string CutsceneOverlayScenePath = "res://ui/CutsceneOverlay.tscn";
    private const string ExpandedShellScenePath = "res://ui/ExpandedShell.tscn";
    private const string JournalTabScenePath = "res://ui/JournalTab.tscn";
    private const string CrewTabScenePath = "res://ui/CrewTab.tscn";
    private const string ResourceTabScenePath = "res://ui/ResourceTab.tscn";
    private const string CodexTabScenePath = "res://ui/CodexTab.tscn";
    private const string HoverTooltipScenePath = "res://ui/HoverTooltip.tscn";
    private const string InteriorPanelScenePath = "res://ui/InteriorPanel.tscn";
    private const string EmotionTunerCardScenePath = "res://ui/EmotionTunerCard.tscn";
    private const string FocusTimerChipScenePath = "res://ui/FocusTimerChip.tscn";
    private const string MiniChatterBubbleScenePath = "res://ui/MiniChatterBubble.tscn";


    private CanvasLayer? _controlLayer;
    private OfflineReportBadge? _offlineBadge;
    private SoundPanel? _soundPanel;
    private MediumOverlay? _mediumOverlay;
    private MiniTabPanel? _miniTabPanel;
    private CompactHud? _compactHud;
    private HudOverlays? _hudOverlays;
    private DialogueBubblePanel? _bubblePanel;
    private CutscenePanel? _cutscenePanel;
    private ExpandedShell? _expandedShell;
    private JournalTab? _journalTab;
    private CrewTab? _crewTab;
    private ResourceTab? _resourceTab;
    private CodexTab? _codexTab;
    private HoverTooltipPanel? _tooltipPanel;
    private InteriorPanel? _interiorPanel;
    private EmotionTunerCard? _tunerCard;
    private FocusTimerChip? _focusChip;
    private MiniChatterBubble? _miniChatter;


    private void SetupControlUi()
    {
        _controlLayer = new CanvasLayer { Name = "ControlOverlayLayer", Layer = 10 };
        AddChild(_controlLayer);

        var compactPacked = ResourceLoader.Load<PackedScene>(CompactHudScenePath);
        if (compactPacked is not null)
        {
            _compactHud = compactPacked.Instantiate<CompactHud>();
            _compactHud.HandleLeftPressed += OnCompactHandleLeft;
            _compactHud.HandleRightPressed += OnCompactHandleRight;
            _compactHud.TalkPressed += OpenGirlCasualChat;
            _compactHud.StayPressed += OnCompactStayPressed;
            _compactHud.ExteriorPressed += OnCompactExteriorPressed;
            _compactHud.ContextMenuRequested += ShowViewContextMenu;
            _compactHud.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_compactHud);
        }
        else
            GD.PushWarning($"컴팩트 HUD 장면 로드 실패: {CompactHudScenePath}");

        var overlaysPacked = ResourceLoader.Load<PackedScene>(HudOverlaysScenePath);
        if (overlaysPacked is not null)
        {
            _hudOverlays = overlaysPacked.Instantiate<HudOverlays>();
            _hudOverlays.DialogueBadgePressed += OnDialogueBadgePressed;
            _hudOverlays.SceneBadgePressed += OnSceneBadgePressed;
            _hudOverlays.JournalBadgePressed += OnJournalBadgePressed;
            _hudOverlays.ExteriorReturnPressed += SwitchToLastPanelView;
            _hudOverlays.ExteriorTalkPressed += OpenGirlCasualChat;
            _hudOverlays.ExteriorMemoPressed += ToggleTodoPanel;
            _hudOverlays.DevButtonPressed += ShowDevMenu;
            _hudOverlays.ContextMenuRequested += ShowViewContextMenu;
            _hudOverlays.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_hudOverlays);
        }
        else
            GD.PushWarning($"HUD 오버레이 장면 로드 실패: {HudOverlaysScenePath}");

        var bubblePacked = ResourceLoader.Load<PackedScene>(DialogueBubbleScenePath);
        if (bubblePacked is not null)
        {
            _bubblePanel = bubblePacked.Instantiate<DialogueBubblePanel>();
            _bubblePanel.AdvanceRequested += OnDialogueBubbleAdvance;
            _bubblePanel.ContextMenuRequested += ShowViewContextMenu;
            _bubblePanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_bubblePanel);
        }
        else
            GD.PushWarning($"말풍선 장면 로드 실패: {DialogueBubbleScenePath}");

        var cutscenePacked = ResourceLoader.Load<PackedScene>(CutsceneOverlayScenePath);
        if (cutscenePacked is not null)
        {
            _cutscenePanel = cutscenePacked.Instantiate<CutscenePanel>();
            _cutscenePanel.AdvanceRequested += OnCutsceneAdvance;
            _cutscenePanel.SkipRequested += OnCutsceneSkip;
            _cutscenePanel.LaterRequested += OnCutsceneLater;
            _cutscenePanel.BackdropClicked += OnCutsceneBackdropClicked;
            _cutscenePanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_cutscenePanel);
        }
        else
            GD.PushWarning($"컷신 오버레이 장면 로드 실패: {CutsceneOverlayScenePath}");

        var packed = ResourceLoader.Load<PackedScene>(OfflineBadgeScenePath);
        if (packed is not null)
        {
            _offlineBadge = packed.Instantiate<OfflineReportBadge>();
            _offlineBadge.ClaimRequested += OnOfflineBadgeClaimed;
            _controlLayer.AddChild(_offlineBadge);
        }
        else
        {
            GD.PushWarning($"오프라인 배지 장면 로드 실패: {OfflineBadgeScenePath}");
        }

        var soundPacked = ResourceLoader.Load<PackedScene>(SoundPanelScenePath);
        if (soundPacked is not null)
        {
            _soundPanel = soundPacked.Instantiate<SoundPanel>();
            _soundPanel.SettingsPreviewed += OnSoundPanelPreviewed;
            _soundPanel.SettingsCommitted += OnSoundPanelCommitted;
            _soundPanel.MusicTrackSelected += OnMusicTrackSelected;
            _soundPanel.MusicTrackPurchaseRequested += OnMusicTrackPurchaseRequested;
            _controlLayer.AddChild(_soundPanel);
        }
        else
        {
            GD.PushWarning($"사운드 패널 장면 로드 실패: {SoundPanelScenePath}");
        }

        var mediumPacked = ResourceLoader.Load<PackedScene>(MediumOverlayScenePath);
        if (mediumPacked is not null)
        {
            _mediumOverlay = mediumPacked.Instantiate<MediumOverlay>();
            _mediumOverlay.AlertBubblePressed += OnMediumAlertBubblePressed;
            _mediumOverlay.QuestBadgePressed += OnMediumQuestBadgePressed;
            _mediumOverlay.ContextMenuRequested += ShowMiniTabContextMenu;
            _mediumOverlay.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_mediumOverlay);
        }
        else
        {
            GD.PushWarning($"중간 뷰 오버레이 장면 로드 실패: {MediumOverlayScenePath}");
        }

        var miniPacked = ResourceLoader.Load<PackedScene>(MiniTabPanelScenePath);
        if (miniPacked is not null)
        {
            _miniTabPanel = miniPacked.Instantiate<MiniTabPanel>();
            _controlLayer.AddChild(_miniTabPanel);
        }
        else
        {
            GD.PushWarning($"최소화 뷰 패널 장면 로드 실패: {MiniTabPanelScenePath}");
        }

        var shellPacked = ResourceLoader.Load<PackedScene>(ExpandedShellScenePath);
        if (shellPacked is not null)
        {
            _expandedShell = shellPacked.Instantiate<ExpandedShell>();
            _expandedShell.TabSelected += OnExpandedTabSelected;
            _expandedShell.RecordSubTabSelected += OnRecordSubTabSelected;
            _expandedShell.CloseLeftPressed += OnExpandedPanelCloseLeft;
            _expandedShell.CloseRightPressed += () => ApplyState(DockState.Collapsed);
            _expandedShell.BackdropClicked += OnExpandedPanelCloseLeft;
            _expandedShell.ContextMenuRequested += ShowViewContextMenu;
            _expandedShell.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_expandedShell);
        }
        SetupInteriorCanvasHost();

        var journalPacked = ResourceLoader.Load<PackedScene>(JournalTabScenePath);
        if (journalPacked is not null)
        {
            _journalTab = journalPacked.Instantiate<JournalTab>();
            _journalTab.CutsceneRequested += OpenCutscene;
            _journalTab.ContextMenuRequested += ShowViewContextMenu;
            _journalTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_journalTab);
        }

        var crewPacked = ResourceLoader.Load<PackedScene>(CrewTabScenePath);
        if (crewPacked is not null)
        {
            _crewTab = crewPacked.Instantiate<CrewTab>();
            _crewTab.ContextMenuRequested += ShowViewContextMenu;
            _crewTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_crewTab);
        }

        var resPacked = ResourceLoader.Load<PackedScene>(ResourceTabScenePath);
        if (resPacked is not null)
        {
            _resourceTab = resPacked.Instantiate<ResourceTab>();
            _resourceTab.ContextMenuRequested += ShowViewContextMenu;
            _resourceTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_resourceTab);
        }

        var codexPacked = ResourceLoader.Load<PackedScene>(CodexTabScenePath);
        if (codexPacked is not null)
        {
            _codexTab = codexPacked.Instantiate<CodexTab>();
            _codexTab.ContextMenuRequested += ShowViewContextMenu;
            _codexTab.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_codexTab);
        }

        var interiorPacked = ResourceLoader.Load<PackedScene>(InteriorPanelScenePath);
        if (interiorPacked is not null)
        {
            _interiorPanel = interiorPacked.Instantiate<InteriorPanel>();
            _interiorPanel.ResetViewRequested += () => { _interior.ResetView(); QueueRedraw(); };
            _interiorPanel.ContextMenuRequested += ShowViewContextMenu;
            _interiorPanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_interiorPanel);
        }

        var tunerPacked = ResourceLoader.Load<PackedScene>(EmotionTunerCardScenePath);
        if (tunerPacked is not null)
        {
            _tunerCard = tunerPacked.Instantiate<EmotionTunerCard>();
            _tunerCard.TuneRequested += OnTunerTuneRequested;
            _tunerCard.ViewSceneRequested += OnTunerViewSceneRequested;
            _tunerCard.WeatherUnlockRequested += OnWeatherUnlockRequested;
            _tunerCard.WeatherStartRequested += OnWeatherStartRequested;
            _tunerCard.ContextMenuRequested += ShowViewContextMenu;
            _tunerCard.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_tunerCard);
        }

        var tooltipPacked = ResourceLoader.Load<PackedScene>(HoverTooltipScenePath);
        if (tooltipPacked is not null)
        {
            _tooltipPanel = tooltipPacked.Instantiate<HoverTooltipPanel>();
            _controlLayer.AddChild(_tooltipPanel);
        }

        var focusPacked = ResourceLoader.Load<PackedScene>(FocusTimerChipScenePath);
        if (focusPacked is not null)
        {
            _focusChip = focusPacked.Instantiate<FocusTimerChip>();
            _focusChip.PauseResumePressed += ToggleFocusTimerPause;
            _focusChip.StopPressed += StopFocusTimer;
            _focusChip.ContextMenuRequested += ShowViewContextMenu;
            _focusChip.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_focusChip);
        }

        var miniChatterPacked = ResourceLoader.Load<PackedScene>(MiniChatterBubbleScenePath);
        if (miniChatterPacked is not null)
        {
            _miniChatter = miniChatterPacked.Instantiate<MiniChatterBubble>();
            _controlLayer.AddChild(_miniChatter);
        }

        SetupRoomDetailOverlay();
        _interior.ZoneClicked += OpenRoomDetail;

        // HudOverlays(배지·DEV)·DialogueBubblePanel·CutscenePanel·HoverTooltipPanel이 확장 탭보다 위에 표시되도록 Z-order 정렬
        if (_hudOverlays is not null) _controlLayer.MoveChild(_hudOverlays, _controlLayer.GetChildCount() - 1);
        if (_focusChip is not null) _controlLayer.MoveChild(_focusChip, _controlLayer.GetChildCount() - 1);
        if (_miniChatter is not null) _controlLayer.MoveChild(_miniChatter, _controlLayer.GetChildCount() - 1);
        if (_bubblePanel is not null) _controlLayer.MoveChild(_bubblePanel, _controlLayer.GetChildCount() - 1);
        if (_cutscenePanel is not null) _controlLayer.MoveChild(_cutscenePanel, _controlLayer.GetChildCount() - 1);
        if (_offlineBadge is not null) _controlLayer.MoveChild(_offlineBadge, _controlLayer.GetChildCount() - 1);
        if (_soundPanel is not null) _controlLayer.MoveChild(_soundPanel, _controlLayer.GetChildCount() - 1);
        if (_roomDetailOverlay is not null) _controlLayer.MoveChild(_roomDetailOverlay, _controlLayer.GetChildCount() - 1);
        if (_tooltipPanel is not null) _controlLayer.MoveChild(_tooltipPanel, _controlLayer.GetChildCount() - 1);

        // 전체 Control UI 장면에 Galmuri11 도트 한글 공용 테마 일괄 적용
        var uiTheme = ArtAssets.LoadUiTheme();
        foreach (Node child in _controlLayer.GetChildren())
        {
            if (child is Control ctrl)
                ctrl.Theme = uiTheme;
        }
    }

    private void OnExpandedTabSelected(int tabIndex)
    {
        AudioController.TryPlaySfx("ui_click");
        switch (tabIndex)
        {
            case 0: SwitchToInteriorView(); break;
            case 1: SwitchToResourceView(); break;
            case 2: SwitchToCrewView(); break;
            case 3:
                if (_view == ActiveView.CodexView) SwitchToCodexView();
                else SwitchToJournalView();
                break;
        }
    }

    private void OnRecordSubTabSelected(int subIndex)
    {
        AudioController.TryPlaySfx("ui_click");
        switch (subIndex)
        {
            case 0:
                SwitchToJournalView();
                _journalTab?.CloseStampView();
                break;
            case 1:
                SwitchToCodexView();
                break;
            case 2:
                SwitchToJournalView();
                _journalTab?.OpenStampView();
                break;
        }
    }

    private void OnCutsceneBackdropClicked()
    {
        if (!_cutscene.IsActive || _cutscene.IsForcedActive) return;
        OnCutsceneLater();
    }

    private void OnExpandedExteriorPressed()
    {
        _lastPanelView = _view;
        SwitchToExteriorView(expanded: true, hideHud: true);
    }

    private void OnCompactHandleLeft()
    {
        if (_cutscene.IsForcedActive) return;
        if (IsPanelExpandedView)
            OnExpandedPanelCloseLeft();
        else
            SwitchToLastPanelView();
    }

    private void OnCompactHandleRight()
    {
        if (_cutscene.IsActive)
        {
            _cutscene.CloseWithoutComplete();
            _preCutsceneState = null;
        }
        ApplyState(DockState.Collapsed);
    }

    private void OnCompactStayPressed()
    {
        Sim.ToggleStay();
        QueueRedraw();
    }

    private void OnCompactExteriorPressed()
    {
        if (_cutscene.IsForcedActive) return;
        if (_view == ActiveView.ExteriorView)
            SwitchToNormalBar();
        else
            SwitchToExteriorView(expanded: true, hideHud: true);
    }

    private void OnDialogueBadgePressed()
    {
        if (!_cutscene.IsForcedActive)
            OpenStoryDialogue();
    }

    private void OnSceneBadgePressed()
    {
        if (!_cutscene.IsForcedActive && NextNotificationCutscene() is { } notif)
        {
            OpenCutscene(notif, isReplay: false);
            QueueRedraw();
        }
    }

    private void OnJournalBadgePressed()
    {
        if (!_cutscene.IsForcedActive)
        {
            _journalTab?.FocusUnread(Story);
            SwitchToJournalView();
            QueueRedraw();
        }
    }

    private void TeardownControlUi()
    {
        if (_offlineBadge is not null)
            _offlineBadge.ClaimRequested -= OnOfflineBadgeClaimed;
        if (_soundPanel is not null)
        {
            _soundPanel.SettingsPreviewed -= OnSoundPanelPreviewed;
            _soundPanel.SettingsCommitted -= OnSoundPanelCommitted;
            _soundPanel.MusicTrackSelected -= OnMusicTrackSelected;
            _soundPanel.MusicTrackPurchaseRequested -= OnMusicTrackPurchaseRequested;
        }
        if (_mediumOverlay is not null)
        {
            _mediumOverlay.AlertBubblePressed -= OnMediumAlertBubblePressed;
            _mediumOverlay.QuestBadgePressed -= OnMediumQuestBadgePressed;
            _mediumOverlay.ContextMenuRequested -= ShowMiniTabContextMenu;
            _mediumOverlay.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_compactHud is not null)
        {
            _compactHud.HandleLeftPressed -= OnCompactHandleLeft;
            _compactHud.HandleRightPressed -= OnCompactHandleRight;
            _compactHud.TalkPressed -= OpenGirlCasualChat;
            _compactHud.StayPressed -= OnCompactStayPressed;
            _compactHud.ExteriorPressed -= OnCompactExteriorPressed;
            _compactHud.ContextMenuRequested -= ShowViewContextMenu;
            _compactHud.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_hudOverlays is not null)
        {
            _hudOverlays.DialogueBadgePressed -= OnDialogueBadgePressed;
            _hudOverlays.SceneBadgePressed -= OnSceneBadgePressed;
            _hudOverlays.JournalBadgePressed -= OnJournalBadgePressed;
            _hudOverlays.ExteriorReturnPressed -= SwitchToLastPanelView;
            _hudOverlays.ExteriorTalkPressed -= OpenGirlCasualChat;
            _hudOverlays.ExteriorMemoPressed -= ToggleTodoPanel;
            _hudOverlays.DevButtonPressed -= ShowDevMenu;
            _hudOverlays.ContextMenuRequested -= ShowViewContextMenu;
            _hudOverlays.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_bubblePanel is not null)
        {
            _bubblePanel.AdvanceRequested -= OnDialogueBubbleAdvance;
            _bubblePanel.ContextMenuRequested -= ShowViewContextMenu;
            _bubblePanel.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_cutscenePanel is not null)
        {
            _cutscenePanel.AdvanceRequested -= OnCutsceneAdvance;
            _cutscenePanel.SkipRequested -= OnCutsceneSkip;
            _cutscenePanel.LaterRequested -= OnCutsceneLater;
            _cutscenePanel.BackdropClicked -= OnCutsceneBackdropClicked;
        }
        if (_expandedShell is not null)
        {
            _expandedShell.TabSelected -= OnExpandedTabSelected;
            _expandedShell.RecordSubTabSelected -= OnRecordSubTabSelected;
            _expandedShell.CloseLeftPressed -= OnExpandedPanelCloseLeft;
            _expandedShell.BackdropClicked -= OnExpandedPanelCloseLeft;
            _expandedShell.ContextMenuRequested -= ShowViewContextMenu;
            _expandedShell.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_journalTab is not null)
        {
            _journalTab.CutsceneRequested -= OpenCutscene;
            _journalTab.ContextMenuRequested -= ShowViewContextMenu;
            _journalTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_crewTab is not null)
        {
            _crewTab.ContextMenuRequested -= ShowViewContextMenu;
            _crewTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_resourceTab is not null)
        {
            _resourceTab.ContextMenuRequested -= ShowViewContextMenu;
            _resourceTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_codexTab is not null)
        {
            _codexTab.ContextMenuRequested -= ShowViewContextMenu;
            _codexTab.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_interiorPanel is not null)
        {
            _interiorPanel.ContextMenuRequested -= ShowViewContextMenu;
            _interiorPanel.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_tunerCard is not null)
        {
            _tunerCard.TuneRequested -= OnTunerTuneRequested;
            _tunerCard.ViewSceneRequested -= OnTunerViewSceneRequested;
            _tunerCard.WeatherUnlockRequested -= OnWeatherUnlockRequested;
            _tunerCard.WeatherStartRequested -= OnWeatherStartRequested;
        }
        if (_focusChip is not null)
        {
            _focusChip.PauseResumePressed -= ToggleFocusTimerPause;
            _focusChip.StopPressed -= StopFocusTimer;
            _focusChip.ContextMenuRequested -= ShowViewContextMenu;
            _focusChip.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_interiorCanvasHost is not null)
            _interiorCanvasHost.GuiInput -= OnInteriorCanvasGuiInput;
        _interior.ZoneClicked -= OpenRoomDetail;
        TeardownRoomDetailOverlay();
    }
}
