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
    private static readonly Vector2 TrainDp = new(420, 72);
    private const int MarginDp = 24;
    private const int HandleDp = 22;
    private const int HandleHitDp = 40; // 손잡이를 누르는 영역은 그림보다 넓게(22dp는 빗나가기 쉬웠다, 사람 확인 3-1)
    private const int FontDp = 11;
    private const int AutoHideGap = 2; // 작업표시줄 자동 숨김일 때 하단에 남기는 여백(px)

    private const string InstanceMutexName = @"Local\DesktopRail.Phase1";

    private static readonly string[] GroupNames = { "연료실", "기관실", "여관", "공방" };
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

        // 게이지 표시는 초당 5번이면 충분하다(유휴 시 CPU 사용을 낮추기 위해)
        _redrawTimer += delta;
        if (_redrawTimer >= 0.2)
        {
            _redrawTimer = 0;
            QueueRedraw();
        }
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
        }
        else
        {
            var train = TrainDp * _scale;
            _trainRect = new Rect2(Px(MarginDp), win.Size.Y - train.Y - Px(8), train.X, train.Y);
            float handle = Px(HandleDp);
            _handleRect = new Rect2(_trainRect.End.X - handle - Px(4), _trainRect.Position.Y + Px(4), handle, handle);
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
        bool overInteractive = _trainRect.HasPoint(local);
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

    // ---- 그리기(자리표시자) ----

    public override void _Draw()
    {
        var brass = new Color(0.72f, 0.55f, 0.28f);
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.92f);

        DrawRect(_trainRect, dark);
        DrawRect(_trainRect, brass, filled: false, width: Mathf.Max(1, Px(2)));

        if (_state == DockState.Collapsed)
        {
            float pad = Px(10);
            DrawGaugeBars(new Rect2(pad, pad * 1.4f, _trainRect.Size.X - pad * 2, _trainRect.Size.Y - pad * 2.8f), compact: true);
            return;
        }

        float inset = Px(10);
        DrawGaugeBars(new Rect2(_trainRect.Position + new Vector2(inset, inset),
            new Vector2(_trainRect.Size.X - _handleRect.Size.X - inset * 3, _trainRect.Size.Y - inset * 2)), compact: false);

        // 손잡이: 왼쪽 클릭 = 확장/기본 바, 오른쪽 클릭 = 접기
        DrawRect(_handleRect, brass);
        var c = _handleRect.GetCenter();
        float a = _state == DockState.Docked ? 1 : -1; // 기본 바면 위(펼치기), 확장이면 아래
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, h * a), c + new Vector2(0, -h * a), dark, Mathf.Max(1, Px(2)));
        DrawLine(c + new Vector2(0, -h * a), c + new Vector2(w, h * a), dark, Mathf.Max(1, Px(2)));

        if (_listenerError != null)
            DrawString(ThemeDB.FallbackFont, _trainRect.Position + new Vector2(inset, -Px(6)), $"키보드 감지 실패: {_listenerError}",
                HorizontalAlignment.Left, -1, Px(FontDp + 1), new Color(1, 0.4f, 0.4f));
    }

    private void DrawGaugeBars(Rect2 area, bool compact)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var font = ThemeDB.FallbackFont;
        int fontSize = Px(FontDp);
        float rowH = area.Size.Y / 4f;
        float labelW = compact ? 0 : Px(52);
        float valueW = compact ? 0 : Px(44);
        for (int i = 0; i < 4; i++)
        {
            var group = (KeyGroup)(i + 1);
            double level = _buffs[group].Level(now);
            float y = area.Position.Y + rowH * i;
            float barX = area.Position.X + labelW;
            float barW = area.Size.X - labelW - valueW;
            var back = new Rect2(barX, y + 2, barW, rowH - 4);
            DrawRect(back, new Color(1, 1, 1, 0.08f));
            DrawRect(new Rect2(back.Position, new Vector2((float)(barW * level), back.Size.Y)), GroupColors[i]);
            if (!compact)
            {
                DrawString(font, new Vector2(area.Position.X, y + rowH - 3), GroupNames[i], HorizontalAlignment.Left, -1, fontSize, Colors.White);
                DrawString(font, new Vector2(barX + barW + 4, y + rowH - 3), $"×{_buffs[group].Multiplier(now):0.00}",
                    HorizontalAlignment.Left, -1, fontSize, Colors.White);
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
