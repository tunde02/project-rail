using System;
using System.Collections.Generic;
using System.Text;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 간이 메모(To-Do) 팝업 Control 장면(COMPANION_V2_TECH 5.1·5.2·6.4절).
/// - [메모] 여는 버튼(집중 타이머 칩 옆)과 우측 도킹 팝업 본문을 함께 가진다. 도트 아이콘 텍스처만 쓴다(컬러 이모지 금지).
/// - 입력칸(LineEdit)만 키보드 포커스를 받는다. [추가]·체크박스·[×]·[완료 비우기]·[닫기]는 모두 FocusMode=None이라
///   눌러도 입력칸 포커스를 빼앗지 않는다(한글 IME 마지막 음절 유실 방지, #9). 입력칸 우클릭 메뉴는 끈다.
/// - 포그라운드 전환·이탈 판정은 Main.Todo.cs가 맡고, 이 장면은 편집 시작/끝 신호와 입력 문자열만 넘긴다.
/// </summary>
public partial class TodoPopupPanel : Control
{
    public event Action? OpenTogglePressed;
    public event Action? CloseRequested;
    public event Action? AddRequested;
    public event Action<string, bool>? CompletedToggled;
    public event Action<string>? RemoveRequested;
    public event Action? ClearCompletedRequested;
    /// <summary>입력칸이 편집 모드에 들어가거나(true) 나올 때(false). LineEdit.EditingToggled 기준.</summary>
    public event Action<bool>? EditingToggled;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private Button? _openBtn;
    private PanelContainer? _panel;
    private VBoxContainer? _vbox;
    private HBoxContainer? _headerRow;
    private TextureRect? _iconRect;
    private Label? _titleLabel;
    private Button? _closeBtn;
    private HBoxContainer? _inputRow;
    private LineEdit? _input;
    private Button? _addBtn;
    private ScrollContainer? _scroll;
    private MarginContainer? _listMargin;
    private VBoxContainer? _listVBox;
    private Label? _emptyLabel;
    private Label? _hintLabel;
    private Button? _clearBtn;
    private HBoxContainer? _footerRow;
    private bool _compactLayout;
    private string? _statusText;

    private readonly List<Control> _rows = new();
    private string _rowsKey = "";
    private float _appliedScale = -1f;
    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _btnNormalStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private StyleBoxFlat? _openNormalStyle;
    private StyleBoxFlat? _inputStyle;
    private StyleBoxFlat? _inputFocusStyle;
    private double _statusUntil;

    public bool IsOpen { get; private set; }
    public bool IsEditing => _input?.IsEditing() ?? false;
    public string InputText => _input?.Text ?? "";

    public Rect2 PanelRect =>
        Visible && _panel is { Visible: true } ? new Rect2(_panel.Position, _panel.Size) : new Rect2();

    public Rect2 OpenButtonRect =>
        Visible && _openBtn is { Visible: true } ? new Rect2(_openBtn.Position, _openBtn.Size) : new Rect2();

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _openBtn = GetNodeOrNull<Button>("OpenButton");
        _panel = GetNodeOrNull<PanelContainer>("Panel");
        _vbox = GetNodeOrNull<VBoxContainer>("Panel/VBox");
        _headerRow = GetNodeOrNull<HBoxContainer>("Panel/VBox/HeaderRow");
        _iconRect = GetNodeOrNull<TextureRect>("Panel/VBox/HeaderRow/IconRect");
        _titleLabel = GetNodeOrNull<Label>("Panel/VBox/HeaderRow/TitleLabel");
        _closeBtn = GetNodeOrNull<Button>("Panel/VBox/HeaderRow/CloseButton");
        _inputRow = GetNodeOrNull<HBoxContainer>("Panel/VBox/InputRow");
        _input = GetNodeOrNull<LineEdit>("Panel/VBox/InputRow/InputEdit");
        _addBtn = GetNodeOrNull<Button>("Panel/VBox/InputRow/AddButton");
        _scroll = GetNodeOrNull<ScrollContainer>("Panel/VBox/Scroll");
        _listMargin = GetNodeOrNull<MarginContainer>("Panel/VBox/Scroll/ListMargin");
        _listVBox = GetNodeOrNull<VBoxContainer>("Panel/VBox/Scroll/ListMargin/ListVBox");
        _emptyLabel = GetNodeOrNull<Label>("Panel/VBox/Scroll/ListMargin/ListVBox/EmptyLabel");
        _hintLabel = GetNodeOrNull<Label>("Panel/VBox/FooterRow/HintLabel");
        _clearBtn = GetNodeOrNull<Button>("Panel/VBox/FooterRow/ClearButton");
        _footerRow = GetNodeOrNull<HBoxContainer>("Panel/VBox/FooterRow");

        var memoIcon = ArtAssets.LoadIcon(MemoIconName);
        if (_iconRect is not null) _iconRect.Texture = memoIcon;
        if (_openBtn is not null) _openBtn.Icon = memoIcon;

        WireButton(_openBtn, OnOpenPressed);
        WireButton(_closeBtn, OnClosePressed);
        WireButton(_addBtn, OnAddPressed);
        WireButton(_clearBtn, OnClearPressed);
        if (_panel is not null) _panel.GuiInput += OnPassthroughGuiInput;

        if (_input is not null)
        {
            // 5.2절: 우클릭 팝업 창으로 포커스가 새지 않게 끄고, Enter 확정 후에도 입력칸에 커서를 유지해 연속 입력 실수를 막는다.
            _input.ContextMenuEnabled = false;
            _input.EmojiMenuEnabled = false;
            _input.VirtualKeyboardEnabled = false;
            _input.KeepEditingOnTextSubmit = true;
            _input.MaxLength = TodoMemoStore.MaxTextLength;
            _input.FocusMode = FocusModeEnum.Click;
            _input.TextSubmitted += OnTextSubmitted;
            _input.EditingToggled += OnEditingToggled;
        }

        Visible = true;
        ApplyScale(1f);
    }

    /// <summary>메모 전용 도트 아이콘(ui_memo.png).</summary>
    public const string MemoIconName = "ui_memo";

    public override void _ExitTree()
    {
        UnwireButton(_openBtn, OnOpenPressed);
        UnwireButton(_closeBtn, OnClosePressed);
        UnwireButton(_addBtn, OnAddPressed);
        UnwireButton(_clearBtn, OnClearPressed);
        if (_panel is not null) _panel.GuiInput -= OnPassthroughGuiInput;
        if (_input is not null)
        {
            _input.TextSubmitted -= OnTextSubmitted;
            _input.EditingToggled -= OnEditingToggled;
        }
        if (_iconRect is not null) _iconRect.Texture = null;
        if (_openBtn is not null) _openBtn.Icon = null;
        ClearRows();

        _panelStyle?.Dispose(); _panelStyle = null;
        _btnNormalStyle?.Dispose(); _btnNormalStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
        _openNormalStyle?.Dispose(); _openNormalStyle = null;
        _inputStyle?.Dispose(); _inputStyle = null;
        _inputFocusStyle?.Dispose(); _inputFocusStyle = null;
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        _rowsKey = "";
        if (_scroll is not null) _scroll.ScrollVertical = 0;
    }

    /// <summary>팝업을 닫는다. 편집 중이면 먼저 편집을 끝낸다(EditingToggled(false)가 나간다).</summary>
    public void Close()
    {
        EndEditing();
        IsOpen = false;
        if (_panel is not null) _panel.Visible = false;
    }

    /// <summary>입력칸 편집을 코드로 시작한다(스모크·[메모] 직후 입력 유도용). EditingToggled(true)가 나간다.</summary>
    public void BeginEditing()
    {
        if (_input is null || !IsOpen) return;
        _input.GrabFocus();
        if (!_input.IsEditing())
            _input.Edit();
    }

    /// <summary>편집 모드를 끝내고 입력칸 포커스를 놓는다. 조합 중인 글자는 버린다(확정 경로는 TakeInputText).</summary>
    public void EndEditing()
    {
        if (_input is null) return;
        if (_input.HasImeText()) _input.CancelIme();
        if (_input.IsEditing()) _input.Unedit();
        if (_input.HasFocus()) _input.ReleaseFocus();
    }

    /// <summary>
    /// 조합 중인 한글 마지막 음절을 먼저 확정(ApplyIme)한 뒤 입력 문자열을 꺼내고 입력칸을 비운다(5.2절 3).
    /// </summary>
    public string TakeInputText()
    {
        if (_input is null) return "";
        if (_input.HasImeText()) _input.ApplyIme();
        string text = _input.Text;
        _input.Clear();
        return text;
    }

    /// <summary>스모크 전용: 키보드를 건드리지 않고 입력칸 내용을 채운다.</summary>
    public void SetInputTextForTest(string text)
    {
        if (_input is null) return;
        _input.Text = text;
        _input.CaretColumn = text.Length;
    }

    public void ShowStatus(string text, double now, double seconds = 3.0)
    {
        _statusText = text;
        _statusUntil = now + seconds;
    }

    /// <summary>메모 추가 직후 입력칸에 커서를 유지한다.</summary>
    public void KeepEditingAfterSubmit()
    {
        if (_input is null || !IsOpen) return;
        _input.GrabFocus();
        if (!_input.IsEditing()) _input.Edit();
        _input.CaretColumn = _input.Text.Length;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;
        _rowsKey = "";

        int b1 = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        int b2 = Math.Max(1, Mathf.RoundToInt(2f * scale));
        int fs = UiStyle.FontPx(10f, scale, 9);
        int smallFs = UiStyle.FontPx(9f, scale, 8);

        StyleBoxFlat Box(Color bg, Color border, int bw, float mx, float my) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = mx * scale,
            ContentMarginRight = mx * scale,
            ContentMarginTop = my * scale,
            ContentMarginBottom = my * scale,
        };

        _panelStyle?.Dispose();
        _panelStyle = Box(new Color(0.09f, 0.08f, 0.14f, 0.96f), UiStyle.BrassBright, b2, 9f, 7f);
        _panelStyle.ShadowColor = new Color(0f, 0f, 0f, 0.42f);
        _panelStyle.ShadowSize = Math.Max(3, Mathf.RoundToInt(4f * scale));
        _panel?.AddThemeStyleboxOverride("panel", _panelStyle);

        _btnNormalStyle?.Dispose();
        _btnNormalStyle = Box(new Color(0.18f, 0.16f, 0.24f, 0.94f), UiStyle.BrassDim, 1, 6f, 2f);
        _btnHoverStyle?.Dispose();
        _btnHoverStyle = Box(new Color(0.30f, 0.24f, 0.16f, 0.98f), UiStyle.BrassBright, 1, 6f, 2f);
        _openNormalStyle?.Dispose();
        _openNormalStyle = Box(new Color(0.10f, 0.09f, 0.15f, 0.94f), UiStyle.Brass, b1, 6f, 3f);
        _inputStyle?.Dispose();
        _inputStyle = Box(new Color(0.05f, 0.05f, 0.08f, 0.96f), UiStyle.BrassDim, 1, 6f, 3f);
        _inputFocusStyle?.Dispose();
        _inputFocusStyle = Box(new Color(0.06f, 0.06f, 0.10f, 0.98f), UiStyle.BrassBright, b1, 6f, 3f);

        _vbox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _headerRow?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _inputRow?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
        _listVBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(3f * scale)));
        // 스크롤바가 나타날 때 우측 [×] 삭제 버튼과 겹치지 않도록 우측 여백을 확보한다.
        _listMargin?.AddThemeConstantOverride("margin_right", Math.Max(10, Mathf.RoundToInt(14f * scale)));

        if (_iconRect is not null)
            _iconRect.CustomMinimumSize = new Vector2(MathF.Max(12f, 14f * scale), MathF.Max(12f, 14f * scale));
        if (_titleLabel is not null)
        {
            _titleLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 9));
            _titleLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }
        if (_input is not null)
        {
            _input.AddThemeFontSizeOverride("font_size", fs);
            _input.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _input.AddThemeColorOverride("font_placeholder_color", UiStyle.TextSecondary);
            _input.AddThemeStyleboxOverride("normal", _inputStyle);
            _input.AddThemeStyleboxOverride("focus", _inputFocusStyle);
            _input.CustomMinimumSize = new Vector2(Mathf.Round(120f * scale), Mathf.Round(22f * scale));
        }
        foreach (var label in new[] { _emptyLabel, _hintLabel })
        {
            if (label is null) continue;
            label.AddThemeFontSizeOverride("font_size", smallFs);
            label.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
        }
        foreach (var btn in new[] { _closeBtn, _addBtn, _clearBtn })
            StyleButton(btn, UiStyle.FontPx(9.5f, scale, 8));

        if (_openBtn is not null)
        {
            _openBtn.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            _openBtn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            _openBtn.AddThemeColorOverride("font_hover_color", Colors.White);
            _openBtn.AddThemeStyleboxOverride("normal", _openNormalStyle);
            _openBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _openBtn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
            _openBtn.AddThemeConstantOverride("icon_max_width", Mathf.RoundToInt(MathF.Max(12f, 14f * scale)));
            _openBtn.AddThemeConstantOverride("h_separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        }
    }

    /// <summary>
    /// 매 프레임 상태·배치를 맞춘다.
    /// </summary>
    /// <param name="openButtonRightX">[메모] 버튼 오른쪽 끝 x(px). 숨기려면 showOpenButton=false.</param>
    /// <param name="dockArea">팝업 본문을 놓을 영역(px). 오른쪽 위에 붙여 놓고 높이는 maxHeight로 자른다.</param>
    public void UpdateState(
        IReadOnlyList<TodoItemSnapshot> items,
        Vector2 winSize,
        float scale,
        bool showOpenButton,
        float openButtonAnchorX,
        float openButtonY,
        Rect2 dockArea,
        float panelWidth,
        float maxHeight,
        double now,
        bool alignLeft = false)
    {
        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = winSize;

        int incomplete = 0;
        foreach (var item in items)
            if (!item.IsCompleted) incomplete++;

        if (_openBtn is not null)
        {
            _openBtn.Visible = showOpenButton;
            if (showOpenButton)
            {
                _openBtn.Text = incomplete > 0 ? $"메모 {incomplete}" : "메모";
                _openNormalStyle!.BorderColor = IsOpen ? UiStyle.BrassBright : UiStyle.Brass;
                Vector2 sz = _openBtn.GetCombinedMinimumSize();
                sz.Y = MathF.Max(sz.Y, Mathf.Round(22f * scale));
                float x = alignLeft
                    ? Mathf.Clamp(openButtonAnchorX, 8f * scale, MathF.Max(8f * scale, winSize.X - sz.X - 8f * scale))
                    : MathF.Max(8f * scale, openButtonAnchorX - sz.X);
                _openBtn.Position = new Vector2(Mathf.Round(x), Mathf.Round(openButtonY));
                _openBtn.Size = new Vector2(Mathf.Round(sz.X), Mathf.Round(sz.Y));
            }
        }

        if (_panel is null) return;
        _panel.Visible = IsOpen && dockArea.Size.X > 1f;
        if (!_panel.Visible) return;

        bool statusActive = _statusText is not null && now <= _statusUntil;
        if (!statusActive) _statusText = null;
        if (_titleLabel is not null)
            _titleLabel.Text = $"메모 ({items.Count}/{TodoMemoStore.MaxItems})";
        if (_addBtn is not null)
            _addBtn.Disabled = items.Count >= TodoMemoStore.MaxItems;
        if (_input is not null)
        {
            _input.PlaceholderText = statusActive && _compactLayout
                ? _statusText!
                : items.Count >= TodoMemoStore.MaxItems
                    ? $"메모는 {TodoMemoStore.MaxItems}개까지 적을 수 있어요"
                    : "할 일을 적어 주세요";
        }
        if (_hintLabel is not null)
        {
            _hintLabel.Text = statusActive ? _statusText! : "";
            _hintLabel.AddThemeColorOverride("font_color", statusActive ? UiStyle.AlertAmber : UiStyle.TextSecondary);
        }
        bool anyCompleted = false;
        foreach (var item in items)
            if (item.IsCompleted) { anyCompleted = true; break; }
        if (_clearBtn is not null)
            _clearBtn.Disabled = !anyCompleted;

        SyncRows(items, scale);
        // 720p·125% 일반 바처럼 낮은 팝업에서는 [완료 비우기]를 머리줄로 올리고 안내 줄을 접어 목록 높이를 확보한다.
        SetCompactLayout(maxHeight < 150f * scale);

        // 6.4절: 폭 300dp·높이 maxHeight로 자르고, 넘치는 목록은 ScrollContainer가 받는다.
        float w = Mathf.Round(MathF.Min(panelWidth, MathF.Max(160f * scale, dockArea.Size.X)));
        if (_scroll is not null) _scroll.CustomMinimumSize = Vector2.Zero;
        _panel.Size = new Vector2(w, 0f);
        float baseH = _panel.GetCombinedMinimumSize().Y;
        float listH = _listVBox?.GetCombinedMinimumSize().Y ?? 0f;
        float scrollH = MathF.Max(0f, MathF.Min(listH, maxHeight - baseH));
        if (_scroll is not null) _scroll.CustomMinimumSize = new Vector2(0f, Mathf.Round(scrollH));
        float h = Mathf.Round(MathF.Min(maxHeight, baseH + scrollH));

        float x0 = alignLeft
            ? Mathf.Clamp(dockArea.Position.X, 8f * scale, MathF.Max(8f * scale, winSize.X - w - 8f * scale))
            : MathF.Max(dockArea.Position.X, dockArea.End.X - w);
        float y0 = dockArea.Position.Y;
        _panel.Position = new Vector2(Mathf.Round(x0), Mathf.Round(y0));
        _panel.Size = new Vector2(w, h);
    }

    private void SyncRows(IReadOnlyList<TodoItemSnapshot> items, float scale)
    {
        var sb = new StringBuilder();
        foreach (var item in items)
            sb.Append(item.Id).Append(item.IsCompleted ? '1' : '0').Append(item.Text).Append('\n');
        string key = sb.ToString();
        if (key == _rowsKey) return;
        _rowsKey = key;

        ClearRows();
        if (_emptyLabel is not null) _emptyLabel.Visible = items.Count == 0;
        if (_listVBox is null) return;

        int fs = UiStyle.FontPx(10f, scale, 9);
        foreach (var item in items)
        {
            string id = item.Id;
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(4f * scale)));

            // 공용 테마에 CheckBox 아이콘이 없어 보이지 않으므로, 글꼴 기호(○/✓) 토글 버튼으로 완료를 표시한다.
            bool completed = item.IsCompleted;
            var check = new Button
            {
                Text = completed ? "✓" : "○",
                FocusMode = FocusModeEnum.None,
                TooltipText = completed ? "완료 취소" : "완료",
                CustomMinimumSize = new Vector2(Mathf.Round(22f * scale), 0f),
            };
            StyleButton(check, UiStyle.FontPx(9.5f, scale, 8));
            check.AddThemeColorOverride("font_color", completed ? UiStyle.SuccessMint : UiStyle.TextPrimary);
            // 목록을 다시 만들며 눌린 버튼을 떼어 내므로, 버튼 신호 처리 중이 아닌 프레임 끝에 넘긴다.
            check.Pressed += () => Callable.From(() => CompletedToggled?.Invoke(id, !completed)).CallDeferred();
            row.AddChild(check);

            var label = new Label
            {
                Text = item.Text,
                ClipText = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", fs);
            label.AddThemeColorOverride("font_color", item.IsCompleted ? UiStyle.TextSecondary : UiStyle.TextPrimary);
            row.AddChild(label);

            var remove = new Button { Text = "×", FocusMode = FocusModeEnum.None, TooltipText = "지우기" };
            StyleButton(remove, UiStyle.FontPx(9.5f, scale, 8));
            remove.Pressed += () => Callable.From(() => RemoveRequested?.Invoke(id)).CallDeferred();
            row.AddChild(remove);

            _listVBox.AddChild(row);
            _rows.Add(row);
        }
    }

    private void SetCompactLayout(bool compact)
    {
        if (compact == _compactLayout || _clearBtn is null || _headerRow is null || _footerRow is null || _closeBtn is null) return;
        _compactLayout = compact;
        var target = compact ? (Container)_headerRow : _footerRow;
        _clearBtn.Reparent(target, keepGlobalTransform: false);
        if (compact)
            _headerRow.MoveChild(_clearBtn, _closeBtn.GetIndex());
        _footerRow.Visible = !compact;
    }

    private void ClearRows()
    {
        foreach (var row in _rows)
        {
            if (!IsInstanceValid(row)) continue;
            row.GetParent()?.RemoveChild(row);
            row.QueueFree();
        }
        _rows.Clear();
    }

    private void StyleButton(Button? btn, int fs)
    {
        if (btn is null) return;
        btn.FocusMode = FocusModeEnum.None;
        btn.AddThemeFontSizeOverride("font_size", fs);
        btn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_disabled_color", UiStyle.TextSecondary);
        if (_btnNormalStyle is not null)
        {
            btn.AddThemeStyleboxOverride("normal", _btnNormalStyle);
            btn.AddThemeStyleboxOverride("disabled", _btnNormalStyle);
        }
        if (_btnHoverStyle is not null)
        {
            btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            btn.AddThemeStyleboxOverride("pressed", _btnHoverStyle);
        }
    }

    private void WireButton(Button? btn, Action handler)
    {
        if (btn is null) return;
        btn.FocusMode = FocusModeEnum.None;
        btn.Pressed += handler;
        btn.GuiInput += OnPassthroughGuiInput;
    }

    private void UnwireButton(Button? btn, Action handler)
    {
        if (btn is null) return;
        btn.Pressed -= handler;
        btn.GuiInput -= OnPassthroughGuiInput;
    }

    private void OnOpenPressed() => OpenTogglePressed?.Invoke();
    private void OnClosePressed() => CloseRequested?.Invoke();
    private void OnAddPressed() => AddRequested?.Invoke();
    private void OnClearPressed() => ClearCompletedRequested?.Invoke();
    private void OnTextSubmitted(string _) => AddRequested?.Invoke();
    private void OnEditingToggled(bool on) => EditingToggled?.Invoke(on);

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Right)
        {
            AcceptEvent();
            ContextMenuRequested?.Invoke();
        }
        else if (mb.ButtonIndex == MouseButton.Middle)
        {
            AcceptEvent();
            MiddleClickRequested?.Invoke();
        }
    }
}
