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
/// 하단 도킹 투명 창, 클릭 투과, 창 상태 3단계(접기/기본 바/확장), 2가지 뷰(외부 주행/구역 상세),
/// 전역 키보드 4그룹 오디오 스펙트럼 버프, 그리고 GDD 4.4절 코어 경제·운행 시뮬레이션을 통합한다.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public partial class Main : Node2D
{
    private enum DockState { Collapsed, Docked, Expanded }
    private enum ViewMode { Exterior, Interior }
    private enum MenuId { ToggleOpen = 1, ScenicMode, AlwaysOnTop, Autostart, InputLog, Quit }

    private const float DockedHeightRatio = 0.18f;
    private const float ExpandedHeightRatio = 0.55f;
    private const int CollapsedDp = 64;
    private static readonly Vector2 HudDp = new(448, 108);
    private const int MarginDp = 20;
    private const int HandleDp = 22;
    private const int HandleHitDp = 36;
    private const int FontDp = 11;
    private const int AutoHideGap = 2;

    private const string InstanceMutexName = @"Local\DesktopRail.Phase1";

    // 오디오 스펙트럼 비주얼라이저 설정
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
    private ViewMode _expandedView = ViewMode.Interior;
    private bool _scenicMode;
    private bool _alwaysOnTop = true;
    private float _scale = 1f;
    private Vector2I _winSize;

    // UI 히트 영역(창 로컬 좌표)
    private Rect2 _hudRect;
    private Rect2 _handleRect;
    private Rect2 _stayBtnRect;
    private Rect2 _scenicBtnRect;
    private Rect2 _scenicExitRect;
    private Rect2 _expandedRect;
    private Rect2 _expandedCloseRect;
    private Rect2 _tabInteriorRect;
    private Rect2 _tabExteriorRect;
    private bool _clickThrough;

    private InputMinuteLog? _log;
    private StatusIndicator? _tray;
    private PopupMenu? _menu;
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
        SetupTray();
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

        // 코어 경제·운행 시뮬레이션 틱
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
            _exterior.Update((float)delta, _sim, _scale);

        UpdateClickThrough();
        if (_devStrokes) DevPrintStrokes(strokes, delta);
        if (_devDiag && (_diagTimer += delta) >= 3)
        {
            _diagTimer = 0;
            Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
            string levels = string.Join("/", Enumerable.Range(1, 4).Select(g => _buffs[(KeyGroup)g].Level(now).ToString("0.00")));
            GD.Print($"diag t={now:0} state={_state} view={_expandedView} scenic={_scenicMode} motion={_sim.MotionState} " +
                     $"coins={_sim.Coins:0} gears={_sim.Gears:0} leg={_sim.LegProgressRatio * 100:0}% " +
                     $"{WindowStyles.Describe(NativeHandle())} clickThrough={_clickThrough} mouseLocal={local} levels={levels} " +
                     $"{_listener?.Describe() ?? "listener=none"}");
        }
        if (_devCycle && (_cycleTimer += delta) >= 4)
        {
            _cycleTimer = 0;
            ApplyState(_state switch { DockState.Docked => DockState.Expanded, DockState.Expanded => DockState.Collapsed, _ => DockState.Docked });
        }

        // 외부/확장 뷰는 30fps 애니메이션, 접힘 상태는 유휴 시 2fps로 CPU 절약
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
        Rect2I win = state switch
        {
            DockState.Collapsed => new Rect2I(usable.End.X - collapsed, usable.End.Y - collapsed, collapsed, collapsed),
            DockState.Expanded => BottomStrip(usable, (int)(screenSize.Y * ExpandedHeightRatio)),
            _ => BottomStrip(usable, (int)(screenSize.Y * DockedHeightRatio)),
        };
        _winSize = win.Size;
        DisplayServer.WindowSetSize(win.Size);
        DisplayServer.WindowSetPosition(win.Position);

        if (state == DockState.Collapsed)
        {
            _hudRect = new Rect2(0, 0, collapsed, collapsed);
            _handleRect = _hudRect;
            _stayBtnRect = _scenicBtnRect = _scenicExitRect = _expandedRect = _expandedCloseRect = _tabInteriorRect = _tabExteriorRect = new Rect2();
        }
        else
        {
            var hud = HudDp * _scale;
            _hudRect = new Rect2(Px(MarginDp), win.Size.Y - hud.Y - Px(8), hud.X, hud.Y);
            float handle = Px(HandleDp);
            _handleRect = new Rect2(_hudRect.End.X - handle - Px(6), _hudRect.Position.Y + Px(6), handle, handle);

            float btnW = Px(52), btnH = Px(20);
            _stayBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _handleRect.End.Y + Px(6), btnW, btnH);
            _scenicBtnRect = new Rect2(_hudRect.End.X - btnW - Px(6), _stayBtnRect.End.Y + Px(5), btnW, btnH);
            _scenicExitRect = new Rect2(win.Size.X - Px(64), win.Size.Y - Px(30), Px(54), Px(22));

            if (state == DockState.Expanded)
            {
                float panelW = Mathf.Min(win.Size.X - Px(MarginDp) * 2, Px(920));
                float topPad = Px(10);
                float gap = Px(8);
                float panelH = Mathf.Max(Px(200), _hudRect.Position.Y - topPad - gap);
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
        UpdateClickThrough(force: true);
        UpdateMenu();
        QueueRedraw();
    }

    private int Px(float dp) => Mathf.RoundToInt(dp * _scale);

    private static Rect2I BottomStrip(Rect2I usable, int height) =>
        new(usable.Position.X, usable.End.Y - height, usable.Size.X, height);

    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

    private void UpdateClickThrough(bool force = false)
    {
        Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        bool overInteractive;
        if (_state == DockState.Collapsed)
        {
            overInteractive = _hudRect.HasPoint(local);
        }
        else if (_scenicMode)
        {
            overInteractive = _scenicExitRect.HasPoint(local) || _exterior.TrainBounds.HasPoint(local);
        }
        else if (_state == DockState.Expanded && _expandedView == ViewMode.Interior)
        {
            overInteractive = _hudRect.HasPoint(local) || _expandedRect.HasPoint(local);
        }
        else if (_state == DockState.Expanded && _expandedView == ViewMode.Exterior)
        {
            var topBar = _tabInteriorRect.Merge(_tabExteriorRect).Merge(ExpandedCloseHitRect());
            overInteractive = _hudRect.HasPoint(local) || topBar.HasPoint(local) || _exterior.TrainBounds.HasPoint(local);
        }
        else
        {
            overInteractive = _hudRect.HasPoint(local) || _exterior.TrainBounds.HasPoint(local);
        }

        bool wanted = !overInteractive;
        bool restored = WindowStyles.SetClickThrough(NativeHandle(), wanted);
        if (restored && (_devDiag || _devStrokes))
            GD.Print($"style: overlay style was stripped and restored (state={_state})");
        if (_devDiag && (force || wanted != _clickThrough))
            GD.Print($"clickThrough -> {wanted} mouseLocal={local}");
        _clickThrough = wanted;
    }

    // ---- 입력 처리 ----

    public override void _UnhandledInput(InputEvent e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        // 확장 구역 상세 뷰의 Pan/Zoom/업그레이드 입력 우선 처리
        if (_state == DockState.Expanded && !_scenicMode && _expandedView == ViewMode.Interior)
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
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} view={_expandedView} scenic={_scenicMode} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }

        if (_state == DockState.Collapsed)
        {
            ApplyState(DockState.Docked);
            return;
        }

        // 전경 감상 모드 복귀
        if (_scenicMode)
        {
            if (_scenicExitRect.HasPoint(mb.Position) || _exterior.TrainBounds.HasPoint(mb.Position))
            {
                _scenicMode = false;
                UpdateMenu();
                QueueRedraw();
            }
            return;
        }

        // 확장 상태 상단 탭 & 축소 버튼
        if (_state == DockState.Expanded && mb.ButtonIndex == MouseButton.Left)
        {
            if (ExpandedCloseHitRect().HasPoint(mb.Position))
            {
                ApplyState(DockState.Docked);
                return;
            }
            if (_tabInteriorRect.HasPoint(mb.Position))
            {
                _expandedView = ViewMode.Interior;
                QueueRedraw();
                return;
            }
            if (_tabExteriorRect.HasPoint(mb.Position))
            {
                _expandedView = ViewMode.Exterior;
                QueueRedraw();
                return;
            }
        }

        // HUD 버튼들: 머무르기 / 전경 감상 / 손잡이
        if (mb.ButtonIndex == MouseButton.Left && _stayBtnRect.HasPoint(mb.Position))
        {
            _sim.ToggleStay();
            QueueRedraw();
            return;
        }
        if (mb.ButtonIndex == MouseButton.Left && _scenicBtnRect.HasPoint(mb.Position))
        {
            _scenicMode = true;
            UpdateMenu();
            QueueRedraw();
            return;
        }
        if (HandleHitRect().HasPoint(mb.Position))
        {
            if (mb.ButtonIndex == MouseButton.Left)
                ApplyState(_state == DockState.Docked ? DockState.Expanded : DockState.Docked);
            else if (mb.ButtonIndex == MouseButton.Right)
                ApplyState(DockState.Collapsed);
            return;
        }

        // 기본 바에서 열차 본체를 좌클릭하면 구역 상세 뷰로 즉시 확장
        if (_state == DockState.Docked && mb.ButtonIndex == MouseButton.Left && _exterior.TrainBounds.HasPoint(mb.Position))
        {
            _expandedView = ViewMode.Interior;
            ApplyState(DockState.Expanded);
        }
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
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.92f);

        if (_state == DockState.Collapsed)
        {
            DrawRect(_hudRect, dark);
            DrawRect(_hudRect, brass, filled: false, width: Mathf.Max(1, Px(2)));
            float pad = Px(8);
            DrawGaugeBars(new Rect2(pad, pad, _hudRect.Size.X - pad * 2, _hudRect.Size.Y - pad * 2), compact: true);
            return;
        }

        // 1. 배경 레이어: 외부 주행 뷰 (기본 바에서는 항상, 확장에서는 외부 감상 모드 또는 전경 감상 모드일 때 전체)
        bool expandedExterior = _state == DockState.Expanded && (_scenicMode || _expandedView == ViewMode.Exterior);
        var fullViewport = new Rect2(Vector2.Zero, new Vector2(_winSize.X, _winSize.Y));
        _exterior.Draw(this, fullViewport, _sim, _buffs, now, _scale, expandedScenic: expandedExterior);

        // 2. 전경 감상 모드(UI 숨김)일 때는 우측 하단 작은 복귀 버튼만 표시
        if (_scenicMode)
        {
            DrawRect(_scenicExitRect, new Color(0.10f, 0.09f, 0.14f, 0.65f));
            DrawRect(_scenicExitRect, new Color(brass.R, brass.G, brass.B, 0.70f), filled: false, width: Mathf.Max(1, Px(1)));
            DrawString(ThemeDB.FallbackFont, _scenicExitRect.Position + new Vector2(Px(4), Px(15)), "UI 켜기",
                HorizontalAlignment.Center, _scenicExitRect.Size.X - Px(8), Px(FontDp - 1), new Color(0.95f, 0.90f, 0.78f));
            return;
        }

        // 3. 확장 패널 (구역 상세 뷰 또는 외부 뷰 상단 탭 바)
        if (_state == DockState.Expanded)
            DrawExpandedChrome(brass, dark, now);

        // 4. 좌측 하단 컴팩트 HUD (자원 요약 + 오디오 스펙트럼 + 머무름/풍경/손잡이 버튼)
        DrawCompactHud(brass, dark, now);

        if (_listenerError != null)
            DrawString(ThemeDB.FallbackFont, _hudRect.Position + new Vector2(Px(10), -Px(6)), $"키보드 감지 실패: {_listenerError}",
                HorizontalAlignment.Left, -1, Px(FontDp + 1), new Color(1, 0.4f, 0.4f));
    }

    private void DrawExpandedChrome(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2));

        if (_expandedView == ViewMode.Interior)
        {
            DrawRect(_expandedRect, new Color(0.08f, 0.07f, 0.12f, 0.92f));
            DrawRect(_expandedRect, brass, filled: false, width: borderW);
            DrawLine(_expandedRect.Position + new Vector2(0, Px(38)),
                new Vector2(_expandedRect.End.X, _expandedRect.Position.Y + Px(38)),
                new Color(brass.R, brass.G, brass.B, 0.45f), Mathf.Max(1, Px(1)));
        }

        // 뷰 전환 탭 2개
        DrawTab(_tabInteriorRect, "구역 상세", _expandedView == ViewMode.Interior, brass, font);
        DrawTab(_tabExteriorRect, "외부 주행", _expandedView == ViewMode.Exterior, brass, font);

        // 우측 상단 상태 요약 + 축소 버튼(v)
        if (_expandedView == ViewMode.Interior)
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

        if (_expandedView == ViewMode.Interior)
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

        // 상단 자원·운행 요약 줄
        string motionText = _sim.MotionState switch
        {
            TrainMotionState.DockedAtStation => $"정차({_sim.DwellRemainingSeconds:0}s)",
            TrainMotionState.StayingAtStation => "머무르는 중",
            TrainMotionState.StalledOutOfFuel => "연료 정지",
            _ => $"→ {_sim.NextStationName} {_sim.LegProgressRatio * 100:0}%",
        };
        string topLine = $"{_sim.Coins:0}G  |  톱니 {_sim.Gears:0}  |  연료 {_sim.TankRatio * 100:0}%  |  {motionText}";
        DrawString(font, _hudRect.Position + new Vector2(Px(10), Px(17)), topLine,
            HorizontalAlignment.Left, _hudRect.Size.X - Px(72), Px(FontDp - 1), new Color(0.95f, 0.90f, 0.76f));

        // 오디오 스펙트럼 영역
        float inset = Px(10);
        float rightControlsW = Px(64);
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

        // 전경 감상(UI 숨김) 버튼
        DrawMiniButton(_scenicBtnRect, "풍경", false, brass, font);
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

    // ---- 트레이 ----

    private void SetupTray()
    {
        _menu = new PopupMenu();
        AddChild(_menu);
        _menu.AddItem("열기/접기", (int)MenuId.ToggleOpen);
        _menu.AddCheckItem("전경 감상 모드 (UI 숨김)", (int)MenuId.ScenicMode);
        _menu.AddCheckItem("항상 위", (int)MenuId.AlwaysOnTop);
        _menu.AddCheckItem("Windows 시작 시 자동 실행", (int)MenuId.Autostart);
        _menu.AddCheckItem("입력 기록 (개발용)", (int)MenuId.InputLog);
        _menu.AddSeparator();
        _menu.AddItem("종료", (int)MenuId.Quit);
        _menu.IdPressed += OnMenu;

        _tray = new StatusIndicator { Tooltip = "DesktopRail", Icon = MakeTrayIcon() };
        AddChild(_tray);
        _tray.Menu = _tray.GetPathTo(_menu);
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

    private void UpdateMenu()
    {
        if (_menu == null) return;
        _menu.SetItemChecked(_menu.GetItemIndex((int)MenuId.ScenicMode), _scenicMode);
        _menu.SetItemChecked(_menu.GetItemIndex((int)MenuId.AlwaysOnTop), _alwaysOnTop);
        int autoIdx = _menu.GetItemIndex((int)MenuId.Autostart);
        bool exported = !OS.HasFeature("editor");
        _menu.SetItemDisabled(autoIdx, !exported);
        _menu.SetItemChecked(autoIdx, exported && Autostart.IsEnabled());
        _menu.SetItemChecked(_menu.GetItemIndex((int)MenuId.InputLog), _log != null);
    }

    private void OnMenu(long id)
    {
        switch ((MenuId)id)
        {
            case MenuId.ToggleOpen:
                ApplyState(_state == DockState.Collapsed ? DockState.Docked : DockState.Collapsed);
                break;
            case MenuId.ScenicMode:
                _scenicMode = !_scenicMode;
                QueueRedraw();
                break;
            case MenuId.AlwaysOnTop:
                _alwaysOnTop = !_alwaysOnTop;
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, _alwaysOnTop);
                ApplyOverlayStyle();
                break;
            case MenuId.Autostart:
                if (Autostart.IsEnabled()) Autostart.Disable();
                else Autostart.Enable(OS.GetExecutablePath());
                break;
            case MenuId.InputLog:
                ToggleInputLog();
                break;
            case MenuId.Quit:
                Quit();
                return;
        }
        UpdateMenu();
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
