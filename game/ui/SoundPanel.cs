using System;
using System.Collections.Generic;
using System.Linq;
using DesktopRail.Core;
using DesktopRail.Core.Audio;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3D-2 일반·확장·외부 뷰용 3채널 사운드 슬라이더 패널(Control 장면, docs/PHASE3D_TECH.md 4.6·6.4절).
/// - 모든 Control은 FocusMode = None(NOACTIVATE 창에서 키보드 포커스를 빼앗지 않음).
/// - 일반 바(compact=true)에서는 채널 3개를 가로 한 줄로, 확장 뷰(compact=false)에서는 세로 3줄로 배치한다.
/// - 창 오른쪽 끝에서 0.2초 슬라이드인 등장.
/// - 슬라이더 드래그 중에는 SettingsPreviewed로 버스에 즉시 반영하고, 놓을 때 SettingsCommitted로 저장한다.
/// - 동반자 v2 단위 ②: 스크롤 컨테이너·높이 상한 + [설비 환경음 믹서 ▾] 5채널(SoundPanel.AsmrMixer.cs).
/// </summary>
public partial class SoundPanel : PanelContainer
{
    private const float SlideDurationSeconds = 0.2f;

    public event Action<AudioSettingsSnapshot>? SettingsPreviewed;
    public event Action<AudioSettingsSnapshot>? SettingsCommitted;
    public event Action<string?>? MusicTrackSelected;
    public event Action<string>? MusicTrackPurchaseRequested;
    public event Action? CloseRequested;

    public bool IsOpen { get; private set; }
    public bool IsDragging => _draggingCount > 0;

    private sealed class ChannelRow
    {
        public required AudioChannel Channel;
        public required HBoxContainer Container;
        public required Label NameLabel;
        public required Button MuteButton;
        public required HSlider Slider;
        public required Label ValueLabel;
    }

    private AudioSettingsSnapshot _current = new();
    private ScrollContainer _scroll = null!;
    private VBoxContainer _rootBox = null!;
    private HBoxContainer _headerBox = null!;
    private Label _titleLabel = null!;
    private Button _headerCloseBtn = null!;
    private VBoxContainer _channelsBox = null!;
    private HBoxContainer _compactRow1 = null!;
    private HBoxContainer _compactRow2 = null!;
    private HBoxContainer _footerBox = null!;
    private CheckBox _keyClickCheck = null!;
    private Button _compactCloseBtn = null!;
    private ChannelRow[] _rows = Array.Empty<ChannelRow>();

    // B-5 오르골 주크박스 1줄 UI
    private HBoxContainer _musicBoxRow = null!;
    private Label _musicPrefixLabel = null!;
    private Button _musicPrevBtn = null!;
    private Label _musicTitleLabel = null!;
    private Button _musicNextBtn = null!;
    private Button _musicActionBtn = null!;
    private int _musicCursor; // 0 = 기본 구간 BGM, 1..N = MusicBoxCatalog.All[i-1]
    private bool _musicUnlocked;
    private IReadOnlyCollection<string> _unlockedTrackIds = Array.Empty<string>();
    private string? _selectedTrackId;
    private double _currentCoins;

    private float _appliedScale = -1f;
    private bool _compactMode;
    private bool _layoutBuilt;
    private float _slideProgress = 1f;
    private bool _suppressSignals;
    private int _draggingCount;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Stop;

        BuildUi();
        Visible = false;
        ApplyScale(1f, compact: false);
    }

    private void BuildUi()
    {
        if (_layoutBuilt) return;
        _layoutBuilt = true;

        // 단위 ②: 믹서를 펼치면 창보다 길어질 수 있어 스크롤 안에 담고 높이를 창·내용 영역에 맞춰 자른다.
        _scroll = new ScrollContainer
        {
            Name = "Scroll",
            FocusMode = FocusModeEnum.None,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        AddChild(_scroll);

        _rootBox = new VBoxContainer { Name = "RootVBox", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rootBox.AddThemeConstantOverride("separation", 6);
        _scroll.AddChild(_rootBox);

        // 헤더(확장 뷰 세로 모드 전용)
        _headerBox = new HBoxContainer { Name = "Header" };
        _headerBox.AddThemeConstantOverride("separation", 6);
        _rootBox.AddChild(_headerBox);

        _titleLabel = new Label
        {
            Text = "소리 설정",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _headerBox.AddChild(_titleLabel);

        _headerCloseBtn = CreateCloseButton();
        _headerBox.AddChild(_headerCloseBtn);

        // 채널 컨테이너(확장=세로 3줄, 일반 바=2줄: 1행 환경음·배경음 / 2행 효과음·키 입력 클릭음·닫기)
        _channelsBox = new VBoxContainer { Name = "Channels" };
        _channelsBox.AddThemeConstantOverride("separation", 6);
        _rootBox.AddChild(_channelsBox);

        _compactRow1 = new HBoxContainer { Name = "CompactRow1", Visible = false };
        _compactRow1.AddThemeConstantOverride("separation", 12);
        _channelsBox.AddChild(_compactRow1);

        _compactRow2 = new HBoxContainer { Name = "CompactRow2", Visible = false };
        _compactRow2.AddThemeConstantOverride("separation", 12);
        _channelsBox.AddChild(_compactRow2);

        _rows = new[]
        {
            CreateChannelRow(AudioChannel.Asmr, "환경음"),
            CreateChannelRow(AudioChannel.Bgm, "배경음"),
            CreateChannelRow(AudioChannel.Sfx, "효과음"),
        };

        // 푸터(확장 뷰 세로 모드 전용)
        _footerBox = new HBoxContainer { Name = "Footer" };
        _footerBox.AddThemeConstantOverride("separation", 6);
        _rootBox.AddChild(_footerBox);

        _keyClickCheck = new CheckBox
        {
            Text = "키 입력 클릭음",
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _keyClickCheck.Toggled += OnKeyClickToggled;
        _footerBox.AddChild(_keyClickCheck);

        _compactCloseBtn = CreateCloseButton();
        _compactCloseBtn.Visible = false;
        _compactRow2.AddChild(_compactCloseBtn);

        BuildAsmrMixer();

        // B-5 오르골 주크박스 1줄(「기쁨」 해금 후 노출, COMPANION_CONTENT_TECH.md 2.4절)
        _musicBoxRow = new HBoxContainer { Name = "MusicBoxRow", Visible = false };
        _musicBoxRow.AddThemeConstantOverride("separation", 5);
        _rootBox.AddChild(_musicBoxRow);

        _musicPrefixLabel = new Label { Text = "오르골:" };
        _musicBoxRow.AddChild(_musicPrefixLabel);

        _musicPrevBtn = new Button { Text = "◀", FocusMode = FocusModeEnum.None };
        _musicPrevBtn.Pressed += () => StepMusicCursor(-1);
        _musicBoxRow.AddChild(_musicPrevBtn);

        _musicTitleLabel = new Label
        {
            Text = "기본 구간 BGM",
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _musicBoxRow.AddChild(_musicTitleLabel);

        _musicNextBtn = new Button { Text = "▶", FocusMode = FocusModeEnum.None };
        _musicNextBtn.Pressed += () => StepMusicCursor(+1);
        _musicBoxRow.AddChild(_musicNextBtn);

        _musicActionBtn = new Button { Text = "재생 중", FocusMode = FocusModeEnum.None };
        _musicActionBtn.Pressed += OnMusicActionPressed;
        _musicBoxRow.AddChild(_musicActionBtn);
    }

    private Button CreateCloseButton()
    {
        var btn = new Button
        {
            Text = "×",
            FocusMode = FocusModeEnum.None,
        };
        btn.Pressed += () =>
        {
            Close();
            CloseRequested?.Invoke();
        };
        return btn;
    }

    private ChannelRow CreateChannelRow(AudioChannel channel, string label)
    {
        var rowBox = new HBoxContainer { Name = $"Row_{channel}" };
        rowBox.AddThemeConstantOverride("separation", 4);
        _channelsBox.AddChild(rowBox);

        var nameLbl = new Label
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
        };
        rowBox.AddChild(nameLbl);

        var muteBtn = new Button
        {
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            Text = "🔊",
        };
        muteBtn.Toggled += pressed => OnMuteToggled(channel, pressed);
        rowBox.AddChild(muteBtn);

        var slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 100,
            Step = 1,
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        slider.DragStarted += () => _draggingCount++;
        slider.DragEnded += _ =>
        {
            _draggingCount = Math.Max(0, _draggingCount - 1);
            if (!_suppressSignals)
                SettingsCommitted?.Invoke(_current);
        };
        slider.ValueChanged += val => OnSliderValueChanged(channel, (float)val);
        rowBox.AddChild(slider);

        var valLbl = new Label
        {
            Text = "100%",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        rowBox.AddChild(valLbl);

        return new ChannelRow
        {
            Channel = channel,
            Container = rowBox,
            NameLabel = nameLbl,
            MuteButton = muteBtn,
            Slider = slider,
            ValueLabel = valLbl,
        };
    }

    public void Open(AudioSettingsSnapshot settings)
    {
        SyncFromSettings(settings);
        if (!IsOpen)
        {
            IsOpen = true;
            _slideProgress = 0f;
            Visible = true;
        }
    }

    public void Close()
    {
        IsOpen = false;
        _draggingCount = 0;
        Visible = false;
    }

    public void CloseImmediate() => Close();

    public void SyncFromSettings(AudioSettingsSnapshot settings)
    {
        _current = settings ?? new AudioSettingsSnapshot();
        if (!_layoutBuilt) return;

        _suppressSignals = true;
        try
        {
            foreach (var row in _rows)
            {
                float linear = AudioMath.GetVolume(_current, row.Channel);
                bool muted = AudioMath.IsMuted(_current, row.Channel);
                int pct = AudioMath.LinearToPercent(linear);
                row.Slider.Value = pct;
                row.MuteButton.ButtonPressed = muted;
                row.MuteButton.Text = (muted || pct == 0) ? "🔇" : "🔊";
                row.ValueLabel.Text = $"{pct}%";
            }
            _keyClickCheck.ButtonPressed = _current.KeyClickSfx;
            SyncMixerFromSettings();
        }
        finally
        {
            _suppressSignals = false;
        }
    }

    /// <summary>
    /// 슬라이드인 위치와 높이를 갱신한다. 높이 상한: 일반 바 = 창 높이 − 12dp, 확장 외부 뷰 = 창 높이 − 54dp,
    /// 확장 5탭(contentRect) = 내용 영역 안(위 8dp, 높이 − 16dp). 넘치면 안쪽이 세로 스크롤된다.
    /// </summary>
    public void UpdateSlideAndLayout(float dt, Vector2 winSize, float scale, bool compact, Rect2? contentRect = null)
    {
        if (!IsOpen) return;

        ApplyScale(scale, compact);

        if (_slideProgress < 1f)
            _slideProgress = MathF.Min(1f, _slideProgress + dt / SlideDurationSeconds);

        float maxH = contentRect is { } cr0 ? cr0.Size.Y - 16f * scale
            : compact ? winSize.Y - 12f * scale
            : winSize.Y - 54f * scale;
        FitScrollHeight(maxH);

        float ease = 1f - MathF.Pow(1f - _slideProgress, 3f);
        Vector2 size = GetCombinedMinimumSize();
        float marginX = 10f * scale;
        float rightEdge = contentRect is { } cr1 ? cr1.End.X : winSize.X;
        float targetX = MathF.Max(8f * scale, rightEdge - size.X - marginX);
        float startX = winSize.X + 4f * scale;
        float y = contentRect is { } cr2 ? cr2.Position.Y + 8f * scale
            : compact ? MathF.Max(6f * scale, (winSize.Y - size.Y) * 0.5f)
            : MathF.Max(10f * scale, 44f * scale);

        Position = new Vector2(Mathf.Lerp(startX, targetX, ease), y);
        Size = size;
    }

    /// <summary>내용 높이와 상한 중 작은 값으로 스크롤 높이를 잡는다(패널 여백 제외).</summary>
    private void FitScrollHeight(float maxPanelH)
    {
        float marginV = GetThemeStylebox("panel")?.GetMinimumSize().Y ?? 0f;
        float contentH = _rootBox.GetCombinedMinimumSize().Y;
        float avail = MathF.Max(24f, maxPanelH - marginV);
        _scroll.CustomMinimumSize = new Vector2(0f, MathF.Min(contentH, avail));
        ResetSize();
    }

    public void ApplyScale(float scale, bool compact)
    {
        if (!_layoutBuilt) return;
        if (MathF.Abs(scale - _appliedScale) < 0.01f && compact == _compactMode) return;
        _appliedScale = scale;
        _compactMode = compact;

        _headerBox.Visible = !compact;
        _channelsBox.AddThemeConstantOverride("separation", Mathf.RoundToInt(6f * scale));
        _compactRow1.AddThemeConstantOverride("separation", Mathf.RoundToInt(12f * scale));
        _compactRow2.AddThemeConstantOverride("separation", Mathf.RoundToInt(12f * scale));

        static void Reparent(Control child, Node target)
        {
            if (child.GetParent() == target) return;
            child.GetParent()?.RemoveChild(child);
            target.AddChild(child);
        }

        // 일반 바(compact): 2줄 배치 (1행 환경음·배경음 / 2행 효과음·키 입력 클릭음·닫기)
        // 확장 뷰(!compact): 세로 3줄 + 푸터
        if (compact)
        {
            _compactRow1.Visible = true;
            _compactRow2.Visible = true;
            Reparent(_rows[0].Container, _compactRow1);
            Reparent(_rows[1].Container, _compactRow1);
            Reparent(_rows[2].Container, _compactRow2);
            Reparent(_keyClickCheck, _compactRow2);
            Reparent(_compactCloseBtn, _compactRow2);
            _compactRow2.MoveChild(_compactCloseBtn, _compactRow2.GetChildCount() - 1);
            _keyClickCheck.Text = "키 입력 클릭음";
            _keyClickCheck.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _footerBox.Visible = false;
            _compactCloseBtn.Visible = true;
        }
        else
        {
            _compactRow1.Visible = false;
            _compactRow2.Visible = false;
            foreach (var row in _rows)
                Reparent(row.Container, _channelsBox);
            Reparent(_keyClickCheck, _footerBox);
            _keyClickCheck.Text = "키 입력 클릭음";
            _keyClickCheck.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _footerBox.Visible = true;
            _compactCloseBtn.Visible = false;
        }

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.10f, 0.14f, 0.96f),
            BorderColor = UiStyle.Brass,
            BorderWidthLeft = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            BorderWidthRight = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            BorderWidthTop = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            BorderWidthBottom = Math.Max(1, Mathf.RoundToInt(1.5f * scale)),
            ContentMarginLeft = (compact ? 8f : 10f) * scale,
            ContentMarginRight = (compact ? 8f : 10f) * scale,
            ContentMarginTop = (compact ? 6f : 8f) * scale,
            ContentMarginBottom = (compact ? 6f : 8f) * scale,
            CornerRadiusTopLeft = Math.Max(2, Mathf.RoundToInt(3f * scale)),
            CornerRadiusTopRight = Math.Max(2, Mathf.RoundToInt(3f * scale)),
            CornerRadiusBottomLeft = Math.Max(2, Mathf.RoundToInt(3f * scale)),
            CornerRadiusBottomRight = Math.Max(2, Mathf.RoundToInt(3f * scale)),
        };
        AddThemeStyleboxOverride("panel", panelStyle);

        int titleFont = UiStyle.FontPx(9.5f, scale, 8);
        int bodyFont = UiStyle.FontPx(compact ? 8f : 8.5f, scale, 7);

        _titleLabel.AddThemeFontSizeOverride("font_size", titleFont);
        _titleLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);

        _keyClickCheck.AddThemeFontSizeOverride("font_size", bodyFont);
        _keyClickCheck.AddThemeColorOverride("font_color", UiStyle.TextPrimary);

        StyleSmallButton(_headerCloseBtn, bodyFont, scale, 22f);
        StyleSmallButton(_compactCloseBtn, bodyFont, scale, 22f);

        _musicBoxRow.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(4f * scale)));
        _musicPrefixLabel.AddThemeFontSizeOverride("font_size", bodyFont);
        _musicPrefixLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        _musicTitleLabel.AddThemeFontSizeOverride("font_size", bodyFont);
        _musicTitleLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        _musicTitleLabel.CustomMinimumSize = new Vector2(118f * scale, 0);
        StyleSmallButton(_musicPrevBtn, bodyFont, scale, 22f);
        StyleSmallButton(_musicNextBtn, bodyFont, scale, 22f);
        StyleSmallButton(_musicActionBtn, bodyFont, scale, 78f);

        float nameW = (compact ? 42f : 44f) * scale;
        float sliderW = (compact ? 92f : 120f) * scale;
        float valW = (compact ? 34f : 36f) * scale;

        foreach (var row in _rows)
        {
            row.NameLabel.AddThemeFontSizeOverride("font_size", bodyFont);
            row.NameLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            row.NameLabel.CustomMinimumSize = new Vector2(nameW, 0);

            StyleSmallButton(row.MuteButton, bodyFont, scale, 26f);

            row.Slider.CustomMinimumSize = new Vector2(sliderW, 18f * scale);

            row.ValueLabel.AddThemeFontSizeOverride("font_size", bodyFont);
            row.ValueLabel.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
            row.ValueLabel.CustomMinimumSize = new Vector2(valW, 0);
        }
        ApplyMixerScale(scale, compact, bodyFont);

        ResetSize();
    }

    public void SyncMusicBox(bool companionUnlocked, IReadOnlyCollection<string> unlockedTrackIds, string? selectedTrackId, double currentCoins)
    {
        if (!_layoutBuilt) return;
        _musicUnlocked = companionUnlocked;
        _unlockedTrackIds = unlockedTrackIds ?? Array.Empty<string>();
        _selectedTrackId = selectedTrackId;
        _currentCoins = currentCoins;

        _musicBoxRow.Visible = companionUnlocked;
        if (!companionUnlocked) return;

        int totalSlots = 1 + MusicBoxCatalog.All.Length;
        _musicCursor = ((_musicCursor % totalSlots) + totalSlots) % totalSlots;
        RefreshMusicBoxLabels();
    }

    public void SnapMusicCursorToSelected(string? selectedTrackId)
    {
        if (string.IsNullOrWhiteSpace(selectedTrackId))
        {
            _musicCursor = 0;
            return;
        }
        for (int i = 0; i < MusicBoxCatalog.All.Length; i++)
        {
            if (string.Equals(MusicBoxCatalog.All[i].Id, selectedTrackId, StringComparison.Ordinal))
            {
                _musicCursor = i + 1;
                return;
            }
        }
        _musicCursor = 0;
    }

    private void StepMusicCursor(int delta)
    {
        int totalSlots = 1 + MusicBoxCatalog.All.Length;
        _musicCursor = ((_musicCursor + delta) % totalSlots + totalSlots) % totalSlots;
        if (_musicCursor == 0)
        {
            MusicTrackSelected?.Invoke(null);
        }
        else
        {
            var track = MusicBoxCatalog.All[_musicCursor - 1];
            if (_unlockedTrackIds.Contains(track.Id))
                MusicTrackSelected?.Invoke(track.Id);
        }
        RefreshMusicBoxLabels();
    }

    private void OnMusicActionPressed()
    {
        if (!_musicUnlocked) return;
        if (_musicCursor == 0)
        {
            MusicTrackSelected?.Invoke(null);
            return;
        }
        var track = MusicBoxCatalog.All[_musicCursor - 1];
        if (_unlockedTrackIds.Contains(track.Id))
            MusicTrackSelected?.Invoke(track.Id);
        else
            MusicTrackPurchaseRequested?.Invoke(track.Id);
    }

    private void RefreshMusicBoxLabels()
    {
        if (_musicCursor == 0)
        {
            _musicTitleLabel.Text = "기본 구간 BGM";
            bool isSelected = string.IsNullOrWhiteSpace(_selectedTrackId);
            _musicActionBtn.Text = isSelected ? "재생 중" : "재생";
            _musicActionBtn.Disabled = isSelected;
            return;
        }

        var track = MusicBoxCatalog.All[_musicCursor - 1];
        bool owned = _unlockedTrackIds.Contains(track.Id);
        bool playing = string.Equals(_selectedTrackId, track.Id, StringComparison.Ordinal);
        _musicTitleLabel.Text = owned ? track.Title : $"[잠금] {track.Title}";

        if (owned)
        {
            _musicActionBtn.Text = playing ? "재생 중" : "재생";
            _musicActionBtn.Disabled = playing;
        }
        else
        {
            long rem = Math.Max(0L, (long)Math.Floor(_currentCoins) - track.CoinCost);
            bool canAfford = _currentCoins + 1e-9 >= track.CoinCost;
            _musicActionBtn.Text = canAfford
                ? $"구매 {track.CoinCost:N0}G (잔 {rem:N0})"
                : $"필요 {track.CoinCost:N0}G";
            _musicActionBtn.Disabled = !canAfford;
        }
    }

    private static void StyleSmallButton(Button btn, int fontSize, float scale, float minWidthDp)
    {
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        btn.AddThemeColorOverride("font_hover_color", UiStyle.BrassBright);
        btn.CustomMinimumSize = new Vector2(minWidthDp * scale, 20f * scale);

        var normal = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.20f, 0.25f, 0.95f),
            BorderColor = new Color(0.45f, 0.38f, 0.24f, 0.85f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 4f * scale,
            ContentMarginRight = 4f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        var hover = new StyleBoxFlat
        {
            BgColor = new Color(0.24f, 0.28f, 0.34f, 0.98f),
            BorderColor = UiStyle.BrassBright,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 4f * scale,
            ContentMarginRight = 4f * scale,
            ContentMarginTop = 2f * scale,
            ContentMarginBottom = 2f * scale,
        };
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
    }

    private void OnSliderValueChanged(AudioChannel channel, float percent)
    {
        if (_suppressSignals) return;
        int pct = Mathf.RoundToInt(percent);
        float linear = AudioMath.PercentToLinear(pct);
        _current = AudioMath.WithVolume(_current, channel, linear);

        foreach (var row in _rows)
        {
            if (row.Channel != channel) continue;
            bool muted = AudioMath.IsMuted(_current, channel);
            row.ValueLabel.Text = $"{pct}%";
            row.MuteButton.Text = (muted || pct == 0) ? "🔇" : "🔊";
        }

        SettingsPreviewed?.Invoke(_current);
        // 드래그 없이 클릭 점프한 경우에도 저장되도록 보장
        if (!IsDragging)
            SettingsCommitted?.Invoke(_current);
    }

    private void OnMuteToggled(AudioChannel channel, bool muted)
    {
        if (_suppressSignals) return;
        _current = AudioMath.WithMuted(_current, channel, muted);

        foreach (var row in _rows)
        {
            if (row.Channel != channel) continue;
            int pct = AudioMath.LinearToPercent(AudioMath.GetVolume(_current, channel));
            row.MuteButton.Text = (muted || pct == 0) ? "🔇" : "🔊";
        }

        SettingsCommitted?.Invoke(_current);
    }

    private void OnKeyClickToggled(bool enabled)
    {
        if (_suppressSignals) return;
        _current = _current with { KeyClickSfx = enabled };
        SettingsCommitted?.Invoke(_current);
    }
}
