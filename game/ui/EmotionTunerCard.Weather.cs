using System;
using System.Collections.Generic;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>기상 조율기 탭 한 모듈의 표시 상태.</summary>
public sealed record WeatherTunerModuleView(WeatherTunerModule Module, bool Unlocked);

/// <summary>
/// 기상 조율기 탭 표시 상태(COMPANION_V2_TECH 2.3절). Available=false(「기쁨」 해금 전)면 탭 줄 자체를 숨긴다.
/// </summary>
public sealed record WeatherTunerCardState(
    bool Available,
    IReadOnlyList<WeatherTunerModuleView> Modules,
    double Gears,
    double FuelRatio,
    bool IsRunning,
    bool InGarage,
    WeatherKind? WarmupKind,
    double WarmupRemainingSec,
    WeatherKind? ActiveTunedKind,
    double ActiveRemainingSec);

/// <summary>
/// 감정 조율 카드의 [감정 조율 | 기상 조율] 탭(동반자 v2 단위 ②).
/// 기상 탭: 모듈 3종 해금(20/25/30톱니)·가동(정비 10톱니 + 연료 80%) 버튼, 예열 카운트다운, 열린 조율 기상 표시.
/// </summary>
public partial class EmotionTunerCard
{
    public event Action<WeatherKind>? WeatherUnlockRequested;
    public event Action<WeatherKind>? WeatherStartRequested;

    private HBoxContainer? _tabRow;
    private Button? _emotionTabBtn;
    private Button? _weatherTabBtn;
    private ScrollContainer? _weatherScroll;
    private VBoxContainer? _weatherBox;
    private Label? _weatherStatus;
    private Label? _weatherHint;
    private readonly List<(HBoxContainer Row, Label Name, Button Btn, WeatherKind Kind)> _moduleRows = new();

    private bool _weatherTabActive;
    private WeatherTunerCardState? _weatherState;

    /// <summary>지금 카드가 기상 조율 탭을 보여 주는지.</summary>
    public bool IsWeatherTabActive => _weatherTabActive && (_weatherState?.Available ?? false);

    /// <summary>UpdateState 직전에 호출해 기상 탭 상태를 넘긴다. null이면 탭을 숨긴다.</summary>
    public void SetWeatherState(WeatherTunerCardState? state) => _weatherState = state;

    /// <summary>개발 캡처용: 기상 탭을 바로 연다.</summary>
    public void SelectWeatherTab(bool weather) => _weatherTabActive = weather;

    private void ReadyWeatherTab()
    {
        _tabRow = GetNodeOrNull<HBoxContainer>("CardPanel/VBox/TabRow");
        _emotionTabBtn = GetNodeOrNull<Button>("CardPanel/VBox/TabRow/EmotionTab");
        _weatherTabBtn = GetNodeOrNull<Button>("CardPanel/VBox/TabRow/WeatherTab");
        if (_emotionTabBtn is not null) { _emotionTabBtn.Pressed += OnEmotionTabPressed; _emotionTabBtn.GuiInput += OnPassthroughGuiInput; }
        if (_weatherTabBtn is not null) { _weatherTabBtn.Pressed += OnWeatherTabPressed; _weatherTabBtn.GuiInput += OnPassthroughGuiInput; }
        if (_vbox is null) return;

        _weatherScroll = new ScrollContainer
        {
            Visible = false,
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _weatherScroll.GuiInput += OnPassthroughGuiInput;
        _weatherBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var module in WeatherTunerCatalog.All)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var name = new Label
            {
                Text = module.DisplayName,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Pass,
                ClipText = true,
            };
            var btn = new Button { FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Stop };
            var kind = module.Kind;
            btn.Pressed += () => OnModulePressed(kind);
            btn.GuiInput += OnPassthroughGuiInput;
            row.AddChild(name);
            row.AddChild(btn);
            _weatherBox.AddChild(row);
            _moduleRows.Add((row, name, btn, kind));
        }
        _weatherStatus = new Label { MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _weatherHint = new Label { MouseFilter = MouseFilterEnum.Ignore, ClipText = true };
        _weatherBox.AddChild(_weatherStatus);
        _weatherBox.AddChild(_weatherHint);
        _weatherScroll.AddChild(_weatherBox);
        _vbox.AddChild(_weatherScroll);
        _vbox.MoveChild(_weatherScroll, (_tabRow?.GetIndex() ?? 0) + 1);
    }

    private void ExitWeatherTab()
    {
        if (_emotionTabBtn is not null) { _emotionTabBtn.Pressed -= OnEmotionTabPressed; _emotionTabBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_weatherTabBtn is not null) { _weatherTabBtn.Pressed -= OnWeatherTabPressed; _weatherTabBtn.GuiInput -= OnPassthroughGuiInput; }
        if (_weatherScroll is not null) _weatherScroll.GuiInput -= OnPassthroughGuiInput;
        foreach (var r in _moduleRows) r.Btn.GuiInput -= OnPassthroughGuiInput;
        _moduleRows.Clear();
    }

    private void ApplyWeatherScale(float scale)
    {
        _tabRow?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        foreach (var tab in new[] { _emotionTabBtn, _weatherTabBtn })
        {
            if (tab is null) continue;
            tab.CustomMinimumSize = new Vector2(0f, Mathf.Round(22f * scale));
            tab.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, scale, 8));
            tab.AddThemeStyleboxOverride("hover", _btnHighlightStyle);
            tab.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
        _weatherBox?.AddThemeConstantOverride("separation", Math.Max(2, Mathf.RoundToInt(4f * scale)));
        _weatherStatus?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.2f, scale, 8));
        _weatherHint?.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9f, scale, 8));
        int rowFs = UiStyle.FontPx(9.2f, scale, 8);
        foreach (var r in _moduleRows)
        {
            r.Row.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * scale)));
            r.Name.AddThemeFontSizeOverride("font_size", rowFs);
            r.Btn.CustomMinimumSize = new Vector2(Mathf.Round(84f * scale), Mathf.Round(22f * scale));
            r.Btn.AddThemeFontSizeOverride("font_size", rowFs);
            r.Btn.AddThemeStyleboxOverride("hover", _btnHighlightStyle);
            r.Btn.AddThemeStyleboxOverride("pressed", _btnHighlightStyle);
        }
    }

    /// <summary>탭 줄을 갱신하고, 기상 탭을 그려야 하면 true(감정 조율 내용은 숨긴다).</summary>
    private bool UpdateTabs(EmotionTunerPhase phase)
    {
        bool available = _weatherState?.Available ?? false;
        // 감정 조율 장치가 더 보여 줄 것이 없으면(마지막 구간 이후 등) 기상 탭만 쓴다.
        if (available && phase == EmotionTunerPhase.None) _weatherTabActive = true;
        bool weather = available && _weatherTabActive;

        if (_tabRow is not null) _tabRow.Visible = available;
        if (available)
        {
            StyleTab(_emotionTabBtn, !weather, phase != EmotionTunerPhase.None);
            StyleTab(_weatherTabBtn, weather, true);
        }

        if (_headerRow is not null) _headerRow.Visible = !weather;
        if (_weatherScroll is not null) _weatherScroll.Visible = weather;
        if (weather)
        {
            if (_rowsVBox is not null) _rowsVBox.Visible = false;
            if (_completedL1 is not null) _completedL1.Visible = false;
            if (_completedL2 is not null) _completedL2.Visible = false;
            if (_noteLabel is not null) _noteLabel.Visible = false;
            if (_actionBtn is not null) _actionBtn.Visible = false;
        }
        else if (_actionBtn is not null)
        {
            _actionBtn.Visible = true;
        }
        return weather;
    }

    private void StyleTab(Button? tab, bool active, bool enabled)
    {
        if (tab is null) return;
        tab.Disabled = !enabled;
        tab.AddThemeStyleboxOverride("normal", active ? _btnHighlightStyle : _btnDisabledStyle);
        tab.AddThemeColorOverride("font_color", active ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextSecondary);
    }

    private void UpdateWeatherContent(double now)
    {
        if (_weatherState is not { } ws) return;
        bool warming = ws.WarmupKind is not null;
        bool canAffordStart = ws.Gears + 1e-9 >= WeatherTunerCatalog.MaintenanceGears;
        bool fuelOk = ws.FuelRatio + 1e-9 >= WeatherTunerCatalog.FuelRatio;

        foreach (var r in _moduleRows)
        {
            var view = FindModuleView(ws, r.Kind);
            if (view is null) { r.Row.Visible = false; continue; }
            r.Row.Visible = true;
            var m = view.Module;
            string tip = $"{m.DisplayName} — 기상: {m.WeatherName}";
            r.Name.Text = m.DisplayName;
            r.Name.TooltipText = tip;
            r.Name.AddThemeColorOverride("font_color", view.Unlocked ? UiStyle.TextPrimary : UiStyle.TextSecondary);
            r.Btn.TooltipText = tip;

            string label;
            bool enabled;
            if (!view.Unlocked)
            {
                label = $"해금 {m.UnlockGears:0}톱니";
                enabled = !ws.InGarage && ws.Gears + 1e-9 >= m.UnlockGears;
            }
            else if (ws.WarmupKind == r.Kind)
            {
                label = "예열 중";
                enabled = false;
            }
            else
            {
                label = "가동";
                enabled = !ws.InGarage && !warming && ws.IsRunning && canAffordStart && fuelOk;
            }
            r.Btn.Text = label;
            r.Btn.Disabled = !enabled;
            r.Btn.AddThemeStyleboxOverride("normal", enabled ? _btnNormalStyle : _btnDisabledStyle);
            r.Btn.AddThemeColorOverride("font_color", enabled ? UiStyle.TextPrimary : UiStyle.TextMuted);
        }

        Color glow = new(1.0f, 0.74f, 0.36f);
        if (_weatherStatus is not null)
        {
            if (ws.WarmupKind is { } wk)
            {
                string name = WeatherTunerCatalog.FindByKind(wk)?.WeatherName ?? "";
                int sec = (int)Math.Ceiling(Math.Max(0.0, ws.WarmupRemainingSec));
                float blink = 0.6f + 0.4f * MathF.Sin((float)now * 5f);
                _weatherStatus.Text = $"과부하 예열 중 — {sec}초 뒤 냉각 정차, 「{name}」{SubjectParticle(name)} 열립니다";
                _weatherStatus.AddThemeColorOverride("font_color", glow * new Color(1f, 1f, 1f, blink));
            }
            else if (ws.ActiveTunedKind is { } ak)
            {
                string name = WeatherTunerCatalog.FindByKind(ak)?.WeatherName ?? "";
                int min = (int)Math.Ceiling(Math.Max(0.0, ws.ActiveRemainingSec) / 60.0);
                _weatherStatus.Text = $"열린 기상: 「{name}」 · 남은 {min}분";
                _weatherStatus.AddThemeColorOverride("font_color", UiStyle.SuccessMint);
            }
            else
            {
                _weatherStatus.Text = $"가동 비용: 정비 {WeatherTunerCatalog.MaintenanceGears:0}톱니 + 탱크 연료 {WeatherTunerCatalog.FuelRatio:P0}";
                _weatherStatus.AddThemeColorOverride("font_color", UiStyle.TextSecondary);
            }
        }

        if (_weatherHint is not null)
        {
            string? hint = ws.InGarage ? "차고 정차 중에는 다룰 수 없습니다"
                : warming ? null
                : !ws.IsRunning ? "주행 중에만 가동할 수 있습니다"
                : !fuelOk ? $"연료 {ws.FuelRatio:P0} — {WeatherTunerCatalog.FuelRatio:P0} 이상 필요"
                : !canAffordStart ? $"톱니 {ws.Gears:0} — 정비에 {WeatherTunerCatalog.MaintenanceGears:0} 필요"
                : null;
            _weatherHint.Visible = hint is not null;
            if (hint is not null)
            {
                _weatherHint.Text = hint;
                _weatherHint.AddThemeColorOverride("font_color", UiStyle.TextMuted);
            }
        }
    }

    /// <summary>받침 유무로 주격 조사 이/가를 고른다(한글 음절이 아니면 "이(가)").</summary>
    internal static string SubjectParticle(string word)
    {
        if (string.IsNullOrEmpty(word)) return "이";
        char last = word[^1];
        if (last < '가' || last > '힣') return "이(가)";
        return (last - '가') % 28 == 0 ? "가" : "이";
    }

    private static WeatherTunerModuleView? FindModuleView(WeatherTunerCardState ws, WeatherKind kind)
    {
        foreach (var v in ws.Modules)
            if (v.Module.Kind == kind) return v;
        return null;
    }

    private void OnModulePressed(WeatherKind kind)
    {
        if (_weatherState is not { } ws || FindModuleView(ws, kind) is not { } view) return;
        if (view.Unlocked) WeatherStartRequested?.Invoke(kind);
        else WeatherUnlockRequested?.Invoke(kind);
    }

    private void OnEmotionTabPressed() => _weatherTabActive = false;

    private void OnWeatherTabPressed() => _weatherTabActive = true;
}
