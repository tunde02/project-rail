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
/// Phase 1 프로토타입의 루트 노드. 하단 도킹 창, 클릭 투과, 창 상태 3단계, 트레이,
/// 전역 키보드 4그룹 버프 게이지, 개발용 입력 기록을 담당한다(docs/PHASE1_TECH.md).
/// 열차·배경은 자리표시자 사각형이다.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")] // Phase 1은 Windows 전용
public partial class Main : Node2D
{
    private enum DockState { Collapsed, Docked, Expanded }

    // 창 크기 비율(화면 높이 대비)과 자리표시자 배치. 길이는 100% 배율 기준(dp)이고 DPI 배율을 곱해 쓴다.
    private const float DockedHeightRatio = 0.18f;
    private const float ExpandedHeightRatio = 0.55f;
    private const int CollapsedDp = 64;
    private static readonly Vector2 TrainDp = new(420, 88);
    private const int MarginDp = 24;
    private const int HandleDp = 22;
    private const int HandleHitDp = 40; // 손잡이를 누르는 영역은 그림보다 넓게(22dp는 빗나가기 쉬웠다, 사람 확인 3-1)
    private const int FontDp = 11;
    private const int AutoHideGap = 2; // 작업표시줄 자동 숨김일 때 하단에 남기는 여백(px)

    // 오디오 스펙트럼 스타일 버프 비주얼라이저 설정
    private const int BarsPerGroup = 5;
    private const int CompactBarsPerGroup = 3;
    private const int SegmentCount = 12;
    private static readonly float[] BarShape = { 0.72f, 0.90f, 1.00f, 0.90f, 0.72f };
    private readonly float[,] _barDisplay = new float[4, BarsPerGroup];
    private readonly float[,] _barPulse = new float[4, BarsPerGroup];
    private readonly float[,] _barPeak = new float[4, BarsPerGroup];
    private readonly float[,] _barPeakHold = new float[4, BarsPerGroup];
    private readonly Random _rng = new();
    private bool _visualizerActive;

    private const string InstanceMutexName = @"Local\DesktopRail.Phase1";

    private static readonly string[] GroupNames = { "연료실", "기관실", "여관", "공방" };
    private static readonly string[] GroupRoles = { "연료 생산 가속 (그룹 1)", "주행 속도 가속 (그룹 2)", "승객 운임·만족도 (그룹 3)", "톱니 제작 가속 (그룹 4)" };
    private static readonly Color[] GroupColors =
    {
        new(0.85f, 0.45f, 0.20f), new(0.85f, 0.70f, 0.30f), new(0.55f, 0.75f, 0.85f), new(0.70f, 0.55f, 0.85f),
    };

    private enum MenuId { ToggleOpen = 1, AlwaysOnTop, Autostart, InputLog, Quit }

    private readonly StrokeCounter _counter = new();
    private readonly BuffSet _buffs = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private DesktopListener? _listener;
    private string? _listenerError;
    private Mutex? _instanceMutex;

    private DockState _state = DockState.Docked;
    private bool _alwaysOnTop = true;
    private float _scale = 1f;
    private Rect2 _trainRect;   // 창 안 좌표
    private Rect2 _handleRect;
    private Rect2 _expandedRect;       // Expanded 상태일 때 열차 위에 펼쳐지는 구역 상세 패널 자리표시자
    private Rect2 _expandedCloseRect;  // 확장 패널 우측 상단 축소 버튼
    private bool _clickThrough;

    private InputMinuteLog? _log;

    private StatusIndicator? _tray;
    private PopupMenu? _menu;
    private double _redrawTimer;

    private bool _devStrokes;   // `-- --dev-strokes`로 실행하면 초당 입력 수를 표준 출력에 남긴다(검증용)
    private int[] _devTotals = new int[4];
    private double _devTimer;
    private bool _devDiag;      // `--dev-diag`: 3초마다 창·스타일·키보드 등록 상태를 출력
    private bool _devCycle;     // `--dev-cycle`: 4초마다 창 상태를 기본 바 → 확장 → 접기로 바꾼다
    private double _diagTimer, _cycleTimer;

    public override void _Ready()
    {
        if (!OS.GetCmdlineUserArgs().Contains("--dev-multi") && !AcquireSingleInstance()) // --dev-multi: 검증용으로 단일 인스턴스 규칙을 건너뛴다
        {
            GD.Print("DesktopRail이 이미 실행 중이다. 이 인스턴스는 종료한다.");
            GetTree().Quit();
            return;
        }
        string[] userArgs = OS.GetCmdlineUserArgs();
        _devStrokes = userArgs.Contains("--dev-strokes");
        _devDiag = userArgs.Contains("--dev-diag");
        _devCycle = userArgs.Contains("--dev-cycle");
        if (userArgs.Contains("--dev-log")) ToggleInputLog(); // 입력 기록을 켠 채 시작(검증용)
        if (userArgs.Contains("--dev-steal-raw")) // 5초 뒤 Godot처럼 키보드 Raw Input 등록을 덮어써 본다(검증용)
            GetTree().CreateTimer(5).Timeout += () => { DesktopListener.SimulateForeignRegistration(); GD.Print($"raw input: simulated foreign registration, now {_listener?.Describe()}"); };
        Engine.MaxFps = 30;
        GetViewport().TransparentBg = true;
        GetTree().AutoAcceptQuit = false;
        StartListener();
        SetupTray();
        ApplyState(DockState.Docked);
        // 첫 표시 때 가져간 포커스를 직전 창에 돌려준다(창이 실제로 뜬 다음 프레임에)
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
            // 감지에 실패해도 앱은 계속 돈다(버프만 붙지 않는다)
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

        if (_log != null && _log.Add(strokes, DateTime.Now) is { } record)
            AppendLog(record);

        if (_listener?.ConsumeLayoutChanged() == true)
            ApplyState(_state); // 해상도·작업표시줄·절전 복귀·잠금 해제 뒤 다시 붙인다

        UpdateClickThrough();
        if (_devStrokes) DevPrintStrokes(strokes, delta);
        if (_devDiag && (_diagTimer += delta) >= 3)
        {
            _diagTimer = 0;
            Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
            string levels = string.Join("/", Enumerable.Range(1, 4).Select(g => _buffs[(KeyGroup)g].Level(now).ToString("0.00")));
            GD.Print($"diag t={now:0} state={_state} godot=({DisplayServer.WindowGetPosition()},{DisplayServer.WindowGetSize()}) " +
                     $"{WindowStyles.Describe(NativeHandle())} clickThrough={_clickThrough} mouseLocal={local} levels={levels} " +
                     $"{_listener?.Describe() ?? "listener=none"}");
        }
        if (_devCycle && (_cycleTimer += delta) >= 4)
        {
            _cycleTimer = 0;
            ApplyState(_state switch { DockState.Docked => DockState.Expanded, DockState.Expanded => DockState.Collapsed, _ => DockState.Docked });
        }

        // 스펙트럼 비주얼라이저 갱신: 움직이는 동안에는 매 프레임(30fps) 그려 동적으로 반응하고,
        // 완전히 멈춘 유휴 상태에서만 낮은 주기로 그려 CPU 사용을 낮게 유지한다.
        UpdateVisualizer(strokes, now, (float)delta);
        if (_visualizerActive)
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

            // 입력이 들어올 때마다 구역 내 스펙트럼 막대들에 타격 펄스를 흩뿌린다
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

                // 버프가 유지되는 동안에도 막대가 미세하게 숨 쉬듯 흔들리게 한다
                float wave = baseLevel > 0.005f
                    ? (0.045f * baseLevel) * (0.5f + 0.5f * Mathf.Sin((float)(now * (7.0 + b * 1.9 + g * 1.3) + b * 1.4)))
                    : 0f;

                float target = Mathf.Clamp(baseLevel * BarShape[b] + _barPulse[g, b] + wave, 0f, 1f);
                float cur = _barDisplay[g, b];
                cur += (target - cur) * (target > cur ? riseRate : fallRate);
                if (cur < 0.002f && target == 0f) cur = 0f;
                _barDisplay[g, b] = cur;

                // 피크 홀드 캡: 최고점에서 잠깐 머문 뒤 부드럽게 낙하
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

    // ---- 창 상태 ----

    private void ApplyState(DockState state)
    {
        _state = state;
        int screen = DisplayServer.GetPrimaryScreen(); // 다중 모니터: Phase 1은 주 모니터에 붙인다
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen); // 작업표시줄을 뺀 영역
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        _scale = DisplayServer.ScreenGetDpi(screen) / 96f; // Windows에서 ScreenGetScale은 늘 1.0이라 DPI로 계산한다
        if (Taskbar.IsAutoHide())
            usable = new Rect2I(usable.Position, usable.Size.X, usable.Size.Y - AutoHideGap);

        int collapsed = Px(CollapsedDp);
        Rect2I win = state switch
        {
            DockState.Collapsed => new Rect2I(usable.End.X - collapsed, usable.End.Y - collapsed, collapsed, collapsed),
            DockState.Expanded => BottomStrip(usable, (int)(screenSize.Y * ExpandedHeightRatio)),
            _ => BottomStrip(usable, (int)(screenSize.Y * DockedHeightRatio)),
        };
        DisplayServer.WindowSetSize(win.Size);
        DisplayServer.WindowSetPosition(win.Position);

        if (state == DockState.Collapsed)
        {
            _trainRect = new Rect2(0, 0, collapsed, collapsed);
            _handleRect = _trainRect;
            _expandedRect = new Rect2();
            _expandedCloseRect = new Rect2();
        }
        else
        {
            var train = TrainDp * _scale;
            _trainRect = new Rect2(Px(MarginDp), win.Size.Y - train.Y - Px(8), train.X, train.Y);
            float handle = Px(HandleDp);
            _handleRect = new Rect2(_trainRect.End.X - handle - Px(4), _trainRect.Position.Y + Px(4), handle, handle);

            if (state == DockState.Expanded)
            {
                float panelW = Mathf.Min(win.Size.X - Px(MarginDp) * 2, Px(860));
                float topPad = Px(12);
                float gap = Px(8);
                float panelH = Mathf.Max(Px(140), _trainRect.Position.Y - topPad - gap);
                _expandedRect = new Rect2(Px(MarginDp), topPad, panelW, panelH);
                _expandedCloseRect = new Rect2(_expandedRect.End.X - handle - Px(8), _expandedRect.Position.Y + Px(8), handle, handle);
            }
            else
            {
                _expandedRect = new Rect2();
                _expandedCloseRect = new Rect2();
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

    /// <summary>포커스를 빼앗지 않고 작업표시줄에 나타나지 않게 한다. Godot가 플래그를 바꾼 뒤마다 다시 건다.</summary>
    private void ApplyOverlayStyle() => WindowStyles.ApplyOverlayStyle(NativeHandle());

    /// <summary>
    /// 커서가 열차(상호작용 영역) 위에 있을 때만 클릭을 받고, 나머지에서는 클릭을 뒤 창으로 보낸다.
    /// 창 전체는 계속 그려진다(Godot의 WindowSetMousePassthrough는 Windows에서 영역 밖을 그리지 않는다).
    /// </summary>
    private void UpdateClickThrough(bool force = false)
    {
        Vector2 local = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        bool overInteractive = _trainRect.HasPoint(local) || (_state == DockState.Expanded && _expandedRect.HasPoint(local));
        bool wanted = !overInteractive;
        // 실제 스타일을 매 프레임 확인한다. Godot가 창 메시지를 처리하며 확장 스타일을 다시 쓸 수 있어서,
        // 값이 바뀔 때만 걸면 클릭 투과가 조용히 풀린다(사람 확인 2-1).
        bool restored = WindowStyles.SetClickThrough(NativeHandle(), wanted);
        if (restored && (_devDiag || _devStrokes))
            GD.Print($"style: overlay style was stripped and restored (state={_state})");
        if (_devDiag && (force || wanted != _clickThrough))
            GD.Print($"clickThrough -> {wanted} mouseLocal={local}");
        _clickThrough = wanted;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (_devDiag)
        {
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} handle={_handleRect} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }
        if (_state == DockState.Collapsed)
        {
            ApplyState(DockState.Docked);
            return;
        }
        if (_state == DockState.Expanded && mb.ButtonIndex == MouseButton.Left && ExpandedCloseHitRect().HasPoint(mb.Position))
        {
            ApplyState(DockState.Docked);
            return;
        }
        if (!HandleHitRect().HasPoint(mb.Position)) return;
        if (mb.ButtonIndex == MouseButton.Left)
            ApplyState(_state == DockState.Docked ? DockState.Expanded : DockState.Docked);
        else if (mb.ButtonIndex == MouseButton.Right)
            ApplyState(DockState.Collapsed);
    }

    private Rect2 HandleHitRect()
    {
        float grow = (Px(HandleHitDp) - _handleRect.Size.X) / 2f;
        return _handleRect.Grow(grow).Intersection(_trainRect);
    }

    private Rect2 ExpandedCloseHitRect()
    {
        float grow = (Px(HandleHitDp) - _expandedCloseRect.Size.X) / 2f;
        return _expandedCloseRect.Grow(grow).Intersection(_expandedRect);
    }

    // ---- 그리기(자리표시자) ----

    public override void _Draw()
    {
        var brass = new Color(0.72f, 0.55f, 0.28f);
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.92f);

        DrawRect(_trainRect, dark);
        DrawRect(_trainRect, brass, filled: false, width: Mathf.Max(1, Px(2)));

        if (_state == DockState.Collapsed)
        {
            float pad = Px(8);
            DrawGaugeBars(new Rect2(pad, pad, _trainRect.Size.X - pad * 2, _trainRect.Size.Y - pad * 2), compact: true);
            return;
        }

        float inset = Px(10);
        DrawGaugeBars(new Rect2(_trainRect.Position + new Vector2(inset, Px(8)),
            new Vector2(_trainRect.Size.X - _handleRect.Size.X - inset * 3, _trainRect.Size.Y - Px(14))), compact: false);

        // 손잡이: 왼쪽 클릭 = 확장/기본 바, 오른쪽 클릭 = 접기
        DrawRect(_handleRect, brass);
        var c = _handleRect.GetCenter();
        float a = _state == DockState.Docked ? 1 : -1; // 기본 바면 위(펼치기), 확장이면 아래
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, h * a), c + new Vector2(0, -h * a), dark, Mathf.Max(1, Px(2)));
        DrawLine(c + new Vector2(0, -h * a), c + new Vector2(w, h * a), dark, Mathf.Max(1, Px(2)));

        if (_state == DockState.Expanded)
            DrawExpandedPanel(brass, dark);

        if (_listenerError != null)
            DrawString(ThemeDB.FallbackFont, _trainRect.Position + new Vector2(inset, -Px(6)), $"키보드 감지 실패: {_listenerError}",
                HorizontalAlignment.Left, -1, Px(FontDp + 1), new Color(1, 0.4f, 0.4f));
    }

    /// <summary>확장(Expanded) 상태에서 열차 위로 펼쳐지는 구역 상세 뷰 자리표시자 패널.</summary>
    private void DrawExpandedPanel(Color brass, Color dark)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var font = ThemeDB.FallbackFont;
        var panelBg = new Color(0.08f, 0.07f, 0.12f, 0.90f);
        var cardBg = new Color(0.13f, 0.12f, 0.18f, 0.92f);
        float borderW = Mathf.Max(1, Px(2));

        DrawRect(_expandedRect, panelBg);
        DrawRect(_expandedRect, brass, filled: false, width: borderW);

        // 상단 헤더
        float headerH = Px(38);
        DrawLine(_expandedRect.Position + new Vector2(0, headerH),
            new Vector2(_expandedRect.End.X, _expandedRect.Position.Y + headerH),
            new Color(brass.R, brass.G, brass.B, 0.45f), Mathf.Max(1, Px(1)));
        DrawString(font, _expandedRect.Position + new Vector2(Px(14), Px(25)),
            "DesktopRail — 확장 구역 뷰 (Phase 2 상세 뷰 자리표시자)",
            HorizontalAlignment.Left, _expandedRect.Size.X - Px(60), Px(FontDp + 2), new Color(0.95f, 0.88f, 0.72f));

        // 우측 상단 축소 버튼 (v)
        DrawRect(_expandedCloseRect, brass);
        var c = _expandedCloseRect.GetCenter();
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, -h), c + new Vector2(0, h), dark, borderW);
        DrawLine(c + new Vector2(0, h), c + new Vector2(w, -h), dark, borderW);

        // 4개 구역 카드 (2x2 그리드)
        float pad = Px(14);
        float gap = Px(12);
        var content = new Rect2(
            _expandedRect.Position.X + pad,
            _expandedRect.Position.Y + headerH + pad,
            _expandedRect.Size.X - pad * 2,
            _expandedRect.Size.Y - headerH - pad * 2);
        float cardW = (content.Size.X - gap) / 2f;
        float cardH = (content.Size.Y - gap) / 2f;

        for (int g = 0; g < 4; g++)
        {
            int col = g % 2, row = g / 2;
            var card = new Rect2(content.Position.X + col * (cardW + gap), content.Position.Y + row * (cardH + gap), cardW, cardH);
            Color accent = GroupColors[g];
            DrawRect(card, cardBg);
            DrawRect(card, new Color(accent.R, accent.G, accent.B, 0.55f), filled: false, width: Mathf.Max(1, Px(1.5f)));
            DrawRect(new Rect2(card.Position, new Vector2(card.Size.X, Px(4))), accent);

            var group = (KeyGroup)(g + 1);
            double lvl = _buffs[group].Level(now);
            double mult = _buffs[group].Multiplier(now);

            DrawString(font, card.Position + new Vector2(Px(12), Px(26)),
                $"{GroupNames[g]}   ×{mult:0.00}",
                HorizontalAlignment.Left, card.Size.X - Px(24), Px(FontDp + 2), Colors.White);
            DrawString(font, card.Position + new Vector2(Px(12), Px(44)),
                GroupRoles[g],
                HorizontalAlignment.Left, card.Size.X - Px(24), Px(FontDp), new Color(0.78f, 0.78f, 0.84f));

            // 실시간 버프 진행 바
            float barY = card.End.Y - Px(22);
            var barBg = new Rect2(card.Position.X + Px(12), barY, card.Size.X - Px(24), Px(10));
            DrawRect(barBg, new Color(1, 1, 1, 0.08f));
            DrawRect(new Rect2(barBg.Position, new Vector2((float)(barBg.Size.X * lvl), barBg.Size.Y)), accent);
        }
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
                // 접힘 상태(3막대)는 5막대 중 양끝과 가운데(0, 2, 4)를 샘플링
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

                // 피크 홀드 캡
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
    // StatusIndicator에 메뉴를 붙이면 Pressed 신호가 오지 않는다. 그래서 왼쪽·오른쪽 클릭 모두 메뉴를 연다.

    private void SetupTray()
    {
        _menu = new PopupMenu();
        AddChild(_menu);
        _menu.AddItem("열기/접기", (int)MenuId.ToggleOpen);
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
        _menu.SetItemChecked(_menu.GetItemIndex((int)MenuId.AlwaysOnTop), _alwaysOnTop);
        int autoIdx = _menu.GetItemIndex((int)MenuId.Autostart);
        bool exported = !OS.HasFeature("editor");
        _menu.SetItemDisabled(autoIdx, !exported); // 에디터 실행 중에는 Godot 에디터 경로가 등록되므로 막는다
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
            case MenuId.AlwaysOnTop:
                _alwaysOnTop = !_alwaysOnTop;
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, _alwaysOnTop);
                ApplyOverlayStyle(); // Godot가 확장 스타일을 다시 썼을 수 있다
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

    /// <summary>기록이 속한 날짜의 파일에 한 줄 덧붙인다(자정을 넘기면 다음 날 파일로). 시각은 현지 시각.</summary>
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
