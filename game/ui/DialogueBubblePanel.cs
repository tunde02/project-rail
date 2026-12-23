using System;
using System.Collections.Generic;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 스토리 대화 전용 대형 패널 Control 장면(docs/ART_AND_CONTROL_UI_PLAN.md UI-05 + 2026-11-28 오너 결정 A안).
/// - 창 리사이즈(확대 뷰 강제) 없이 현재 창 우측 하단(또는 여유 공간)에 가로형 대형 대화 카드를 도킹해
///   화자 초상화(최대 100×100dp, 낮은 창에서는 높이에 맞춰 72~96dp 자동 조절)를 선명하게 보여 준다.
/// - Collapsed/Medium 또는 컷신 활성 시 Visible=false로 클릭 차단을 보장한다(V1 검토 #3).
/// </summary>
public partial class DialogueBubblePanel : Control
{
    /// <summary>승객 의뢰 이야기 말풍선의 SourceId 접두사(헤더 태그를 [승객 의뢰]로 바꾼다).</summary>
    public const string QuestStorySourcePrefix = "quest:";
    /// <summary>희귀 풍경 첫 목격 관찰 대화의 SourceId 접두사(헤더 태그를 [관찰]로 바꾼다).</summary>
    public const string SightingScriptSourcePrefix = "sighting:";

    public event Action? AdvanceRequested;
    public event Action? ContextMenuRequested;
    public event Action? MiddleClickRequested;
    /// <summary>선택지 일상 대화의 마지막 줄에서 선택지 버튼을 눌렀을 때(선택지 id).</summary>
    public event Action<string>? ChoiceSelected;

    private PanelContainer? _bubblePanel;
    private HBoxContainer? _hbox;
    private PanelContainer? _portraitFrame;
    private TextureRect? _portraitRect;
    private VBoxContainer? _textVBox;
    private Label? _headerLabel;
    private Label? _bodyLabel;
    private Label? _hintLabel;
    private HBoxContainer? _choiceRow;
    private VBoxContainer? _choiceColumn;
    private readonly List<Button> _choiceButtons = new();
    private string? _choiceKey;
    private bool _choicesActive;
    private StyleBoxFlat? _choiceNormalStyle;
    private StyleBoxFlat? _choiceHoverStyle;

    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _portraitStyle;
    private float _appliedScale = -1f;

    public Rect2 BubbleRect =>
        Visible && _bubblePanel is { Visible: true }
            ? new Rect2(_bubblePanel.Position, _bubblePanel.Size)
            : new Rect2();

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        _bubblePanel = GetNodeOrNull<PanelContainer>("BubblePanel");
        _hbox = GetNodeOrNull<HBoxContainer>("BubblePanel/HBox");
        _portraitFrame = GetNodeOrNull<PanelContainer>("BubblePanel/HBox/PortraitFrame");
        _portraitRect = GetNodeOrNull<TextureRect>("BubblePanel/HBox/PortraitFrame/PortraitRect");
        _textVBox = GetNodeOrNull<VBoxContainer>("BubblePanel/HBox/TextVBox");
        _headerLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/HeaderLabel");
        _bodyLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/BodyLabel");
        _hintLabel = GetNodeOrNull<Label>("BubblePanel/HBox/TextVBox/HintLabel");
        _choiceRow = GetNodeOrNull<HBoxContainer>("BubblePanel/HBox/TextVBox/ChoiceRow");
        _choiceColumn = GetNodeOrNull<VBoxContainer>("BubblePanel/HBox/ChoiceColumn");

        if (_bubblePanel is not null)
        {
            _bubblePanel.FocusMode = FocusModeEnum.None;
            _bubblePanel.GuiInput += OnBubbleGuiInput;
        }

        Visible = false;
        ApplyScale(1f);
    }

    public override void _ExitTree()
    {
        if (_portraitRect is not null) _portraitRect.Texture = null;
        if (_bubblePanel is not null)
            _bubblePanel.GuiInput -= OnBubbleGuiInput;
        ClearChoiceButtons();
        _panelStyle?.Dispose(); _panelStyle = null;
        _portraitStyle?.Dispose(); _portraitStyle = null;
        _choiceNormalStyle?.Dispose(); _choiceNormalStyle = null;
        _choiceHoverStyle?.Dispose(); _choiceHoverStyle = null;
    }

    public void ApplyScale(float scale)
    {
        if (MathF.Abs(scale - _appliedScale) < 0.01f) return;
        _appliedScale = scale;

        int bw = Math.Max(1, Mathf.RoundToInt(2f * scale));
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.08f, 0.14f, 0.95f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 12f * scale,
            ContentMarginRight = 12f * scale,
            ContentMarginTop = 9f * scale,
            ContentMarginBottom = 9f * scale,
            ShadowColor = new Color(0f, 0f, 0f, 0.42f),
            ShadowSize = Math.Max(3, Mathf.RoundToInt(5f * scale)),
        };
        _bubblePanel?.AddThemeStyleboxOverride("panel", _panelStyle);

        _portraitStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.10f, 0.16f, 0.98f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 2f * scale,
            ContentMarginRight = 2f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        _portraitFrame?.AddThemeStyleboxOverride("panel", _portraitStyle);

        _hbox?.AddThemeConstantOverride("separation", Math.Max(6, Mathf.RoundToInt(12f * scale)));
        _textVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));

        if (_headerLabel is not null)
            _headerLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(10.5f, scale, 9));
        if (_bodyLabel is not null)
        {
            _bodyLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(11.5f, scale, 10));
            _bodyLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_hintLabel is not null)
        {
            _hintLabel.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8));
            _hintLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }

        StyleBoxFlat ChoiceBox(Color bg, Color border) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = Math.Max(1, Mathf.RoundToInt(1.3f * scale)),
            BorderWidthRight = Math.Max(1, Mathf.RoundToInt(1.3f * scale)),
            BorderWidthTop = Math.Max(1, Mathf.RoundToInt(1.3f * scale)),
            BorderWidthBottom = Math.Max(1, Mathf.RoundToInt(1.3f * scale)),
            ContentMarginLeft = 8f * scale,
            ContentMarginRight = 8f * scale,
            ContentMarginTop = 3f * scale,
            ContentMarginBottom = 3f * scale,
        };
        _choiceNormalStyle?.Dispose();
        _choiceNormalStyle = ChoiceBox(new Color(0.18f, 0.15f, 0.24f, 0.96f), UiStyle.Brass);
        _choiceHoverStyle?.Dispose();
        _choiceHoverStyle = ChoiceBox(new Color(0.34f, 0.26f, 0.15f, 0.98f), UiStyle.BrassBright);
        _choiceRow?.AddThemeConstantOverride("separation", Math.Max(4, Mathf.RoundToInt(6f * scale)));
        _choiceColumn?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(4f * scale)));
        _choiceKey = null; // 다음 갱신에서 새 배율로 버튼을 다시 만든다.
    }

    public void UpdateState(
        DialogueBubble bubble,
        Vector2 winSize,
        Rect2 trainBounds,
        Rect2 hudRect,
        bool panelCoversCenter,
        float scale,
        Rect2 expandedRect)
    {
        if (!bubble.IsVisible || bubble.Current is null || bubble.Current.Lines.Count == 0)
        {
            Visible = false;
            return;
        }

        ApplyScale(scale);
        Visible = true;
        Position = Vector2.Zero;
        Size = winSize;

        var current = bubble.Current;
        int safeIdx = Math.Clamp(bubble.LineIndex, 0, current.Lines.Count - 1);
        var line = current.Lines[safeIdx];
        float alpha = bubble.FadeAlpha;

        bool isCasualChat = bubble.IsCasualOpen;
        bool isQuestStory = isCasualChat && bubble.CasualSourceId?.StartsWith(QuestStorySourcePrefix, StringComparison.Ordinal) == true;
        bool isSightingObs = isCasualChat && bubble.CasualSourceId?.StartsWith(SightingScriptSourcePrefix, StringComparison.Ordinal) == true;
        string kindTag = isQuestStory ? "[승객 의뢰]" : isSightingObs ? "[관찰]" : isCasualChat ? "[일상 대화]" : $"[{UiStyle.NarrativeKindLabel(current.Kind)}]";
        string speakerName = UiStyle.FormatSpeakerName(line);
        string stepSuffix = current.Lines.Count > 1 ? $" ({safeIdx + 1}/{current.Lines.Count})" : "";
        string headerText = $"{kindTag} {speakerName}{stepSuffix}";
        bool isLastLine = safeIdx + 1 >= current.Lines.Count;

        if (_headerLabel is not null)
        {
            _headerLabel.Text = headerText;
            _headerLabel.AddThemeColorOverride("font_color", UiStyle.SpeakerColor(line.Speaker));
        }
        if (_bodyLabel is not null)
            _bodyLabel.Text = line.Text;
        if (_hintLabel is not null)
            _hintLabel.Text = isLastLine ? "닫기 ✕" : "다음 ▶";

        // 5.4절: 선택지 대화의 마지막 줄은 힌트 대신 선택지 버튼을 보여 주고 본문 클릭 진행을 막는다.
        var choices = bubble.PendingChoices;
        _choicesActive = choices is { Count: > 0 };
        SyncChoiceButtons(current.EntryId, choices, scale);
        if (_hintLabel is not null)
            _hintLabel.Visible = !_choicesActive;
        SetChoiceLayout(useColumn: false);

        // A안: 창 높이에 맞춰 초상화 크기를 최대한 크게(일반 1080p 100dp, 720p·125% 76~88dp) 확보
        float margin = 12f * scale;
        float maxPanelH = Mathf.Max(92f * scale, winSize.Y - margin * 2f);
        float portraitPx = Mathf.Round(Mathf.Clamp(maxPanelH - 28f * scale, 68f * scale, 104f * scale));

        Texture2D? portrait = ArtAssets.LoadPortrait(line.Speaker, line.Mood, line.SpeakerName, line.PortraitKey);
        if (_portraitFrame is not null && _portraitRect is not null)
        {
            _portraitFrame.Visible = portrait is not null;
            if (portrait is not null)
            {
                _portraitRect.Texture = portrait;
                _portraitRect.CustomMinimumSize = new Vector2(portraitPx, portraitPx);
                if (_portraitStyle is not null)
                    _portraitStyle.BorderColor = UiStyle.SpeakerColor(line.Speaker);
            }
        }

        if (_panelStyle is not null)
        {
            Color border = UiStyle.NarrativeKindColor(current.Kind);
            border.A = 0.90f;
            _panelStyle.BorderColor = border;
        }

        if (_bubblePanel is null)
        {
            Visible = false;
            return;
        }

        bool hudHiddenPanel = panelCoversCenter && hudRect.Size.X <= 1f && expandedRect.Size.X > 1f;
        float panelRightSpace = hudHiddenPanel ? (winSize.X - expandedRect.End.X - 24f * scale) : 0f;
        bool useRightOfPanel = hudHiddenPanel && panelRightSpace >= 320f * scale;

        float maxBubbleW;
        if (hudHiddenPanel)
        {
            maxBubbleW = useRightOfPanel
                ? Mathf.Clamp(panelRightSpace, 320f * scale, 560f * scale)
                : Mathf.Clamp(expandedRect.Size.X - 24f * scale, 280f * scale, 560f * scale);
        }
        else if (hudRect.Size.X > 1f)
        {
            // 일반 뷰(18% 바): 좌측 CompactHud와 겹치지 않는 우측 공간에 가로형 대형 대화 패널 배치
            float rightAvail = winSize.X - hudRect.End.X - 28f * scale;
            maxBubbleW = rightAvail >= 320f * scale
                ? Mathf.Clamp(rightAvail, 320f * scale, 560f * scale)
                : Mathf.Min(winSize.X - 24f * scale, 520f * scale);
        }
        else
        {
            maxBubbleW = Mathf.Min(winSize.X - 32f * scale, 560f * scale);
        }

        float bubbleW = Mathf.Clamp(540f * scale, Mathf.Min(320f * scale, maxBubbleW), maxBubbleW);
        // 폭 확정 후 autowrap 3줄 이상 긴 대사가 아래로 넘치지 않도록 최소 높이를 반영한다(교차 검토 3-3).
        _bubblePanel.Size = new Vector2(Mathf.Round(bubbleW), 0f);
        float minNeededH = _bubblePanel.GetCombinedMinimumSize().Y;
        // 낮은 일반 바(720p·125%)에서 선택지 행까지 세로로 쌓으면 넘치므로 패널 오른쪽 세로 열로 옮긴다.
        if (_choicesActive && minNeededH > maxPanelH)
        {
            SetChoiceLayout(useColumn: true);
            minNeededH = _bubblePanel.GetCombinedMinimumSize().Y;
        }
        float bubbleH = Mathf.Clamp(MathF.Max(portraitPx + 26f * scale, minNeededH), 104f * scale, maxPanelH);

        float bx;
        float by;
        if (hudHiddenPanel)
        {
            if (useRightOfPanel)
            {
                bx = Mathf.Clamp(winSize.X - bubbleW - 14f * scale, expandedRect.End.X + 12f * scale, winSize.X - bubbleW - 10f * scale);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 40f * scale, 8f * scale, winSize.Y - bubbleH - 8f * scale);
            }
            else
            {
                bx = Mathf.Clamp(expandedRect.GetCenter().X - bubbleW * 0.5f, expandedRect.Position.X + 12f * scale, expandedRect.End.X - bubbleW - 12f * scale);
                by = Mathf.Clamp(expandedRect.End.Y - bubbleH - 12f * scale, expandedRect.Position.Y + 44f * scale, winSize.Y - bubbleH - 8f * scale);
            }
        }
        else if (hudRect.Size.X > 1f)
        {
            // 일반 뷰: CompactHud 바로 오른쪽에 배치하고 상하 높이를 CompactHud와 정확히 맞춘다.
            bubbleH = Mathf.Clamp(MathF.Max(hudRect.Size.Y, minNeededH), hudRect.Size.Y, maxPanelH);
            bx = Mathf.Clamp(hudRect.End.X + 10f * scale, 12f * scale, winSize.X - bubbleW - 10f * scale);
            by = Mathf.Clamp(hudRect.Position.Y, 4f * scale, MathF.Max(4f * scale, winSize.Y - bubbleH - 4f * scale));
        }
        else
        {
            // 확대 외부 뷰: 좌측 상단 [◀ 패널][대화][메모] 바로 아래에 좌측 정렬
            bx = Mathf.Clamp(12f * scale, 8f * scale, winSize.X - bubbleW - 10f * scale);
            by = Mathf.Clamp(42f * scale, 8f * scale, winSize.Y - bubbleH - 8f * scale);
        }

        _bubblePanel.Position = new Vector2(Mathf.Round(bx), Mathf.Round(by));
        _bubblePanel.Size = new Vector2(Mathf.Round(bubbleW), Mathf.Round(bubbleH));
        _bubblePanel.Modulate = new Color(1f, 1f, 1f, alpha);
    }

    private void OnBubbleGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (mb.ButtonIndex == MouseButton.Left)
        {
            AcceptEvent();
            if (_choicesActive)
                return;
            AudioController.TryPlaySfx("page_turn");
            AdvanceRequested?.Invoke();
        }
        else if (mb.ButtonIndex == MouseButton.Right)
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

    /// <summary>선택지 세로 열 배치 여부(테스트·캡처 확인용).</summary>
    public bool ChoiceColumnActive => _choicesActive && _choiceColumn is { Visible: true };

    private void SyncChoiceButtons(string entryId, IReadOnlyList<GirlChatChoice>? choices, float scale)
    {
        string? key = choices is { Count: > 0 } ? $"{entryId}|{scale:0.00}|{choices.Count}" : null;
        if (key == _choiceKey) return;
        _choiceKey = key;
        ClearChoiceButtons();
        if (choices is not { Count: > 0 } || _choiceRow is null || _choiceColumn is null) return;

        int fs = UiStyle.FontPx(10f, scale, 9);
        foreach (var parent in new Container[] { _choiceRow, _choiceColumn })
        {
            foreach (var choice in choices)
            {
                string id = choice.Id;
                var btn = new Button
                {
                    Text = choice.Label,
                    FocusMode = FocusModeEnum.None,
                    MouseFilter = MouseFilterEnum.Stop,
                };
                btn.AddThemeFontSizeOverride("font_size", fs);
                btn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
                btn.AddThemeColorOverride("font_hover_color", Colors.White);
                if (_choiceNormalStyle is not null) btn.AddThemeStyleboxOverride("normal", _choiceNormalStyle);
                if (_choiceHoverStyle is not null)
                {
                    btn.AddThemeStyleboxOverride("hover", _choiceHoverStyle);
                    btn.AddThemeStyleboxOverride("pressed", _choiceHoverStyle);
                }
                btn.Pressed += () =>
                {
                    AudioController.TryPlaySfx("ui_click");
                    ChoiceSelected?.Invoke(id);
                };
                parent.AddChild(btn);
                _choiceButtons.Add(btn);
            }
        }
    }

    private void SetChoiceLayout(bool useColumn)
    {
        if (_choiceRow is not null) _choiceRow.Visible = _choicesActive && !useColumn;
        if (_choiceColumn is not null) _choiceColumn.Visible = _choicesActive && useColumn;
    }

    private void ClearChoiceButtons()
    {
        foreach (var btn in _choiceButtons)
        {
            if (!IsInstanceValid(btn)) continue;
            // 같은 프레임 최소 크기 계산에 남지 않도록 바로 떼어 낸 뒤 해제한다.
            btn.GetParent()?.RemoveChild(btn);
            btn.QueueFree();
        }
        _choiceButtons.Clear();
    }
}
