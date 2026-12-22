using System;
using DesktopRail.Core.Companion;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 동반자 v2 단위 ①: 간이 메모 팝업·텍스트 입력 포그라운드 전환·우측 도킹 슬롯 상호 배타·스탬프 알림(COMPANION_V2_TECH 5.1·5.2·6.4·7.2절).
/// - 오버레이 창은 늘 WS_EX_NOACTIVATE라 키 입력을 받지 못한다. 메모 입력칸이 편집 모드에 들어간 동안에만
///   직전 포그라운드 창을 기억해 두고 이 창을 포그라운드로 올리며, 끝나면 즉시 되돌린다. 확장 스타일·클릭 투과 규칙은 건드리지 않는다.
/// - 입력 종료 조건 4종: ① Enter/[추가] ② Esc/[닫기]/바깥 클릭 ③ 다른 프로세스 창으로 포그라운드 이탈 ④ 최소화·중간 뷰·컷신 전환.
/// </summary>
public partial class Main
{
    private const string TodoPopupScenePath = "res://ui/TodoPopupPanel.tscn";
    private const string DockIdSound = "sound";
    private const string DockIdTodo = "todo";
    private const string DockIdQuest = "quest";
    private const string DockIdDialogue = "dialogue";
    /// <summary>SetForegroundWindow 직후 활성화 메시지가 처리될 때까지 포그라운드 이탈 판정을 미루는 시간.</summary>
    private const double TextInputForegroundGraceSec = 0.25;

    private TodoPopupPanel? _todoPanel;
    private readonly RightDockArbiter _rightDock = new();
    private readonly (string Id, bool Open)[] _dockStates = new (string, bool)[4];
    private float _focusChipRightX;

    private bool _isTextInputFocused;
    private IntPtr _prevForeground;
    private double _textInputEnteredAt;
    private bool _textInputForegroundGranted;
    private string? _lastTextInputExitReason;

    private void InitCompanionV2(DateTimeOffset utcNow)
    {
        _session.MilestoneUnlocked += OnMilestoneUnlocked;
        _session.AttachMilestones(LoadMilestoneCatalog(), utcNow);
        InitQuests(utcNow);
    }

    private static MilestoneCatalog LoadMilestoneCatalog()
    {
        try
        {
            string? json = TryReadResOrAdjacentJson("res://data/milestones.json", "milestones.json");
            if (string.IsNullOrWhiteSpace(json))
            {
                GD.PushWarning("승차권 스탬프 파일(milestones.json)을 찾을 수 없습니다.");
                return MilestoneCatalog.Empty;
            }
            return MilestoneCatalog.LoadFromJson(json);
        }
        catch (Exception e)
        {
            GD.PushWarning($"승차권 스탬프 카탈로그 로드 실패(비활성): {e.Message}");
            return MilestoneCatalog.Empty;
        }
    }

    private void SetupCompanionUi()
    {
        if (_controlLayer is null) return;

        var packed = ResourceLoader.Load<PackedScene>(TodoPopupScenePath);
        if (packed is null)
        {
            GD.PushWarning($"메모 팝업 장면 로드 실패: {TodoPopupScenePath}");
        }
        else
        {
            _todoPanel = packed.Instantiate<TodoPopupPanel>();
            _todoPanel.Theme = ArtAssets.LoadUiTheme();
            _todoPanel.OpenTogglePressed += ToggleTodoPanel;
            _todoPanel.CloseRequested += OnTodoCloseRequested;
            _todoPanel.AddRequested += OnTodoAddRequested;
            _todoPanel.CompletedToggled += OnTodoCompletedToggled;
            _todoPanel.RemoveRequested += OnTodoRemoveRequested;
            _todoPanel.ClearCompletedRequested += OnTodoClearCompleted;
            _todoPanel.EditingToggled += OnTodoEditingToggled;
            _todoPanel.ContextMenuRequested += ShowViewContextMenu;
            _todoPanel.MiddleClickRequested += CycleViewByMiddleClick;
            _controlLayer.AddChild(_todoPanel);
            // 말풍선·칩보다 위, 사운드 패널·툴팁보다 아래
            if (_soundPanel is not null)
                _controlLayer.MoveChild(_todoPanel, _soundPanel.GetIndex());
        }

        if (_bubblePanel is not null) _bubblePanel.ChoiceSelected += OnDialogueChoiceSelected;
        SetupQuestUi();
    }

    private void TeardownCompanionUi()
    {
        if (_isTextInputFocused) ExitTextInputMode("teardown", restoreForeground: true);
        if (_session is not null) _session.MilestoneUnlocked -= OnMilestoneUnlocked;
        if (_todoPanel is not null)
        {
            _todoPanel.OpenTogglePressed -= ToggleTodoPanel;
            _todoPanel.CloseRequested -= OnTodoCloseRequested;
            _todoPanel.AddRequested -= OnTodoAddRequested;
            _todoPanel.CompletedToggled -= OnTodoCompletedToggled;
            _todoPanel.RemoveRequested -= OnTodoRemoveRequested;
            _todoPanel.ClearCompletedRequested -= OnTodoClearCompleted;
            _todoPanel.EditingToggled -= OnTodoEditingToggled;
            _todoPanel.ContextMenuRequested -= ShowViewContextMenu;
            _todoPanel.MiddleClickRequested -= CycleViewByMiddleClick;
        }
        if (_bubblePanel is not null) _bubblePanel.ChoiceSelected -= OnDialogueChoiceSelected;
        TeardownQuestUi();
    }

    /// <summary>UpdateControlUiLayout 끝에서 매번 부른다(일반·외부·확장 뷰). 최소화·중간 뷰·컷신 중에는 HideCompanionUi.</summary>
    private void UpdateCompanionUi(float dt, Vector2 winVec)
    {
        UpdateDevCompanionUi();
        UpdateTextInputGuard();
        UpdateChatPrompt(dt);
        ApplyRightDockExclusivity();
        LayoutTodoPanel(winVec);
        LayoutQuestPanel(winVec);
        UpdateTalkPromptIndicators();
    }

    private void HideCompanionUi()
    {
        // 이탈 조건 ④: 최소화·중간 뷰·컷신 전환
        if (_isTextInputFocused) ExitTextInputMode("view-change", restoreForeground: true);
        _todoPanel?.Close();
        if (_todoPanel is not null) _todoPanel.Visible = false;
        HideQuestPanel();
        ApplyRightDockExclusivity();
        UpdateTalkPromptIndicators();
    }

    private void ToggleTodoPanel()
    {
        if (_todoPanel is null || _session is null || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium) return;
        AudioController.TryPlaySfx("ui_click");
        if (_todoPanel.IsOpen)
            CloseTodoPanel();
        else
            _todoPanel.Open();
        UpdateMenus();
        UpdateControlUiLayout(0f);
        QueueRedraw();
    }

    private void CloseTodoPanel()
    {
        if (_todoPanel is null) return;
        if (_isTextInputFocused) ExitTextInputMode("close", restoreForeground: true);
        _todoPanel.Close();
    }

    private void OnTodoCloseRequested()
    {
        CloseTodoPanel();
        UpdateMenus();
        UpdateControlUiLayout(0f);
    }

    private void OnTodoAddRequested()
    {
        if (_todoPanel is null || _session is null) return;
        double now = _clock.Elapsed.TotalSeconds;
        // ApplyIme로 조합 중인 마지막 음절을 확정한 뒤 읽는다(5.2절 3).
        string text = _todoPanel.TakeInputText();
        var result = _session.AddTodo(text, DateTimeOffset.UtcNow);
        switch (result)
        {
            case TodoAddResult.Added:
                AudioController.TryPlaySfx("ui_click");
                break;
            case TodoAddResult.Full:
                _todoPanel.ShowStatus($"메모는 {TodoMemoStore.MaxItems}개까지 적을 수 있습니다. 완료한 메모를 비워 주세요.", now, 4.0);
                break;
            case TodoAddResult.EmptyText:
                _todoPanel.ShowStatus("적을 내용을 입력해 주세요.", now, 2.5);
                break;
        }
        // Enter/[추가] 후에도 입력칸에 커서를 유지한다(Esc·닫기·바깥 클릭으로 종료).
        _todoPanel.KeepEditingAfterSubmit();
        UpdateControlUiLayout(0f);
    }

    private void OnTodoCompletedToggled(string id, bool completed)
    {
        if (_session is null) return;
        if (_session.SetTodoCompleted(id, completed, DateTimeOffset.UtcNow) && completed)
            AudioController.TryPlaySfx("ui_click");
        UpdateControlUiLayout(0f);
    }

    private void OnTodoRemoveRequested(string id)
    {
        if (_session is null) return;
        _session.RemoveTodo(id);
        UpdateControlUiLayout(0f);
    }

    private void OnTodoClearCompleted()
    {
        if (_session is null) return;
        if (_session.ClearCompletedTodos())
            AudioController.TryPlaySfx("ui_click");
        UpdateControlUiLayout(0f);
    }

    private void OnTodoEditingToggled(bool editing)
    {
        if (editing)
            EnterTextInputMode();
        else if (_isTextInputFocused)
            ExitTextInputMode("unedit", restoreForeground: true);
    }

    /// <summary>
    /// 5.2절 1: 지금 포그라운드 창이 우리 프로세스가 아니면 기억해 두고 이 창을 포그라운드로 올린다.
    /// SetForegroundWindow가 거부돼도(포그라운드 잠금) 다음 프레임 판정(③)에서 안전하게 입력 모드를 정리한다.
    /// </summary>
    private void EnterTextInputMode()
    {
        if (_isTextInputFocused) return;
        if (_todoPanel is not { IsOpen: true } || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium)
        {
            _todoPanel?.EndEditing();
            return;
        }

        IntPtr hwnd = NativeHandle();
        IntPtr fg = WindowStyles.GetForegroundWindow();
        _prevForeground = WindowStyles.IsWindowInCurrentProcess(fg) ? IntPtr.Zero : fg;
        _isTextInputFocused = true;
        _textInputEnteredAt = _clock.Elapsed.TotalSeconds;
        _textInputForegroundGranted = WindowStyles.SetForeground(hwnd);
        _lastTextInputExitReason = null;
        if (_devDiag)
            GD.Print($"text-input: enter prev=0x{_prevForeground:X} granted={_textInputForegroundGranted} {WindowStyles.Describe(hwnd)}");
    }

    /// <summary>
    /// 5.2절 3: 입력 모드를 끝내고, 아직 이 창이 포그라운드면 기억해 둔 창(존재·표시 중일 때)으로, 아니면 Z 순서상 다음 창으로 되돌린다.
    /// 사용자가 이미 다른 앱으로 옮겨 갔으면(③) 포그라운드를 건드리지 않는다.
    /// </summary>
    private void ExitTextInputMode(string reason, bool restoreForeground)
    {
        if (!_isTextInputFocused) return;
        _isTextInputFocused = false;
        _lastTextInputExitReason = reason;
        _todoPanel?.EndEditing();

        IntPtr prev = _prevForeground;
        _prevForeground = IntPtr.Zero;
        IntPtr hwnd = NativeHandle();
        if (restoreForeground && WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow()))
        {
            if (!(WindowStyles.IsValidForegroundTarget(prev) && WindowStyles.SetForeground(prev)))
                WindowStyles.ReleaseForeground(hwnd);
        }
        if (_devDiag)
            GD.Print($"text-input: exit reason={reason} restore={restoreForeground} prev=0x{prev:X} fg=0x{WindowStyles.GetForegroundWindow():X}");
    }

    /// <summary>입력 중 매 프레임: 이탈 조건 ③(다른 프로세스로 포그라운드 이탈)·④(뷰 전환)를 확인한다.</summary>
    private void UpdateTextInputGuard()
    {
        if (!_isTextInputFocused) return;
        if (_todoPanel is not { IsOpen: true } || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium)
        {
            ExitTextInputMode("view-change", restoreForeground: true);
            return;
        }
        if (_clock.Elapsed.TotalSeconds - _textInputEnteredAt < TextInputForegroundGraceSec) return;
        // 5.2절 2: NativeHandle() 단일 핸들이 아니라 프로세스 기준으로 판정한다(Godot 보조 창 포함).
        if (!WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow()))
            ExitTextInputMode("foreground-lost", restoreForeground: false);
    }

    /// <summary>입력 중 키 이벤트 처리. true면 Main의 다른 입력 처리로 넘기지 않는다.</summary>
    private bool HandleTextInputKey(InputEvent e)
    {
        if (!_isTextInputFocused || e is not InputEventKey key) return false;
        // 이탈 조건 ②: Esc. 한글 조합 중 Esc는 IME 조합 취소에 맡긴다.
        if (key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            ExitTextInputMode("escape", restoreForeground: true);
            GetViewport().SetInputAsHandled();
        }
        return true;
    }

    /// <summary>입력 중 메모 팝업 바깥(같은 창 안)을 누르면 입력을 끝낸다(이탈 조건 ②).</summary>
    private void HandleTextInputOutsideClick(Vector2 layerMouse)
    {
        if (!_isTextInputFocused || _todoPanel is null) return;
        if (!_todoPanel.PanelRect.HasPoint(layerMouse))
            ExitTextInputMode("outside-click", restoreForeground: true);
    }

    /// <summary>
    /// 6.4절: 우측 도킹 팝업(사운드·메모·대화 말풍선, 단위 ③ 퀘스트 팝업 추가 예정)은 한 번에 하나만 연다.
    /// 메모를 입력하는 중에는 자동으로 열린 말풍선이 입력을 끊지 않도록 메모가 슬롯을 지킨다.
    /// </summary>
    private void ApplyRightDockExclusivity()
    {
        bool dialogueOpen = _bubble.IsOpen || _bubble.IsCasualOpen;
        if (_isTextInputFocused && dialogueOpen && _rightDock.Owner == DockIdTodo)
        {
            _bubble.Dismiss();
            dialogueOpen = false;
        }

        _dockStates[0] = (DockIdSound, _soundPanel?.IsOpen ?? false);
        _dockStates[1] = (DockIdTodo, _todoPanel?.IsOpen ?? false);
        _dockStates[2] = (DockIdQuest, _questPanel?.IsOpen ?? false);
        _dockStates[3] = (DockIdDialogue, dialogueOpen);
        var toClose = _rightDock.Update(_dockStates);
        for (int i = 0; i < toClose.Count; i++)
        {
            switch (toClose[i])
            {
                case DockIdSound:
                    _soundPanel?.Close();
                    break;
                case DockIdTodo:
                    CloseTodoPanel();
                    break;
                case DockIdQuest:
                    CloseQuestPanel();
                    break;
                case DockIdDialogue:
                    _bubble.Dismiss();
                    UpdateBadgeLayout();
                    break;
            }
        }
    }

    private void LayoutTodoPanel(Vector2 winVec)
    {
        if (_todoPanel is null) return;

        bool panelExpanded = IsPanelExpandedView && _expandedContentRect.Size.X > 1f;
        bool bubbleShown = _bubblePanel is { Visible: true };
        bool anyDockedPopupOpen = _state is DockState.Docked or DockState.Expanded &&
            (_todoPanel.IsOpen || (_questPanel?.IsOpen ?? false) || (_soundPanel?.IsOpen ?? false));
        // 일반 뷰에서는 CompactHud 바로 오른쪽 상단에 [메모] 버튼 배치(좌측 시선 통일).
        // 확대 외부 뷰에서는 좌측 상단 HudOverlays.ExteriorMemoButton을 사용하므로 자체 버튼은 숨긴다.
        bool showOpenButton = !panelExpanded && _hudRect.Size.X > 1f && !bubbleShown && !anyDockedPopupOpen;
        float openAnchorX = _hudRect.Size.X > 1f ? _hudRect.End.X + Px(8) : Px(12);
        float openY = _hudRect.Size.X > 1f ? _hudRect.Position.Y : Px(10);

        Rect2 dock;
        float width;
        float maxH;
        bool alignLeft;
        if (panelExpanded)
        {
            var (_, _, rightDock, rightW, rightMaxH) = ComputeRightDockLayout(winVec, winVec.X - Px(12));
            dock = rightDock;
            width = rightW;
            maxH = rightMaxH;
            alignLeft = false;
        }
        else if (_state == DockState.Expanded)
        {
            // 확대 외부 뷰: 좌측 상단 [◀ 패널][대화][메모] 바로 아래에 좌측 정렬
            dock = new Rect2(Px(12), Px(40), MathF.Max(Px(200), winVec.X - Px(24)), MathF.Max(Px(80), winVec.Y - Px(48)));
            width = Px(310);
            maxH = MathF.Min(Px(380), winVec.Y - Px(48));
            alignLeft = true;
        }
        else
        {
            // 일반 뷰(18% 높이): CompactHud 바로 오른쪽에 좌측 정렬
            float leftX = _hudRect.Size.X > 1f ? _hudRect.End.X + Px(8) : Px(12);
            dock = new Rect2(leftX, Px(6), MathF.Max(Px(180), winVec.X - leftX - Px(10)), MathF.Max(Px(80), winVec.Y - Px(12)));
            width = Px(300);
            maxH = winVec.Y - Px(12);
            alignLeft = true;
        }

        _todoPanel.UpdateState(
            _session.TodoItems,
            winVec,
            _scale,
            showOpenButton,
            openAnchorX,
            openY,
            dock,
            width,
            maxH,
            _clock.Elapsed.TotalSeconds,
            alignLeft: alignLeft);
    }

    /// <summary>우측 도킹 팝업(의뢰·패널 열린 상태 보조) 공용 배치: 여는 버튼 표시 여부와 도킹 영역·폭·최대 높이.</summary>
    private (bool ShowOpenButton, float OpenRight, Rect2 Dock, float Width, float MaxH) ComputeRightDockLayout(Vector2 winVec, float openRight)
    {
        bool panelExpanded = IsPanelExpandedView && _expandedContentRect.Size.X > 1f;
        bool bubbleShown = _bubblePanel is { Visible: true };
        bool anyDockedPopupOpen = _state is DockState.Docked or DockState.Expanded &&
            ((_todoPanel?.IsOpen ?? false) || (_questPanel?.IsOpen ?? false) || (_soundPanel?.IsOpen ?? false));
        bool showOpenButton = !panelExpanded && _hudRect.Size.X > 1f && !bubbleShown && !anyDockedPopupOpen;

        Rect2 dock;
        float width;
        float maxH;
        if (panelExpanded)
        {
            // 확대 5탭 뷰: 종합 패널 오른쪽 바깥에 공간이 충분하면 겹치지 않게 따로 배치하고, 좁은 화면(720p 등)만 안쪽 폴백
            float rightSpace = winVec.X - _expandedRect.End.X - Px(16);
            if (rightSpace >= Px(240))
            {
                float x = _expandedRect.End.X + Px(8);
                width = MathF.Min(Px(300), rightSpace);
                dock = new Rect2(x, _expandedRect.Position.Y, width, _expandedRect.Size.Y);
                maxH = MathF.Min(Px(380), _expandedRect.Size.Y);
            }
            else
            {
                var c = _expandedContentRect;
                dock = new Rect2(c.Position.X + Px(8), c.Position.Y + Px(8), c.Size.X - Px(16), c.Size.Y - Px(16));
                width = Px(300);
                maxH = MathF.Min(Px(360), c.Size.Y - Px(16));
            }
        }
        else if (_state == DockState.Expanded)
        {
            // 확대 외부 뷰: 창 우측 상단에 바짝 붙인다
            dock = new Rect2(Px(8), Px(10), winVec.X - Px(14), winVec.Y - Px(20));
            width = Px(310);
            maxH = MathF.Min(Px(380), winVec.Y - Px(20));
        }
        else
        {
            // 일반 뷰(18% 높이): 높이 winSize.Y - 12dp, 폭 300dp로 자르고 목록은 스크롤
            dock = new Rect2(Px(8), Px(6), winVec.X - Px(18), winVec.Y - Px(12));
            width = Px(300);
            maxH = winVec.Y - Px(12);
        }
        return (showOpenButton, openRight, dock, width, MathF.Max(Px(80), maxH));
    }

    private void OnMilestoneUnlocked(MilestoneDef def)
    {
        AudioController.TryPlaySfx("unlock", 0.35f);
        ShowStatusToast($"★ 승차권 스탬프 「{def.Title}」 획득 (일지 › 승차권 스탬프)", _clock.Elapsed.TotalSeconds, 6.0);
    }
}
