using System;
using DesktopRail.Core;
using DesktopRail.Core.Audio;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 동반자 v2 단위 ②: 사운드 패널의 [설비 환경음 믹서 ▾] 접이식 5채널 슬라이더와 [기상 빗소리 연동] 체크(COMPANION_V2_TECH 2.4절).
/// 슬라이더는 다른 채널과 같게 드래그 중 SettingsPreviewed로 바로 들리고, 놓을 때 SettingsCommitted로 저장한다.
/// </summary>
public partial class SoundPanel
{
    private sealed class LayerRow
    {
        public required AsmrLayerChannel Layer;
        public required HBoxContainer Container;
        public required Label NameLabel;
        public required HSlider Slider;
        public required Label ValueLabel;
    }

    private Button _mixerToggleBtn = null!;
    private VBoxContainer _mixerBox = null!;
    private CheckBox _rainLinkCheck = null!;
    private LayerRow[] _layerRows = Array.Empty<LayerRow>();
    private bool _mixerExpanded;

    /// <summary>믹서 펼침 여부(개발 캡처에서 펼친 상태로 열 때 쓴다).</summary>
    public void SetMixerExpanded(bool expanded)
    {
        _mixerExpanded = expanded;
        if (!_layoutBuilt) return;
        RefreshMixerToggle();
    }

    private void BuildAsmrMixer()
    {
        _mixerToggleBtn = new Button { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left };
        _mixerToggleBtn.Pressed += () => SetMixerExpanded(!_mixerExpanded);
        _rootBox.AddChild(_mixerToggleBtn);

        _mixerBox = new VBoxContainer { Name = "AsmrMixer", Visible = false };
        _rootBox.AddChild(_mixerBox);

        (AsmrLayerChannel Layer, string Name)[] layers =
        {
            (AsmrLayerChannel.Rail, "레일"),
            (AsmrLayerChannel.Rain, "빗소리"),
            (AsmrLayerChannel.Firebox, "화실"),
            (AsmrLayerChannel.Clocktower, "시계탑"),
            (AsmrLayerChannel.NightWind, "밤바람"),
        };
        _layerRows = new LayerRow[layers.Length];
        for (int i = 0; i < layers.Length; i++)
            _layerRows[i] = CreateLayerRow(layers[i].Layer, layers[i].Name);

        _rainLinkCheck = new CheckBox { Text = "기상 빗소리 연동", FocusMode = FocusModeEnum.None };
        _rainLinkCheck.Toggled += OnRainLinkToggled;
        _mixerBox.AddChild(_rainLinkCheck);

        RefreshMixerToggle();
    }

    private LayerRow CreateLayerRow(AsmrLayerChannel layer, string label)
    {
        var rowBox = new HBoxContainer { Name = $"Layer_{layer}" };
        _mixerBox.AddChild(rowBox);
        var nameLbl = new Label { Text = label, VerticalAlignment = VerticalAlignment.Center };
        rowBox.AddChild(nameLbl);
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
        slider.ValueChanged += val => OnLayerSliderChanged(layer, (float)val);
        rowBox.AddChild(slider);
        var valLbl = new Label { Text = "0%", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        rowBox.AddChild(valLbl);
        return new LayerRow { Layer = layer, Container = rowBox, NameLabel = nameLbl, Slider = slider, ValueLabel = valLbl };
    }

    private void RefreshMixerToggle()
    {
        _mixerToggleBtn.Text = _mixerExpanded ? "설비 환경음 믹서 ▴" : "설비 환경음 믹서 ▾";
        _mixerBox.Visible = _mixerExpanded;
    }

    private void SyncMixerFromSettings()
    {
        foreach (var row in _layerRows)
        {
            int pct = AudioMath.LinearToPercent(AudioMath.GetLayerVolume(_current, row.Layer));
            row.Slider.Value = pct;
            row.ValueLabel.Text = $"{pct}%";
        }
        _rainLinkCheck.ButtonPressed = _current.AsmrRainWeatherLink;
    }

    private void ApplyMixerScale(float scale, bool compact, int bodyFont)
    {
        StyleSmallButton(_mixerToggleBtn, bodyFont, scale, 120f);
        _mixerToggleBtn.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        _mixerBox.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        _rainLinkCheck.AddThemeFontSizeOverride("font_size", bodyFont);
        _rainLinkCheck.AddThemeColorOverride("font_color", UiStyle.TextPrimary);

        float nameW = 44f * scale;
        float sliderW = (compact ? 120f : 150f) * scale;
        float valW = 36f * scale;
        foreach (var row in _layerRows)
        {
            row.Container.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(4f * scale)));
            row.NameLabel.AddThemeFontSizeOverride("font_size", bodyFont);
            row.NameLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
            row.NameLabel.CustomMinimumSize = new Vector2(nameW, 0);
            row.Slider.CustomMinimumSize = new Vector2(sliderW, 18f * scale);
            row.ValueLabel.AddThemeFontSizeOverride("font_size", bodyFont);
            row.ValueLabel.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
            row.ValueLabel.CustomMinimumSize = new Vector2(valW, 0);
        }
    }

    private void OnLayerSliderChanged(AsmrLayerChannel layer, float percent)
    {
        if (_suppressSignals) return;
        int pct = Mathf.RoundToInt(percent);
        _current = AudioMath.WithLayerVolume(_current, layer, AudioMath.PercentToLinear(pct));
        foreach (var row in _layerRows)
            if (row.Layer == layer) row.ValueLabel.Text = $"{pct}%";

        SettingsPreviewed?.Invoke(_current);
        if (!IsDragging)
            SettingsCommitted?.Invoke(_current);
    }

    private void OnRainLinkToggled(bool enabled)
    {
        if (_suppressSignals) return;
        _current = _current with { AsmrRainWeatherLink = enabled };
        SettingsCommitted?.Invoke(_current);
    }
}
