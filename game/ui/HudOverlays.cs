using System;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// HUD 알림 배지 3종(새 대화·새 장면·놓친 대사) + 토스트/오류 배너 + 외부 뷰 [◀ 패널] + [DEV] 버튼 Control 장면(UI-04).
/// - 배경은 MouseFilter=Ignore, 모든 버튼은 FocusMode=None(NOACTIVATE 유지).
/// </summary>
public partial class HudOverlays : Control
{
    public event Action? DialogueBadgePressed;
    public event Action? SceneBadgePressed;
    public event Action? JournalBadgePressed;
    public event Action? ExteriorReturnPressed;
    public event Action? ExteriorTalkPressed;
    public event Action? ExteriorMemoPressed;
    public event Action? DevButtonPressed;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;

    private Button? _dialogueBtn;
    private Button? _sceneBtn;
    private Button? _journalBtn;
    private Button? _exteriorReturnBtn;
    private Button? _exteriorTalkBtn;
    private Button? _exteriorMemoBtn;
    private Button? _devBtn;
    private PanelContainer? _statusBanner;
    private Label? _statusLabel;
    private Label? _exteriorHintLabel;

    private StyleBoxFlat? _dialogueStyle;
    private StyleBoxFlat? _dialogueHoverStyle;
    private StyleBoxFlat? _sceneStyle;
    private StyleBoxFlat? _sceneHoverStyle;
    private StyleBoxFlat? _journalStyle;
    private StyleBoxFlat? _journalHoverStyle;
    private StyleBoxFlat? _returnStyle;
    private StyleBoxFlat? _returnHoverStyle;
    private StyleBoxFlat? _devStyle;
    private StyleBoxFlat? _devHoverStyle;
    private StyleBoxFlat? _bannerStyle;

    private float _appliedScale = -1f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _dialogueBtn = GetNodeOrNull<Button>("DialogueBadgeButton");
        _sceneBtn = GetNodeOrNull<Button>("SceneBadgeButton");
        _journalBtn = GetNodeOrNull<Button>("JournalBadgeButton");
        _exteriorReturnBtn = GetNodeOrNull<Button>("ExteriorReturnButton");
        _exteriorTalkBtn = GetNodeOrNull<Button>("ExteriorTalkButton");
        if (_exteriorTalkBtn is not null)
            _exteriorTalkBtn.Icon = ArtAssets.LoadIcon("ui_talk");
        _exteriorMemoBtn = GetNodeOrNull<Button>("ExteriorMemoButton");
        if (_exteriorMemoBtn is not null)
            _exteriorMemoBtn.Icon = ArtAssets.LoadIcon(TodoPopupPanel.MemoIconName);
        _devBtn = GetNodeOrNull<Button>("DevButton");
        _statusBanner = GetNodeOrNull<PanelContainer>("StatusBanner");
        _statusLabel = GetNodeOrNull<Label>("StatusBanner/StatusLabel");
        _exteriorHintLabel = GetNodeOrNull<Label>("ExteriorHintLabel");

        WireButton(_dialogueBtn, OnDialoguePressed);
        WireButton(_sceneBtn, OnScenePressed);
        WireButton(_journalBtn, OnJournalPressed);
        WireButton(_exteriorReturnBtn, OnExteriorReturnPressed);
        WireButton(_exteriorTalkBtn, OnExteriorTalkPressed);
        WireButton(_exteriorMemoBtn, OnExteriorMemoPressed);
        if (_devBtn is not null)
        {
            _devBtn.FocusMode = FocusModeEnum.None;
            _devBtn.Pressed += OnDevPressed;
            _devBtn.GuiInput += OnDevGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        UnwireButton(_dialogueBtn, OnDialoguePressed);
        UnwireButton(_sceneBtn, OnScenePressed);
        UnwireButton(_journalBtn, OnJournalPressed);
        UnwireButton(_exteriorReturnBtn, OnExteriorReturnPressed);
        UnwireButton(_exteriorTalkBtn, OnExteriorTalkPressed);
        UnwireButton(_exteriorMemoBtn, OnExteriorMemoPressed);
        if (_exteriorTalkBtn is not null) _exteriorTalkBtn.Icon = null;
        if (_exteriorMemoBtn is not null) _exteriorMemoBtn.Icon = null;
        if (_devBtn is not null)
        {
            _devBtn.Pressed -= OnDevPressed;
            _devBtn.GuiInput -= OnDevGuiInput;
        }
        _dialogueStyle?.Dispose(); _dialogueStyle = null;
        _dialogueHoverStyle?.Dispose(); _dialogueHoverStyle = null;
        _sceneStyle?.Dispose(); _sceneStyle = null;
        _sceneHoverStyle?.Dispose(); _sceneHoverStyle = null;
        _journalStyle?.Dispose(); _journalStyle = null;
        _journalHoverStyle?.Dispose(); _journalHoverStyle = null;
        _returnStyle?.Dispose(); _returnStyle = null;
        _returnHoverStyle?.Dispose(); _returnHoverStyle = null;
        _devStyle?.Dispose(); _devStyle = null;
        _devHoverStyle?.Dispose(); _devHoverStyle = null;
        _bannerStyle?.Dispose(); _bannerStyle = null;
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

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int fs = UiStyle.FontPx(10f, scale, 8);
        int devFs = UiStyle.FontPx(9.5f, scale, 8);
        int b1 = Math.Max(1, Mathf.RoundToInt(1.4f * scale));
        int b2 = Math.Max(1, Mathf.RoundToInt(1.8f * scale));

        StyleBoxFlat MakeBox(Color bg, Color border, int bw) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 6f * scale,
            ContentMarginRight = 6f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };

        _dialogueStyle = MakeBox(new Color(0.14f, 0.24f, 0.30f, 0.97f), UiStyle.BrassBright, b2);
        _dialogueHoverStyle = MakeBox(new Color(0.20f, 0.33f, 0.40f, 0.99f), Colors.White, b2);
        ApplyBtnTheme(_dialogueBtn, _dialogueStyle, _dialogueHoverStyle, new Color(0.88f, 0.97f, 1.00f), fs);

        _sceneStyle = MakeBox(new Color(0.36f, 0.22f, 0.10f, 0.96f), UiStyle.BrassBright, b2);
        _sceneHoverStyle = MakeBox(new Color(0.46f, 0.30f, 0.14f, 0.99f), Colors.White, b2);
        ApplyBtnTheme(_sceneBtn, _sceneStyle, _sceneHoverStyle, UiStyle.BrassBright, fs);

        _journalStyle = MakeBox(new Color(0.16f, 0.14f, 0.22f, 0.95f), UiStyle.Brass, b1);
        _journalHoverStyle = MakeBox(new Color(0.24f, 0.20f, 0.32f, 0.98f), UiStyle.BrassBright, b1);
        ApplyBtnTheme(_journalBtn, _journalStyle, _journalHoverStyle, UiStyle.TextPrimary, fs);

        _returnStyle = MakeBox(new Color(0.11f, 0.10f, 0.16f, 0.86f), new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, 0.85f), b1);
        _returnHoverStyle = MakeBox(new Color(0.20f, 0.17f, 0.26f, 0.96f), UiStyle.BrassBright, b1);
        ApplyBtnTheme(_exteriorReturnBtn, _returnStyle, _returnHoverStyle, UiStyle.TextPrimary, fs);
        ApplyBtnTheme(_exteriorTalkBtn, _returnStyle, _returnHoverStyle, UiStyle.TextPrimary, fs);
        ApplyBtnTheme(_exteriorMemoBtn, _returnStyle, _returnHoverStyle, UiStyle.TextPrimary, fs);
        foreach (var iconBtn in new[] { _exteriorTalkBtn, _exteriorMemoBtn })
        {
            if (iconBtn is null) continue;
            iconBtn.AddThemeConstantOverride("icon_max_width", Mathf.RoundToInt(MathF.Max(12f, 14f * scale)));
            iconBtn.AddThemeConstantOverride("h_separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        }

        _devStyle = MakeBox(new Color(0.24f, 0.14f, 0.08f, 0.94f), UiStyle.AlertAmber, b1);
        _devHoverStyle = MakeBox(new Color(0.34f, 0.20f, 0.10f, 0.98f), UiStyle.BrassBright, b1);
        ApplyBtnTheme(_devBtn, _devStyle, _devHoverStyle, UiStyle.BrassBright, devFs);

        _bannerStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.05f, 0.10f, 0.94f),
            BorderColor = new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, 0.70f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 8f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        if (_statusBanner is not null)
            _statusBanner.AddThemeStyleboxOverride("panel", _bannerStyle);
        if (_statusLabel is not null)
            _statusLabel.AddThemeFontSizeOverride("font_size", fs);

        if (_exteriorHintLabel is not null)
        {
            _exteriorHintLabel.AddThemeFontSizeOverride("font_size", fs);
            _exteriorHintLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.90f, 0.78f, 0.65f));
        }
    }

    private static void ApplyBtnTheme(Button? btn, StyleBoxFlat normal, StyleBoxFlat hover, Color fontCol, int fs)
    {
        if (btn is null) return;
        btn.AddThemeFontSizeOverride("font_size", fs);
        btn.AddThemeColorOverride("font_color", fontCol);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
    }

    public void UpdateState(
        Vector2 winSize,
        float scale,
        double now,
        Rect2 dialogueBadgeRect,
        int pendingDialogueCount,
        bool showDialogueBadge,
        Rect2 sceneBadgeRect,
        int pendingSceneCount,
        Rect2 journalBadgeRect,
        int unreadDialogueCount,
        Rect2 exteriorReturnRect,
        Rect2 exteriorTalkRect,
        Rect2 exteriorMemoRect,
        int incompleteTodoCount,
        float exteriorReturnAlpha,
        bool showExteriorReturn,
        bool showExteriorTalk,
        bool canTalk,
        bool showExteriorHint,
        Rect2 devBtnRect,
        double simSpeedScale,
        bool showDevBtn,
        string? bannerText,
        Color bannerColor,
        Rect2 bannerRect)
    {
        ApplyScale(scale);
        Position = Vector2.Zero;
        Size = winSize;

        // 1. 새 대화 배지
        if (_dialogueBtn is not null)
        {
            bool vis = showDialogueBadge && dialogueBadgeRect.Size.X > 1f && pendingDialogueCount > 0;
            _dialogueBtn.Visible = vis;
            if (vis)
            {
                _dialogueBtn.Position = dialogueBadgeRect.Position;
                _dialogueBtn.Size = dialogueBadgeRect.Size;
                _dialogueBtn.Text = pendingDialogueCount > 1 ? $"● 💬 새 대화 ({pendingDialogueCount})" : "● 💬 새 대화";
                if (_dialogueStyle is not null)
                {
                    float pulse = 0.65f + 0.35f * Mathf.Sin((float)(now * Math.Tau / 1.8));
                    _dialogueStyle.BorderColor = new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse);
                }
            }
        }

        // 2. 새 장면 배지
        if (_sceneBtn is not null)
        {
            bool vis = sceneBadgeRect.Size.X > 1f && pendingSceneCount > 0;
            _sceneBtn.Visible = vis;
            if (vis)
            {
                _sceneBtn.Position = sceneBadgeRect.Position;
                _sceneBtn.Size = sceneBadgeRect.Size;
                _sceneBtn.Text = pendingSceneCount > 1 ? $"▶ 새 장면 ({pendingSceneCount})" : "▶ 새 장면";
                if (_sceneStyle is not null)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin((float)(now * 3.6));
                    _sceneStyle.BorderColor = new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse);
                }
            }
        }

        // 3. 놓친 대사 배지
        if (_journalBtn is not null)
        {
            bool vis = journalBadgeRect.Size.X > 1f && unreadDialogueCount > 0;
            _journalBtn.Visible = vis;
            if (vis)
            {
                _journalBtn.Position = journalBadgeRect.Position;
                _journalBtn.Size = journalBadgeRect.Size;
                _journalBtn.Text = $"● ✉ 놓친 대사 {unreadDialogueCount}";
            }
        }

        // 4. 외부 뷰 호버 [◀ 패널] 복귀 + [💬 대화] 버튼
        if (_exteriorReturnBtn is not null)
        {
            bool vis = showExteriorReturn && exteriorReturnRect.Size.X > 1f && exteriorReturnAlpha > 0.02f;
            _exteriorReturnBtn.Visible = vis;
            if (vis)
            {
                _exteriorReturnBtn.Position = exteriorReturnRect.Position;
                _exteriorReturnBtn.Size = exteriorReturnRect.Size;
                _exteriorReturnBtn.Modulate = new Color(1f, 1f, 1f, exteriorReturnAlpha);
            }
        }
        if (_exteriorTalkBtn is not null)
        {
            bool vis = showExteriorTalk && exteriorTalkRect.Size.X > 1f && exteriorReturnAlpha > 0.02f;
            _exteriorTalkBtn.Visible = vis;
            if (vis)
            {
                _exteriorTalkBtn.Position = exteriorTalkRect.Position;
                _exteriorTalkBtn.Size = exteriorTalkRect.Size;
                _exteriorTalkBtn.Modulate = new Color(1f, 1f, 1f, exteriorReturnAlpha);
                _exteriorTalkBtn.Disabled = !canTalk;
                _exteriorTalkBtn.Text = _talkPromptPending ? "대화 ●" : "대화";
            }
        }
        if (_exteriorMemoBtn is not null)
        {
            bool vis = showExteriorTalk && exteriorMemoRect.Size.X > 1f && exteriorReturnAlpha > 0.02f;
            _exteriorMemoBtn.Visible = vis;
            if (vis)
            {
                _exteriorMemoBtn.Position = exteriorMemoRect.Position;
                _exteriorMemoBtn.Size = exteriorMemoRect.Size;
                _exteriorMemoBtn.Modulate = new Color(1f, 1f, 1f, exteriorReturnAlpha);
                _exteriorMemoBtn.Text = incompleteTodoCount > 0 ? $"메모 {incompleteTodoCount}" : "메모";
            }
        }

        // 5. 순수 외부 뷰 우측 하단 조작 힌트 제거(UI 정보 절제 규칙)
        if (_exteriorHintLabel is not null)
            _exteriorHintLabel.Visible = false;

        // 6. --dev-story 전용 [DEV] 버튼
        if (_devBtn is not null)
        {
            bool vis = showDevBtn && devBtnRect.Size.X > 1f;
            _devBtn.Visible = vis;
            if (vis)
            {
                _devBtn.Position = devBtnRect.Position;
                _devBtn.Size = devBtnRect.Size;
                _devBtn.Text = $"DEV {simSpeedScale:0}×";
            }
        }

        // 7. 토스트/오류 배너
        if (_statusBanner is not null && _statusLabel is not null)
        {
            bool vis = !string.IsNullOrEmpty(bannerText) && bannerRect.Size.X > 1f;
            _statusBanner.Visible = vis;
            if (vis)
            {
                _statusBanner.Position = bannerRect.Position;
                _statusBanner.Size = bannerRect.Size;
                _statusLabel.Text = bannerText!;
                _statusLabel.AddThemeColorOverride("font_color", bannerColor);
                if (_bannerStyle is not null)
                    _bannerStyle.BorderColor = new Color(bannerColor.R, bannerColor.G, bannerColor.B, 0.70f);
            }
        }
    }

    private void OnDialoguePressed() => DialogueBadgePressed?.Invoke();
    private void OnScenePressed() => SceneBadgePressed?.Invoke();
    private void OnJournalPressed() => JournalBadgePressed?.Invoke();
    private void OnExteriorReturnPressed() => ExteriorReturnPressed?.Invoke();
    private void OnExteriorTalkPressed() => ExteriorTalkPressed?.Invoke();
    private void OnExteriorMemoPressed() => ExteriorMemoPressed?.Invoke();
    private void OnDevPressed() => DevButtonPressed?.Invoke();

    private void OnDevGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                AcceptEvent();
                DevButtonPressed?.Invoke();
            }
            else if (mb.ButtonIndex == MouseButton.Middle)
            {
                AcceptEvent();
                MiddleClickRequested?.Invoke();
            }
        }
    }

    private void OnPassthroughGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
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

    private bool _talkPromptPending;

    /// <summary>선택지 대화 대기 알림 점(COMPANION_V2_TECH 5.4절). 다음 UpdateState에서 외부 뷰 [대화] 버튼에 반영한다.</summary>
    public void SetTalkPrompt(bool pending) => _talkPromptPending = pending;
}
