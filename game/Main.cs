using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 2 루트 노드(docs/PHASE2_TECH.md).
/// - 일반 뷰(NormalBar): 기본 불투명(1.0), HUD 바깥에 커서를 올리면 창 전체가 반투명(0.40) + 클릭 투과.
/// - 외부 주행 뷰(ExteriorView): 커서를 올려도 불투명 유지, 우클릭 시 뷰 전용 메뉴, 휠클릭 시 일반 뷰 복귀.
/// - 구역 상세 뷰(InteriorView): 확장 상태에서 4구역 단면 + Pan/Zoom + 업그레이드·칸 증설·연료 구매.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public partial class Main : Node2D
{
    private enum DockState { Collapsed, Docked, Expanded }
    private enum ActiveView { NormalBar, ExteriorView, InteriorView }
    private enum TrayMenuId { ToggleOpen = 1, ExteriorMode, AlwaysOnTop, Autostart, InputLog, Quit }
    private enum ViewMenuId { ToNormal = 1, ToInterior, ToggleSize, ToggleStay, ToggleHud, Collapse }

    private const float DockedHeightRatio = 0.18f;
    private const float ExpandedHeightRatio = 0.55f;
    private const int CollapsedDp = 64;
    private static readonly Vector2 HudDp = new(448, 108);
    private const int MarginDp = 20;
    private const int HandleDp = 22;
    private const int HandleHitDp = 36;
    private const int FontDp = 11;
    private const int AutoHideGap = 2;
    private const float HoverFadeOpacity = 0.40f;

    private const string InstanceMutexName = @"Local\DesktopRail.Phase1";

    private const int BarsPerGroup = 5;
    private const int CompactBarsPerGroup = 3;
    private const int SegmentCount = 10;
    private static readonly float[] BarShape = { 0.72f, 0.90f, 1.00f, 0.90f, 0.72f };
    private readonly float[,] _barDisplay = new float[4, BarsPerGroup];
    private readonly float[,] _barPulse = new float[4, BarsPerGroup];
    private readonly float[,] _barPeak = new float[4, BarsPerGroup];
    private readonly float[,] _barPeakHold = new float[4, BarsPerGroup];
    private readonly Random _rng = new();
    private bool _visualizerActive;

    private static readonly string[] GroupNames = { "연료실", "기관실", "여관", "공방" };
    private static readonly Color[] GroupColors =
    {
        new(0.85f, 0.45f, 0.20f), new(0.85f, 0.70f, 0.30f), new(0.55f, 0.75f, 0.85f), new(0.70f, 0.55f, 0.85f),
    };

    private readonly StrokeCounter _counter = new();
    private readonly BuffSet _buffs = new();
    private readonly TrainSimulation _sim = new();
    private readonly ExteriorView _exterior = new();
    private readonly InteriorView _interior = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private DesktopListener? _listener;
    private string? _listenerError;
    private Mutex? _instanceMutex;

    private DockState _state = DockState.Docked;
    private ActiveView _view = ActiveView.NormalBar;
    private static readonly int[] ExteriorHeightOptions = { 40, 45, 50, 55, 60 };
    private int _exteriorHeightPercent = 40; // 외부 주행 뷰 확장 높이(기본 40%, 5% 간격 최대 60%)
    private bool _hideHudInExterior;
    private bool _alwaysOnTop = true;
    private float _scale = 1f;
    private Vector2I _winSize;
    private float _currentOpacity = 1.0f;

    // UI 히트 영역(창 로컬 좌표)
    private Rect2 _hudRect;
    private Rect2 _handleRect;
    private Rect2 _stayBtnRect;
    private Rect2 _exteriorBtnRect;
    private Rect2 _expandedRect;
    private Rect2 _expandedCloseRect;
    private Rect2 _tabInteriorRect;
    private Rect2 _tabExteriorRect;
    private bool _clickThrough;

    private InputMinuteLog? _log;
    private StatusIndicator? _tray;
    private PopupMenu? _trayMenu;
    private PopupMenu? _trayHeightMenu;
    private PopupMenu? _viewMenu;
    private PopupMenu? _viewHeightMenu;
    private double _redrawTimer;
    private double _simSpeedScale = 1.0;

    private bool _devStrokes;
    private int[] _devTotals = new int[4];
    private double _devTimer;
    private bool _devDiag;
    private bool _devCycle;
    private double _diagTimer, _cycleTimer;

    public override void _Ready()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        if (!userArgs.Contains("--dev-multi") && !AcquireSingleInstance())
        {
            GD.Print("DesktopRail이 이미 실행 중이다. 이 인스턴스는 종료한다.");
            GetTree().Quit();
            return;
        }
        _devStrokes = userArgs.Contains("--dev-strokes");
        _devDiag = userArgs.Contains("--dev-diag");
        _devCycle = userArgs.Contains("--dev-cycle");
        if (userArgs.Contains("--dev-rich")) _sim.GrantResources(50_000, 5_000);
        if (userArgs.Contains("--dev-fast")) _simSpeedScale = 20.0;
        if (userArgs.Contains("--dev-log")) ToggleInputLog();
        if (userArgs.Contains("--dev-steal-raw"))
            GetTree().CreateTimer(5).Timeout += () => { DesktopListener.SimulateForeignRegistration(); GD.Print($"raw input: simulated foreign registration, now {_listener?.Describe()}"); };

        Engine.MaxFps = 30;
        GetViewport().TransparentBg = true;
        TextureFilter = TextureFilterEnum.Nearest;
        GetTree().AutoAcceptQuit = false;
        StartListener();
        SetupMenus();
        ApplyState(DockState.Docked);
        Callable.From(ReleaseStartupFocus).CallDeferred();
    }

    private void ReleaseStartupFocus()
    {
        IntPtr to = WindowStyles.ReleaseForeground(NativeHandle());
        if (_devStrokes)
            GD.Print(to == IntPtr.Zero ? "focus: not taken or not released" : $"focus: released to window 0x{to:X}");
    }

    private bool AcquireSingleInstance()
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool createdNew);
        if (createdNew) return true;
        _instanceMutex.Dispose();
        _instanceMutex = null;
        return false;
    }

    private static IntPtr NativeHandle() =>
        (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);

    private void StartListener()
    {
        _listener = new DesktopListener(_counter);
        try
        {
            _listener.Start();
        }
        catch (Exception e)
        {
            _listenerError = e.Message;
            GD.PushError($"전역 키보드 감지 시작 실패: {e.Message}");
            _listener.Dispose();
            _listener = null;
        }
    }

    public override void _Process(double delta)
    {
        int[] strokes = _counter.Drain();
        double now = _clock.Elapsed.TotalSeconds;
        _buffs.Add(strokes, now);

        double[] mults =
        {
            _buffs[KeyGroup.Fuel].Multiplier(now),
            _buffs[KeyGroup.Engine].Multiplier(now),
            _buffs[KeyGroup.Inn].Multiplier(now),
            _buffs[KeyGroup.Workshop].Multiplier(now),
        };
        _sim.Tick(delta * _simSpeedScale, mults);

        if (_log != null && _log.Add(strokes, DateTime.Now) is { } record)
            AppendLog(record);

        if (_listener?.ConsumeLayoutChanged() == true)
            ApplyState(_state);

        UpdateVisualizer(strokes, now, (float)delta);
        if (_state != DockState.Collapsed)
            _exterior.Update((float)delta, _sim, _scale, new Vector2(_winSize.X, _winSize.Y));

        UpdateHoverOpacityAndClickThrough((float)delta);

        if (_devStrokes) DevPrintStrokes(strokes, delta);
        if (_devDiag && (_diagTimer += delta) >= 3)
        {
            _diagTimer = 0;
            Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
            string levels = string.Join("/", Enumerable.Range(1, 4).Select(g => _buffs[(KeyGroup)g].Level(now).ToString("0.00")));
            GD.Print($"diag t={now:0} state={_state} view={_view} opacity={_currentOpacity:0.00} motion={_sim.MotionState} " +
                     $"coins={_sim.Coins:0} gears={_sim.Gears:0} leg={_sim.LegProgressRatio * 100:0}% " +
                     $"{WindowStyles.Describe(NativeHandle())} clickThrough={_clickThrough} mouseLocal={local} levels={levels} " +
                     $"{_listener?.Describe() ?? "listener=none"}");
        }
        if (_devCycle && (_cycleTimer += delta) >= 4)
        {
            _cycleTimer = 0;
            ApplyState(_state switch { DockState.Docked => DockState.Expanded, DockState.Expanded => DockState.Collapsed, _ => DockState.Docked });
        }

        if (_state != DockState.Collapsed || _visualizerActive)
        {
            _redrawTimer = 0;
            QueueRedraw();
        }
        else if ((_redrawTimer += delta) >= 0.5)
        {
            _redrawTimer = 0;
            QueueRedraw();
        }
    }

    private void UpdateVisualizer(int[] strokes, double now, float dt)
    {
        bool anyActive = false;
        float pulseDecay = Mathf.Exp(-dt * 9.5f);
        float riseRate = 1f - Mathf.Exp(-dt * 32f);
        float fallRate = 1f - Mathf.Exp(-dt * 7.5f);

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            float baseLevel = (float)_buffs[group].Level(now);

            if (strokes[g] > 0)
            {
                float kick = Mathf.Clamp(0.24f + 0.12f * strokes[g], 0.24f, 0.65f);
                int center = _rng.Next(BarsPerGroup);
                for (int b = 0; b < BarsPerGroup; b++)
                {
                    float distWeight = 1f - 0.18f * Math.Abs(b - center);
                    float jitter = 0.75f + (float)_rng.NextDouble() * 0.50f;
                    _barPulse[g, b] = Mathf.Min(1f, _barPulse[g, b] + kick * distWeight * jitter);
                }
            }

            for (int b = 0; b < BarsPerGroup; b++)
            {
                _barPulse[g, b] *= pulseDecay;
                if (_barPulse[g, b] < 0.002f) _barPulse[g, b] = 0f;

                float wave = baseLevel > 0.005f
                    ? (0.045f * baseLevel) * (0.5f + 0.5f * Mathf.Sin((float)(now * (7.0 + b * 1.9 + g * 1.3) + b * 1.4)))
                    : 0f;

                float target = Mathf.Clamp(baseLevel * BarShape[b] + _barPulse[g, b] + wave, 0f, 1f);
                float cur = _barDisplay[g, b];
                cur += (target - cur) * (target > cur ? riseRate : fallRate);
                if (cur < 0.002f && target == 0f) cur = 0f;
                _barDisplay[g, b] = cur;

                if (cur >= _barPeak[g, b])
                {
                    _barPeak[g, b] = cur;
                    _barPeakHold[g, b] = 0.22f;
                }
                else if (_barPeakHold[g, b] > 0f)
                {
                    _barPeakHold[g, b] -= dt;
                }
                else
                {
                    _barPeak[g, b] = Mathf.Max(cur, _barPeak[g, b] - dt * 0.9f);
                    if (_barPeak[g, b] < 0.002f) _barPeak[g, b] = 0f;
                }

                if (baseLevel > 0.001f || cur > 0.002f || _barPeak[g, b] > 0.002f || _barPulse[g, b] > 0.002f)
                    anyActive = true;
            }
        }
        _visualizerActive = anyActive;
    }

    // ---- 창 상태 & 레이아웃 ----

    private void ApplyState(DockState state)
    {
        _state = state;
        int screen = DisplayServer.GetPrimaryScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        _scale = DisplayServer.ScreenGetDpi(screen) / 96f;
        if (Taskbar.IsAutoHide())
            usable = new Rect2I(usable.Position, usable.Size.X, usable.Size.Y - AutoHideGap);

        int collapsed = Px(CollapsedDp);
        float expandedRatio = _view == ActiveView.ExteriorView
            ? _exteriorHeightPercent / 100f
            : ExpandedHeightRatio;
        Rect2I win = state switch
        {
            DockState.Collapsed => new Rect2I(usable.End.X - collapsed, usable.End.Y - collapsed, collapsed, collapsed),
            DockState.Expanded => BottomStrip(usable, (int)(screenSize.Y * expandedRatio)),
            _ => BottomStrip(usable, (int)(screenSize.Y * DockedHeightRatio)),
        };
        _winSize = win.Size;
        DisplayServer.WindowSetSize(win.Size);
        DisplayServer.WindowSetPosition(win.Position);

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsed, collapsed);
            _handleRect = _hudRect;
            _stayBtnRect = _exteriorBtnRect = _expandedRect = _expandedCloseRect = _tabInteriorRect = _tabExteriorRect = new Rect2();
        }
        else
        {
            var hud = HudDp * _scale;
            _hudRect = new Rect2(Px(MarginDp), win.Size.Y - hud.Y - Px(8), hud.X, hud.Y);
            float handle = Px(HandleDp);
            _handleRect = new Rect2(_hudRect.End.X - handle - Px(6), _hudRect.Position.Y + Px(6), handle, handle);

            float btnW = Px(58), btnH = Px(22);
            _stayBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _handleRect.End.Y + Px(5), btnW, btnH);
            _exteriorBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _stayBtnRect.End.Y + Px(5), btnW, btnH);

            if (state == DockState.Expanded)
            {
                float panelW = Mathf.Min(win.Size.X - Px(MarginDp) * 2, Px(920));
                float topPad = Px(10);
                float gap = Px(8);
                float availableH = _hudRect.Position.Y - topPad - gap;
                float panelH = Mathf.Max(Px(80), availableH);
                if (panelH > availableH && availableH > 0) panelH = availableH;
                _expandedRect = new Rect2(Px(MarginDp), topPad, panelW, panelH);
                _expandedCloseRect = new Rect2(_expandedRect.End.X - handle - Px(8), _expandedRect.Position.Y + Px(8), handle, handle);
                _tabInteriorRect = new Rect2(_expandedRect.Position.X + Px(12), _expandedRect.Position.Y + Px(8), Px(96), Px(24));
                _tabExteriorRect = new Rect2(_tabInteriorRect.End.X + Px(6), _expandedRect.Position.Y + Px(8), Px(96), Px(24));
            }
            else
            {
                _expandedRect = _expandedCloseRect = _tabInteriorRect = _tabExteriorRect = new Rect2();
            }
        }

        ApplyOverlayStyle();
        _clickThrough = false;
        UpdateHoverOpacityAndClickThrough(0.1f, force: true);
        UpdateMenus();
        QueueRedraw();
    }

    private void SwitchToNormalBar()
    {
        _view = ActiveView.NormalBar;
        _hideHudInExterior = false;
        ApplyState(DockState.Docked);
    }

    private void SwitchToExteriorView(bool expanded, bool hideHud = true)
    {
        _view = ActiveView.ExteriorView;
        _hideHudInExterior = hideHud;
        ApplyState(expanded ? DockState.Expanded : DockState.Docked);
    }

    private void SwitchToInteriorView()
    {
        _view = ActiveView.InteriorView;
        _hideHudInExterior = false;
        ApplyState(DockState.Expanded);
    }

    private int Px(float dp) => Mathf.RoundToInt(dp * _scale);

    private static Rect2I BottomStrip(Rect2I usable, int height) =>
        new(usable.Position.X, usable.End.Y - height, usable.Size.X, height);

    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

    /// <summary>
    /// 일반 뷰(NormalBar): 기본 불투명(1.0). 커서가 창 안(HUD 바깥)에 올라오면 창 전체가 반투명(0.40)해지고 클릭을 뒤 앱으로 통과시킨다.
    /// 외부 주행 뷰(ExteriorView): 커서를 올려도 반투명해지지 않으며, 우클릭 메뉴·휠클릭 전환을 위해 클릭을 받는다.
    /// 구역 상세 뷰(InteriorView): 불투명 유지, 패널·HUD 영역만 클릭을 받고 바깥은 통과시킨다(드래그 중에는 투과 잠금).
    /// </summary>
    private void UpdateHoverOpacityAndClickThrough(float dt, bool force = false)
    {
        Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        var windowRect = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        bool cursorInWindow = windowRect.HasPoint(local);

        float targetOpacity = 1.0f;
        bool clickThrough;

        if (_state == DockState.Collapsed)
        {
            clickThrough = !_hudRect.HasPoint(local);
        }
        else if (_view == ActiveView.ExteriorView)
        {
            // 외부 주행 뷰: 커서를 올려도 불투명 유지 + 우클릭 메뉴/휠클릭 수신
            targetOpacity = 1.0f;
            clickThrough = false;
        }
        else if (_view == ActiveView.InteriorView && _state == DockState.Expanded)
        {
            targetOpacity = 1.0f;
            clickThrough = !_interior.IsDragging && !(_hudRect.HasPoint(local) || _expandedRect.HasPoint(local));
        }
        else
        {
            // 일반 뷰(NormalBar): HUD 위는 조작 가능(불투명), 그 외 창 영역에 커서가 올라오면 전체 반투명 + 클릭 투과
            bool overHud = _hudRect.HasPoint(local);
            if (overHud)
            {
                targetOpacity = 1.0f;
                clickThrough = false;
            }
            else if (cursorInWindow)
            {
                targetOpacity = HoverFadeOpacity;
                clickThrough = true;
            }
            else
            {
                targetOpacity = 1.0f;
                clickThrough = true;
            }
        }

        // 부드러운 알파 전환 (약 0.12초)
        float blend = force ? 1f : (1f - Mathf.Exp(-dt * 18f));
        _currentOpacity = Mathf.Lerp(_currentOpacity, targetOpacity, blend);
        if (Mathf.Abs(_currentOpacity - targetOpacity) < 0.01f)
            _currentOpacity = targetOpacity;
        Modulate = new Color(1f, 1f, 1f, _currentOpacity);

        bool restored = WindowStyles.SetClickThrough(NativeHandle(), clickThrough);
        if (restored && (_devDiag || _devStrokes))
            GD.Print($"style: overlay style was stripped and restored (state={_state})");
        if (_devDiag && (force || clickThrough != _clickThrough))
            GD.Print($"clickThrough -> {clickThrough} view={_view} opacity={_currentOpacity:0.00} mouseLocal={local}");
        _clickThrough = clickThrough;
    }

    // ---- 입력 처리 ----

    public override void _UnhandledInput(InputEvent e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        // 휠클릭(중간 버튼): 외부 주행 뷰 또는 구역 상세 뷰에서 즉시 일반 뷰로 전환
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            if (_view != ActiveView.NormalBar || _state != DockState.Docked)
                SwitchToNormalBar();
            return;
        }

        // 외부 주행 뷰에서 우클릭: 커서 위치에 뷰 전용 메뉴 팝업
        if (_view == ActiveView.ExteriorView && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } rmb)
        {
            ShowViewContextMenu();
            return;
        }

        // 구역 상세 뷰 Pan/Zoom/업그레이드 입력 우선 처리
        if (_state == DockState.Expanded && _view == ActiveView.InteriorView)
        {
            if (_interior.HandleInput(e, _expandedRect, _sim, now, _scale))
            {
                QueueRedraw();
                return;
            }
        }

        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (_devDiag)
        {
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} view={_view} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }

        if (_state == DockState.Collapsed)
        {
            SwitchToNormalBar();
            return;
        }

        // 확장 상태 상단 탭 & 축소 버튼
        if (_state == DockState.Expanded && mb.ButtonIndex == MouseButton.Left && !(_view == ActiveView.ExteriorView && _hideHudInExterior))
        {
            if (ExpandedCloseHitRect().HasPoint(mb.Position))
            {
                SwitchToNormalBar();
                return;
            }
            if (_tabInteriorRect.HasPoint(mb.Position))
            {
                SwitchToInteriorView();
                return;
            }
            if (_tabExteriorRect.HasPoint(mb.Position))
            {
                SwitchToExteriorView(expanded: true);
                return;
            }
        }

        // HUD 버튼들 (외부 뷰에서 HUD 숨김 시 비활성)
        bool hudVisible = !(_view == ActiveView.ExteriorView && _hideHudInExterior);
        if (hudVisible)
        {
            if (mb.ButtonIndex == MouseButton.Left && _stayBtnRect.HasPoint(mb.Position))
            {
                _sim.ToggleStay();
                QueueRedraw();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left && _exteriorBtnRect.HasPoint(mb.Position))
            {
                if (_view == ActiveView.ExteriorView)
                    SwitchToNormalBar();
                else
                    SwitchToExteriorView(expanded: true, hideHud: true);
                return;
            }
            if (HandleHitRect().HasPoint(mb.Position))
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (_state == DockState.Docked)
                        SwitchToInteriorView();
                    else
                        SwitchToNormalBar();
                }
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    ApplyState(DockState.Collapsed);
                }
                return;
            }
        }
    }

    private void ShowViewContextMenu()
    {
        if (_viewMenu == null) return;
        UpdateMenus();
        Vector2I screenPos = DisplayServer.MouseGetPosition();
        _viewMenu.Position = screenPos;
        _viewMenu.ResetSize();
        _viewMenu.Popup();
    }

    private Rect2 HandleHitRect()
    {
        float grow = (Px(HandleHitDp) - _handleRect.Size.X) / 2f;
        return _handleRect.Grow(grow).Intersection(_hudRect);
    }

    private Rect2 ExpandedCloseHitRect()
    {
        float grow = (Px(HandleHitDp) - _expandedCloseRect.Size.X) / 2f;
        return _expandedCloseRect.Grow(grow);
    }

    // ---- 렌더링 ----

    public override void _Draw()
    {
        double now = _clock.Elapsed.TotalSeconds;
        var brass = new Color(0.75f, 0.58f, 0.30f);
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.94f);

        if (_state == DockState.Collapsed)
        {
            DrawRect(_hudRect, dark);
            DrawRect(_hudRect, brass, filled: false, width: Mathf.Max(1, Px(2)));
            float pad = Px(8);
            DrawGaugeBars(new Rect2(pad, pad, _hudRect.Size.X - pad * 2, _hudRect.Size.Y - pad * 2), compact: true);
            return;
        }

        // 1. 외부 주행 배경 (기본 불투명; 일반 뷰에서 호버 시 Main.Modulate가 창 전체를 반투명화)
        var fullViewport = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        _exterior.Draw(this, fullViewport, _sim, _buffs, now, _scale);

        // 외부 주행 뷰에서 HUD 숨김 시 우측 하단에 조작 힌트만 아주 은은하게 표시
        if (_view == ActiveView.ExteriorView && _hideHudInExterior)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(_winSize.X - Px(230), _winSize.Y - Px(10)),
                "우클릭: 뷰 메뉴  |  휠클릭: 일반 뷰",
                HorizontalAlignment.Right, Px(218), Px(FontDp - 1), new Color(0.95f, 0.90f, 0.78f, 0.65f));
            return;
        }

        // 2. 확장 상태 크롬 & 구역 상세 뷰
        if (_state == DockState.Expanded)
            DrawExpandedChrome(brass, dark, now);

        // 3. 좌측 하단 컴팩트 HUD
        DrawCompactHud(brass, dark, now);

        if (_listenerError != null)
            DrawString(ThemeDB.FallbackFont, _hudRect.Position + new Vector2(Px(10), -Px(6)), $"키보드 감지 실패: {_listenerError}",
                HorizontalAlignment.Left, -1, Px(FontDp + 1), new Color(1, 0.4f, 0.4f));
    }

    private void DrawExpandedChrome(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2));

        if (_view == ActiveView.InteriorView)
        {
            DrawRect(_expandedRect, new Color(0.08f, 0.07f, 0.12f, 0.94f));
            DrawRect(_expandedRect, brass, filled: false, width: borderW);
            DrawLine(_expandedRect.Position + new Vector2(0, Px(38)),
                new Vector2(_expandedRect.End.X, _expandedRect.Position.Y + Px(38)),
                new Color(brass.R, brass.G, brass.B, 0.45f), Mathf.Max(1, Px(1)));
        }

        DrawTab(_tabInteriorRect, "구역 상세", _view == ActiveView.InteriorView, brass, font);
        DrawTab(_tabExteriorRect, "외부 주행", _view == ActiveView.ExteriorView, brass, font);

        if (_view == ActiveView.InteriorView)
        {
            string info = $"보유 {_sim.TotalCarCount}칸 | 하중 ×{_sim.LoadMultiplier:0.0} | 속도 ×{_sim.CurrentSpeedMultiplier:0.00}";
            DrawString(font, new Vector2(_tabExteriorRect.End.X + Px(14), _expandedRect.Position.Y + Px(24)), info,
                HorizontalAlignment.Left, _expandedCloseRect.Position.X - _tabExteriorRect.End.X - Px(20), Px(FontDp), new Color(0.86f, 0.82f, 0.72f));
        }

        DrawRect(_expandedCloseRect, brass);
        var c = _expandedCloseRect.GetCenter();
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, -h), c + new Vector2(0, h), dark, borderW);
        DrawLine(c + new Vector2(0, h), c + new Vector2(w, -h), dark, borderW);

        if (_view == ActiveView.InteriorView)
            _interior.Draw(this, _expandedRect, _sim, _buffs, now, _scale);
    }

    private void DrawTab(Rect2 r, string text, bool active, Color brass, Font font)
    {
        DrawRect(r, active ? new Color(0.32f, 0.24f, 0.14f, 0.96f) : new Color(0.14f, 0.13f, 0.19f, 0.88f));
        DrawRect(r, active ? brass : new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1, Px(1.5f)));
        DrawString(font, r.Position + new Vector2(Px(4), Px(16)), text,
            HorizontalAlignment.Center, r.Size.X - Px(8), Px(FontDp), active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
    }

    private void DrawCompactHud(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2));
        DrawRect(_hudRect, dark);
        DrawRect(_hudRect, brass, filled: false, width: borderW);

        string motionText = _sim.MotionState switch
        {
            TrainMotionState.DockedAtStation => $"정차({_sim.DwellRemainingSeconds:0}s)",
            TrainMotionState.StayingAtStation => "머무르는 중",
            TrainMotionState.StalledOutOfFuel => "연료 정지",
            _ => $"→ {_sim.NextStationName} {_sim.LegProgressRatio * 100:0}%",
        };
        string topLine = $"{_sim.Coins:0}G  |  톱니 {_sim.Gears:0}  |  연료 {_sim.TankRatio * 100:0}%  |  {motionText}";
        DrawString(font, _hudRect.Position + new Vector2(Px(10), Px(17)), topLine,
            HorizontalAlignment.Left, _hudRect.Size.X - Px(76), Px(FontDp - 1), new Color(0.95f, 0.90f, 0.76f));

        float inset = Px(10);
        float rightControlsW = Px(68);
        DrawGaugeBars(new Rect2(
            _hudRect.Position + new Vector2(inset, Px(24)),
            new Vector2(_hudRect.Size.X - rightControlsW - inset * 2, _hudRect.Size.Y - Px(30))), compact: false);

        // 손잡이 (좌클릭 확장/복귀, 우클릭 접기)
        DrawRect(_handleRect, brass);
        var c = _handleRect.GetCenter();
        float a = _state == DockState.Docked ? 1 : -1;
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, h * a), c + new Vector2(0, -h * a), dark, borderW);
        DrawLine(c + new Vector2(0, -h * a), c + new Vector2(w, h * a), dark, borderW);

        // 머무르기 버튼
        bool staying = _sim.MotionState == TrainMotionState.StayingAtStation || _sim.StayOnNextStation;
        string stayLabel = _sim.MotionState == TrainMotionState.StayingAtStation ? "출발" : (staying ? "머무름✓" : "머무름");
        DrawMiniButton(_stayBtnRect, stayLabel, staying, brass, font);

        // 외부 주행 뷰 / 일반 뷰 전환 버튼
        bool isExt = _view == ActiveView.ExteriorView;
        DrawMiniButton(_exteriorBtnRect, isExt ? "일반뷰" : "외부뷰", isExt, brass, font);
    }

    private void DrawMiniButton(Rect2 r, string label, bool highlighted, Color brass, Font font)
    {
        DrawRect(r, highlighted ? new Color(0.36f, 0.27f, 0.14f, 0.95f) : new Color(0.16f, 0.15f, 0.21f, 0.92f));
        DrawRect(r, highlighted ? brass : new Color(brass.R, brass.G, brass.B, 0.55f), filled: false, width: Mathf.Max(1, Px(1)));
        DrawString(font, r.Position + new Vector2(Px(2), Px(14)), label,
            HorizontalAlignment.Center, r.Size.X - Px(4), Px(FontDp - 1), highlighted ? new Color(1f, 0.95f, 0.80f) : Colors.White);
    }

    private void DrawGaugeBars(Rect2 area, bool compact)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var font = ThemeDB.FallbackFont;
        int fontSize = Px(FontDp - 1);
        float groupGap = compact ? Px(3) : Px(8);
        float colW = (area.Size.X - groupGap * 3) / 4f;
        float labelH = compact ? 0f : Px(15);
        float specH = Mathf.Max(Px(16), area.Size.Y - labelH);
        int barCount = compact ? CompactBarsPerGroup : BarsPerGroup;
        int segs = compact ? 8 : SegmentCount;
        float barGap = Mathf.Max(1f, Px(2));
        float segGap = Mathf.Max(1f, Px(1.5f));
        float segH = (specH - segGap * (segs - 1)) / segs;

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            float colX = area.Position.X + g * (colW + groupGap);
            float barW = (colW - barGap * (barCount - 1)) / barCount;
            Color baseCol = GroupColors[g];
            Color brightCol = baseCol.Lightened(0.45f);
            Color dimCol = new(baseCol.R, baseCol.G, baseCol.B, 0.12f);
            Color peakCol = new(1f, 0.96f, 0.85f, 0.95f);

            for (int b = 0; b < barCount; b++)
            {
                int srcBar = compact ? b * 2 : b;
                float val = _barDisplay[g, srcBar];
                float peak = _barPeak[g, srcBar];
                int litSegs = val > 0.005f ? Mathf.Clamp(Mathf.CeilToInt(val * segs), 1, segs) : 0;
                int peakSeg = peak > 0.01f ? Mathf.Clamp(Mathf.CeilToInt(peak * segs) - 1, 0, segs - 1) : -1;
                float bx = colX + b * (barW + barGap);

                for (int s = 0; s < segs; s++)
                {
                    float sy = area.Position.Y + specH - (s + 1) * segH - s * segGap;
                    var segRect = new Rect2(bx, sy, barW, segH);
                    if (s < litSegs)
                    {
                        float t = (float)s / (segs - 1);
                        DrawRect(segRect, baseCol.Lerp(brightCol, t * 0.75f));
                    }
                    else
                    {
                        DrawRect(segRect, dimCol);
                    }
                }

                if (peakSeg >= 0)
                {
                    float py = area.Position.Y + specH - (peakSeg + 1) * segH - peakSeg * segGap;
                    DrawRect(new Rect2(bx, py, barW, Mathf.Max(1.5f, segH * 0.55f)), peakCol);
                }
            }

            if (!compact)
            {
                float textY = area.Position.Y + specH + labelH - Px(2);
                string label = $"{GroupNames[g]} ×{_buffs[group].Multiplier(now):0.00}";
                DrawString(font, new Vector2(colX, textY), label, HorizontalAlignment.Left, colW + Px(4), fontSize, Colors.White);
            }
        }
    }

    // ---- 트레이 & 외부 뷰 우클릭 메뉴 ----

    private void SetupMenus()
    {
        _trayMenu = new PopupMenu();
        AddChild(_trayMenu);
        _trayHeightMenu = BuildHeightSubmenu("TrayExteriorHeight");
        _trayMenu.AddChild(_trayHeightMenu);

        _trayMenu.AddItem("열기/접기", (int)TrayMenuId.ToggleOpen);
        _trayMenu.AddCheckItem("외부 주행 뷰", (int)TrayMenuId.ExteriorMode);
        _trayMenu.AddSubmenuNodeItem("외부 뷰 확장 높이", _trayHeightMenu);
        _trayMenu.AddCheckItem("항상 위", (int)TrayMenuId.AlwaysOnTop);
        _trayMenu.AddCheckItem("Windows 시작 시 자동 실행", (int)TrayMenuId.Autostart);
        _trayMenu.AddCheckItem("입력 기록 (개발용)", (int)TrayMenuId.InputLog);
        _trayMenu.AddSeparator();
        _trayMenu.AddItem("종료", (int)TrayMenuId.Quit);
        _trayMenu.IdPressed += OnTrayMenu;

        _tray = new StatusIndicator { Tooltip = "DesktopRail", Icon = MakeTrayIcon() };
        AddChild(_tray);
        _tray.Menu = _tray.GetPathTo(_trayMenu);

        _viewMenu = new PopupMenu();
        AddChild(_viewMenu);
        _viewHeightMenu = BuildHeightSubmenu("ViewExteriorHeight");
        _viewMenu.AddChild(_viewHeightMenu);

        _viewMenu.AddItem("일반 뷰로 전환 (휠클릭)", (int)ViewMenuId.ToNormal);
        _viewMenu.AddItem("구역 상세 뷰 열기", (int)ViewMenuId.ToInterior);
        _viewMenu.AddSeparator();
        _viewMenu.AddCheckItem("창 크게 보기 (확장)", (int)ViewMenuId.ToggleSize);
        _viewMenu.AddSubmenuNodeItem("외부 뷰 확장 높이", _viewHeightMenu);
        _viewMenu.AddCheckItem("정류장 머무르기", (int)ViewMenuId.ToggleStay);
        _viewMenu.AddCheckItem("HUD 숨기기 (순수 풍경)", (int)ViewMenuId.ToggleHud);
        _viewMenu.AddSeparator();
        _viewMenu.AddItem("미니 탭으로 접기", (int)ViewMenuId.Collapse);
        _viewMenu.IdPressed += OnViewMenu;
        _viewMenu.PopupHide += () => Callable.From(ReleaseStartupFocus).CallDeferred();
    }

    private PopupMenu BuildHeightSubmenu(string name)
    {
        var menu = new PopupMenu { Name = name };
        foreach (int pct in ExteriorHeightOptions)
            menu.AddRadioCheckItem(pct == 40 ? $"{pct}% (기본)" : $"{pct}%", pct);
        menu.IdPressed += OnExteriorHeightSelected;
        return menu;
    }

    private void OnExteriorHeightSelected(long percent)
    {
        _exteriorHeightPercent = (int)percent;
        if (_view == ActiveView.ExteriorView && _state == DockState.Expanded)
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
        if (_trayMenu != null)
        {
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.ExteriorMode), _view == ActiveView.ExteriorView);
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.AlwaysOnTop), _alwaysOnTop);
            int autoIdx = _trayMenu.GetItemIndex((int)TrayMenuId.Autostart);
            bool exported = !OS.HasFeature("editor");
            _trayMenu.SetItemDisabled(autoIdx, !exported);
            _trayMenu.SetItemChecked(autoIdx, exported && Autostart.IsEnabled());
            _trayMenu.SetItemChecked(_trayMenu.GetItemIndex((int)TrayMenuId.InputLog), _log != null);
        }
        if (_viewMenu != null)
        {
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleSize), _state == DockState.Expanded);
            bool staying = _sim.MotionState == TrainMotionState.StayingAtStation || _sim.StayOnNextStation;
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleStay), staying);
            _viewMenu.SetItemChecked(_viewMenu.GetItemIndex((int)ViewMenuId.ToggleHud), _hideHudInExterior);
        }
        foreach (var hm in new[] { _trayHeightMenu, _viewHeightMenu })
        {
            if (hm == null) continue;
            foreach (int pct in ExteriorHeightOptions)
                hm.SetItemChecked(hm.GetItemIndex(pct), pct == _exteriorHeightPercent);
        }
    }

    private void OnTrayMenu(long id)
    {
        switch ((TrayMenuId)id)
        {
            case TrayMenuId.ToggleOpen:
                if (_state == DockState.Collapsed) SwitchToNormalBar();
                else ApplyState(DockState.Collapsed);
                break;
            case TrayMenuId.ExteriorMode:
                if (_view == ActiveView.ExteriorView) SwitchToNormalBar();
                else SwitchToExteriorView(expanded: true, hideHud: true);
                break;
            case TrayMenuId.AlwaysOnTop:
                _alwaysOnTop = !_alwaysOnTop;
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, _alwaysOnTop);
                ApplyOverlayStyle();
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
            case ViewMenuId.ToNormal:
                SwitchToNormalBar();
                break;
            case ViewMenuId.ToInterior:
                SwitchToInteriorView();
                break;
            case ViewMenuId.ToggleSize:
                SwitchToExteriorView(expanded: _state != DockState.Expanded, hideHud: _hideHudInExterior);
                break;
            case ViewMenuId.ToggleStay:
                _sim.ToggleStay();
                break;
            case ViewMenuId.ToggleHud:
                _hideHudInExterior = !_hideHudInExterior;
                break;
            case ViewMenuId.Collapse:
                ApplyState(DockState.Collapsed);
                break;
        }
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

    // ---- 종료 ----

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
            Quit();
    }

    private void Quit()
    {
        if (_log?.Flush() is { } last) AppendLog(last);
        _listener?.Dispose();
        _listener = null;
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        _instanceMutex = null;
        GetTree().Quit();
    }
}
