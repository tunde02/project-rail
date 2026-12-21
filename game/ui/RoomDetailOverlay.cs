using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 객실 클릭(외부 열차 칸 · 구역 상세 패널) 시 열리는 별개의 16:9 객실 내부 확대 UI (1차 MVP).
/// v2 무인 단면 풀컷(res://assets/art/interior/interior_*_v2.png)을 크게 보여 주며,
/// 구역 전환(탭·◀/▶)·상태 요약·닫기(버튼·Esc·바깥 클릭)만 먼저 검증한다.
/// 추후 인물·소품 스프라이트 및 호버 하이라이트 상호작용을 이 장면 위에 올린다.
/// </summary>
public partial class RoomDetailOverlay : Control
{
    public event Action? CloseRequested;
    public event Action<ZoneType>? ZoneChanged;

    private static readonly ZoneType[] OrderedZones =
    {
        ZoneType.Workshop,
        ZoneType.Inn,
        ZoneType.Fuel,
        ZoneType.Engine,
    };

    private ColorRect? _backdrop;
    private ColorRect? _dimRect;
    private PanelContainer? _card;
    private MarginContainer? _margin;
    private VBoxContainer? _vbox;
    private Label? _titleLabel;
    private HBoxContainer? _zoneButtonsBox;
    private Button? _prevBtn;
    private Button? _nextBtn;
    private Button? _closeBtn;
    private PanelContainer? _artFrame;
    private TextureRect? _artRect;
    private Label? _infoLabel;
    private Label? _hintLabel;

    private readonly Dictionary<ZoneType, Button> _zoneButtons = new();
    private readonly Dictionary<ZoneType, Action> _zoneHandlers = new();

    private StyleBoxFlat? _cardStyle;
    private StyleBoxFlat? _frameStyle;
    private StyleBoxFlat? _btnStyle;
    private StyleBoxFlat? _btnHoverStyle;
    private StyleBoxFlat? _zoneActiveStyle;
    private StyleBoxFlat? _zoneNormalStyle;

    private ZoneType _currentZone = ZoneType.Workshop;
    private bool _isOpen;
    private bool _wired;
    private float _lastScale = -1f;

    public bool IsOpen => _isOpen;
    public ZoneType CurrentZone => _currentZone;

    public override void _Ready()
    {
        _backdrop = GetNodeOrNull<ColorRect>("Backdrop");
        _dimRect = GetNodeOrNull<ColorRect>("DimRect");
        _card = GetNodeOrNull<PanelContainer>("Card");
        _margin = GetNodeOrNull<MarginContainer>("Card/Margin");
        _vbox = GetNodeOrNull<VBoxContainer>("Card/Margin/VBox");
        _titleLabel = GetNodeOrNull<Label>("Card/Margin/VBox/HeaderRow/TitleLabel");
        _zoneButtonsBox = GetNodeOrNull<HBoxContainer>("Card/Margin/VBox/HeaderRow/ZoneButtons");
        _prevBtn = GetNodeOrNull<Button>("Card/Margin/VBox/HeaderRow/PrevButton");
        _nextBtn = GetNodeOrNull<Button>("Card/Margin/VBox/HeaderRow/NextButton");
        _closeBtn = GetNodeOrNull<Button>("Card/Margin/VBox/HeaderRow/CloseButton");
        _artFrame = GetNodeOrNull<PanelContainer>("Card/Margin/VBox/ArtFrame");
        _artRect = GetNodeOrNull<TextureRect>("Card/Margin/VBox/ArtFrame/ArtRect");
        _infoLabel = GetNodeOrNull<Label>("Card/Margin/VBox/FooterRow/InfoLabel");
        _hintLabel = GetNodeOrNull<Label>("Card/Margin/VBox/FooterRow/HintLabel");

        if (!_wired)
        {
            _wired = true;
            BuildZoneButtons();
            if (_backdrop is not null) _backdrop.GuiInput += OnBackdropGuiInput;
            if (_prevBtn is not null) _prevBtn.Pressed += OnPrevPressed;
            if (_nextBtn is not null) _nextBtn.Pressed += OnNextPressed;
            if (_closeBtn is not null) _closeBtn.Pressed += OnClosePressed;
        }
        Visible = _isOpen;
    }

    public override void _ExitTree()
    {
        if (_backdrop is not null) _backdrop.GuiInput -= OnBackdropGuiInput;
        if (_prevBtn is not null) _prevBtn.Pressed -= OnPrevPressed;
        if (_nextBtn is not null) _nextBtn.Pressed -= OnNextPressed;
        if (_closeBtn is not null) _closeBtn.Pressed -= OnClosePressed;
        foreach (var kv in _zoneHandlers)
        {
            if (_zoneButtons.TryGetValue(kv.Key, out var btn))
                btn.Pressed -= kv.Value;
        }
        _zoneHandlers.Clear();
        DisposeStyles();
    }

    private void DisposeStyles()
    {
        _cardStyle?.Dispose(); _cardStyle = null;
        _frameStyle?.Dispose(); _frameStyle = null;
        _btnStyle?.Dispose(); _btnStyle = null;
        _btnHoverStyle?.Dispose(); _btnHoverStyle = null;
        _zoneActiveStyle?.Dispose(); _zoneActiveStyle = null;
        _zoneNormalStyle?.Dispose(); _zoneNormalStyle = null;
    }

    private void BuildZoneButtons()
    {
        if (_zoneButtonsBox is null) return;
        foreach (var z in OrderedZones)
        {
            var btn = new Button
            {
                Text = z switch
                {
                    ZoneType.Workshop => "공방",
                    ZoneType.Inn => "여관",
                    ZoneType.Fuel => "연료",
                    ZoneType.Engine => "기관",
                    _ => TrainSkin.Active[z].Name,
                },
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            ZoneType captured = z;
            Action handler = () => SelectZone(captured);
            btn.Pressed += handler;
            _zoneButtonsBox.AddChild(btn);
            _zoneButtons[z] = btn;
            _zoneHandlers[z] = handler;
        }
    }

    public void Open(ZoneType zone)
    {
        _currentZone = zone;
        _isOpen = true;
        Visible = true;
        ApplyZoneArt();
    }

    public void Close()
    {
        _isOpen = false;
        Visible = false;
    }

    public void SelectZone(ZoneType zone)
    {
        if (_currentZone == zone) return;
        _currentZone = zone;
        ApplyZoneArt();
        ZoneChanged?.Invoke(zone);
    }

    private void ApplyZoneArt()
    {
        if (_artRect is null) return;
        _artRect.Texture = ArtAssets.LoadInteriorDetail(_currentZone);
        _artRect.TextureFilter = TextureFilterEnum.Linear;
    }

    private void OnPrevPressed()
    {
        int idx = Array.IndexOf(OrderedZones, _currentZone);
        int next = (idx - 1 + OrderedZones.Length) % OrderedZones.Length;
        SelectZone(OrderedZones[next]);
    }

    private void OnNextPressed()
    {
        int idx = Array.IndexOf(OrderedZones, _currentZone);
        int next = (idx + 1) % OrderedZones.Length;
        SelectZone(OrderedZones[next]);
    }

    private void OnClosePressed() => CloseRequested?.Invoke();

    private void OnBackdropGuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            CloseRequested?.Invoke();
            AcceptEvent();
        }
    }

    public void UpdateState(Vector2 overlayPos, Vector2 overlaySize, float visibleWorldHeight, float scale, TrainSimulation sim)
    {
        if (!_isOpen)
        {
            Visible = false;
            return;
        }

        Visible = true;
        Position = overlayPos;
        Size = overlaySize;

        // 실제 게임 화면(visibleWorldHeight)만 어둡게 덮어, 일반 뷰/낮은 확장 뷰에서
        // 바깥 투명 바탕화면 영역에 어두운 사각형이 뜨지 않게 한다.
        if (_dimRect is not null)
        {
            float clampedH = Mathf.Clamp(visibleWorldHeight, 0f, overlaySize.Y);
            _dimRect.Position = new Vector2(0f, overlaySize.Y - clampedH);
            _dimRect.Size = new Vector2(overlaySize.X, clampedH);
            _dimRect.Visible = clampedH > 1f;
        }

        if (Mathf.Abs(scale - _lastScale) > 0.01f)
        {
            _lastScale = scale;
            ApplyTheme(scale);
        }

        var look = TrainSkin.Active[_currentZone];
        var zs = sim.ZoneOf(_currentZone);

        if (_titleLabel is not null)
        {
            _titleLabel.Text = _currentZone == ZoneType.Engine
                ? $"{look.Name}  Lv.{zs.Level}"
                : $"{look.Name}  Lv.{zs.Level} · 선실 {zs.Cabins}";
        }

        // 활성 구역 버튼 강조
        foreach (var kv in _zoneButtons)
        {
            bool active = kv.Key == _currentZone;
            var btn = kv.Value;
            if (_zoneActiveStyle is not null && _zoneNormalStyle is not null)
            {
                btn.AddThemeStyleboxOverride("normal", active ? _zoneActiveStyle : _zoneNormalStyle);
                btn.AddThemeStyleboxOverride("hover", _btnHoverStyle ?? (active ? _zoneActiveStyle : _zoneNormalStyle));
                btn.AddThemeStyleboxOverride("pressed", _zoneActiveStyle);
            }
            btn.AddThemeColorOverride("font_color", active ? UiStyle.BrassBright : UiStyle.TextPrimary);
        }

        if (_infoLabel is not null)
        {
            int crewCount = 0;
            string? firstCrew = null;
            for (int i = 0; i < sim.Crew.Count; i++)
            {
                if (sim.Crew[i].AssignedZone == _currentZone)
                {
                    firstCrew ??= sim.Crew[i].Name;
                    crewCount++;
                }
            }
            string crewPart = crewCount == 0
                ? "배정 승무원 없음"
                : crewCount == 1
                    ? $"★ {firstCrew} (+{Mathf.RoundToInt((float)((zs.CrewMultiplier - 1.0) * 100.0))}%)"
                    : $"★ {firstCrew} 외 {crewCount - 1} (+{Mathf.RoundToInt((float)((zs.CrewMultiplier - 1.0) * 100.0))}%)";

            string metricPart = _currentZone switch
            {
                ZoneType.Workshop => $"톱니 {sim.CurrentGearProdPerMin:0.00}/분 · 창고 {sim.Gears:0}/{sim.GearStorageCapacity:0}",
                ZoneType.Inn => $"예상 수입 {sim.BaseCoinIncomePerMin():0.0}G/분 (정차 보너스 포함)",
                ZoneType.Fuel => $"탱크 {sim.TankRatio * 100:0}% ({sim.FuelTank:0}/{sim.TankCapacity:0}) · 생산 {sim.CurrentFuelProdPerMin:0.0}/분",
                ZoneType.Engine => $"주행 속도 ×{sim.CurrentSpeedMultiplier:0.00} · 소모 {sim.CurrentFuelBurnPerMin:0.0}/분",
                _ => string.Empty,
            };
            _infoLabel.Text = $"{crewPart}   |   {metricPart}";
        }

        // 카드 크기 계산: 가능한 한 16:9 비율로 시원하게 표시하되 창 밖으로 넘치지 않게 클램프
        if (_card is not null && _artFrame is not null)
        {
            float marginX = 24f * scale;
            float marginY = 18f * scale;
            float chromeH = 82f * scale;
            float availW = Mathf.Max(320f * scale, overlaySize.X - marginX * 2f);
            float availH = Mathf.Max(180f * scale, overlaySize.Y - marginY * 2f - chromeH);

            float maxArtH = Mathf.Min(availH, 540f * scale);
            float artH = Mathf.Min(maxArtH, (availW - 24f * scale) * 9f / 16f);
            float artW = artH * 16f / 9f;

            _artFrame.CustomMinimumSize = new Vector2(Mathf.Round(artW), Mathf.Round(artH));
            float cardW = Mathf.Round(artW + 24f * scale);
            float cardH = Mathf.Round(artH + chromeH);
            _card.Size = new Vector2(cardW, cardH);
            _card.Position = new Vector2(
                Mathf.Round((overlaySize.X - cardW) * 0.5f),
                Mathf.Round((overlaySize.Y - cardH) * 0.5f));
        }
    }

    private static StyleBoxFlat MakeFlatBox(Color bg, Color border, int borderW, int corner, int padX = 0, int padY = 0)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY,
        };
        sb.SetBorderWidthAll(borderW);
        sb.SetCornerRadiusAll(corner);
        return sb;
    }

    private void ApplyTheme(float scale)
    {
        DisposeStyles();
        int bw = Math.Max(1, Mathf.RoundToInt(scale));
        int padX = Mathf.RoundToInt(8 * scale);
        int padY = Mathf.RoundToInt(3 * scale);

        _cardStyle = MakeFlatBox(new Color(0.08f, 0.07f, 0.12f, 0.97f), UiStyle.BrassBright, Math.Max(2, bw * 2), 4);
        _frameStyle = MakeFlatBox(new Color(0.04f, 0.03f, 0.07f, 1f), UiStyle.BrassDim, bw, 2);
        _btnStyle = MakeFlatBox(new Color(0.16f, 0.14f, 0.22f, 0.96f), UiStyle.Brass, bw, 2, padX, padY);
        _btnHoverStyle = MakeFlatBox(new Color(0.28f, 0.22f, 0.16f, 0.98f), UiStyle.BrassBright, bw, 2, padX, padY);
        _zoneActiveStyle = MakeFlatBox(new Color(0.32f, 0.24f, 0.14f, 0.98f), UiStyle.BrassBright, bw, 2, padX, padY);
        _zoneNormalStyle = MakeFlatBox(new Color(0.14f, 0.12f, 0.20f, 0.94f), UiStyle.BrassDim, bw, 2, padX, padY);

        _card?.AddThemeStyleboxOverride("panel", _cardStyle);
        _artFrame?.AddThemeStyleboxOverride("panel", _frameStyle);

        if (_margin is not null)
        {
            int mx = Mathf.RoundToInt(10 * scale);
            int my = Mathf.RoundToInt(8 * scale);
            _margin.AddThemeConstantOverride("margin_left", mx);
            _margin.AddThemeConstantOverride("margin_right", mx);
            _margin.AddThemeConstantOverride("margin_top", my);
            _margin.AddThemeConstantOverride("margin_bottom", my);
        }
        _vbox?.AddThemeConstantOverride("separation", Mathf.RoundToInt(6 * scale));

        int titleFs = UiStyle.FontPx(13f, scale);
        int bodyFs = UiStyle.FontPx(10f, scale);
        int btnFs = UiStyle.FontPx(9.5f, scale);
        int hintFs = UiStyle.FontPx(9f, scale);

        if (_titleLabel is not null)
        {
            _titleLabel.AddThemeFontSizeOverride("font_size", titleFs);
            _titleLabel.AddThemeColorOverride("font_color", UiStyle.BrassBright);
        }
        if (_infoLabel is not null)
        {
            _infoLabel.AddThemeFontSizeOverride("font_size", bodyFs);
            _infoLabel.AddThemeColorOverride("font_color", UiStyle.TextPrimary);
        }
        if (_hintLabel is not null)
        {
            _hintLabel.AddThemeFontSizeOverride("font_size", hintFs);
            _hintLabel.AddThemeColorOverride("font_color", UiStyle.TextMuted);
        }

        foreach (var btn in _zoneButtons.Values)
            btn.AddThemeFontSizeOverride("font_size", btnFs);

        foreach (var btn in new[] { _prevBtn, _nextBtn, _closeBtn })
        {
            if (btn is null) continue;
            btn.MouseDefaultCursorShape = CursorShape.PointingHand;
            btn.AddThemeFontSizeOverride("font_size", btnFs);
            btn.AddThemeColorOverride("font_color", Colors.White);
            btn.AddThemeStyleboxOverride("normal", _btnStyle);
            btn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            btn.AddThemeStyleboxOverride("pressed", _zoneActiveStyle);
        }
    }
}
