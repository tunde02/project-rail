using System.Diagnostics;
using System.Runtime.InteropServices;
using DesktopRail.Core;

namespace DesktopRail.Windows;

/// <summary>
/// 전용 스레드의 숨겨진 최상위 창 하나로 데스크탑 이벤트를 받는다(docs/PHASE1_TECH.md 3절).
/// <list type="bullet">
/// <item>전역 키보드: Raw Input(RIDEV_INPUTSINK)으로 포커스와 무관하게 받아 그룹별 입력 수를 센다.
/// 입력을 가로채지 않고 사본만 받으며, 스캔코드는 그룹 판정 뒤 바로 버린다.</item>
/// <item>화면 해상도·작업표시줄 영역 변경, 절전 복귀, 세션 잠금 해제: 창 위치를 다시 계산하라는 신호를 남긴다.</item>
/// </list>
/// 메시지 전용 창(HWND_MESSAGE)은 WM_DISPLAYCHANGE 같은 브로드캐스트를 받지 못해 쓰지 않는다.
/// </summary>
public sealed class DesktopListener : IDisposable
{
    private const string ClassName = "DesktopRail.DesktopListener";

    /// <summary>이 시간 동안 키 이벤트가 없으면 눌림 상태를 비운다(떼기 이벤트를 놓친 경우 대비).
    /// 키를 누르고 있으면 자동 반복 이벤트가 계속 오므로, 이만큼 조용하면 눌린 키가 있을 수 없다.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(30);

    private readonly StrokeCounter _counter;
    private readonly KeyRepeatFilter _filter = new();
    private readonly Stopwatch _sinceLastEvent = new();
    private readonly ManualResetEventSlim _ready = new();
    private Native.WndProc? _wndProc; // GC가 대리자를 수거하지 않게 붙잡아 둔다
    private Thread? _thread;
    private IntPtr _hwnd;
    private Exception? _startError;
    private int _layoutChanged;
    private int _reRegistrations;
    private const int RegistrationTimerId = 1;

    public DesktopListener(StrokeCounter counter) => _counter = counter;

    /// <summary>수신 스레드를 시작한다. 등록에 실패하면 예외를 던진다(호출하는 쪽은 감지 없이 계속 실행한다).</summary>
    public void Start()
    {
        if (_thread != null) throw new InvalidOperationException("이미 시작했다.");
        _thread = new Thread(Run) { IsBackground = true, Name = "DesktopListener" };
        _thread.Start();
        _ready.Wait();
        if (_startError != null) throw _startError;
    }

    /// <summary>마지막 확인 뒤 화면·작업표시줄·절전·잠금 변화가 있었으면 true를 돌려주고 신호를 지운다.</summary>
    public bool ConsumeLayoutChanged() => Interlocked.Exchange(ref _layoutChanged, 0) != 0;

    private void Run()
    {
        try
        {
            CreateSinkWindow();
        }
        catch (Exception e)
        {
            _startError = e;
            _ready.Set();
            return;
        }
        _ready.Set();

        while (Native.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            Native.TranslateMessage(ref msg);
            Native.DispatchMessage(ref msg);
        }
        Cleanup();
    }

    private void CreateSinkWindow()
    {
        var hInstance = Native.GetModuleHandle(null);
        _wndProc = WndProc;
        var wc = new Native.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<Native.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = hInstance,
            lpszClassName = ClassName,
        };
        if (Native.RegisterClassEx(ref wc) == 0)
        {
            int err = Marshal.GetLastWin32Error();
            if (err != 1410) // ERROR_CLASS_ALREADY_EXISTS: 같은 프로세스에서 다시 시작한 경우
                throw new InvalidOperationException($"RegisterClassEx 실패: {err}");
        }

        // 보이지 않는 최상위 팝업 창(WS_VISIBLE 없음, 도구 창이라 작업표시줄에도 안 나온다)
        _hwnd = Native.CreateWindowEx((uint)Native.WS_EX_TOOLWINDOW, ClassName, "", Native.WS_POPUP,
            0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException($"CreateWindowEx 실패: {Marshal.GetLastWin32Error()}");

        if (!RegisterKeyboard())
            throw new InvalidOperationException($"RegisterRawInputDevices 실패: {Marshal.GetLastWin32Error()}");

        Native.WTSRegisterSessionNotification(_hwnd, Native.NOTIFY_FOR_THIS_SESSION); // 실패해도 키보드 감지는 계속한다
        Native.SetTimer(_hwnd, (UIntPtr)RegistrationTimerId, 1000, IntPtr.Zero);
        _sinceLastEvent.Start();
    }

    private bool RegisterKeyboard()
    {
        var device = new[]
        {
            new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = Native.RIDEV_INPUTSINK, hwndTarget = _hwnd },
        };
        return Native.RegisterRawInputDevices(device, 1, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
    }

    /// <summary>
    /// Raw Input 등록은 프로세스 안에서 장치 종류마다 하나뿐이다. Godot가 실행 도중 키보드를 자기 방식(포커스 창 대상,
    /// INPUTSINK 없음)으로 다시 등록하면 우리 등록이 덮어써져 백그라운드 입력이 끊긴다(사람 확인 1-5에서 실측).
    /// 1초마다 확인해 덮어써졌으면 다시 등록한다. 이 창은 Godot가 키보드를 쓰지 않으므로 되찾아도 문제가 없다.
    /// </summary>
    private void EnsureKeyboardRegistration()
    {
        var kb = FindKeyboardRegistration();
        if (kb is { } d && d.hwndTarget == _hwnd && (d.dwFlags & Native.RIDEV_INPUTSINK) != 0) return;
        if (RegisterKeyboard())
            Interlocked.Increment(ref _reRegistrations);
    }

    private static Native.RAWINPUTDEVICE? FindKeyboardRegistration()
    {
        uint count = 0;
        uint size = (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>();
        Native.GetRegisteredRawInputDevices(null, ref count, size);
        if (count == 0) return null;
        var devices = new Native.RAWINPUTDEVICE[count];
        if (Native.GetRegisteredRawInputDevices(devices, ref count, size) == unchecked((uint)-1)) return null;
        foreach (var d in devices.Take((int)count))
            if (d.usUsagePage == 1 && d.usUsage == 6) return d;
        return null;
    }

    /// <summary>진단용: 다른 코드(Godot 등)가 키보드를 포커스 창 대상으로 다시 등록하는 상황을 흉내 낸다.</summary>
    public static void SimulateForeignRegistration()
    {
        var device = new[] { new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = 0, hwndTarget = IntPtr.Zero } };
        Native.RegisterRawInputDevices(device, 1, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
    }

    /// <summary>등록이 덮어써져 다시 등록한 횟수(진단용).</summary>
    public int ReRegistrations => Volatile.Read(ref _reRegistrations);

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case Native.WM_TIMER when wParam == (IntPtr)RegistrationTimerId:
                EnsureKeyboardRegistration();
                return IntPtr.Zero;
            case Native.WM_INPUT:
                HandleRawInput(lParam);
                break; // WM_INPUT도 DefWindowProc에 넘겨 시스템이 정리하게 한다
            case Native.WM_DISPLAYCHANGE:
                MarkLayoutChanged();
                break;
            case Native.WM_SETTINGCHANGE when wParam.ToInt32() == Native.SPI_SETWORKAREA:
                MarkLayoutChanged();
                break;
            case Native.WM_POWERBROADCAST when wParam.ToInt32() == Native.PBT_APMRESUMEAUTOMATIC:
                _filter.Reset();
                MarkLayoutChanged();
                break;
            case Native.WM_WTSSESSION_CHANGE when wParam.ToInt32() is Native.WTS_SESSION_LOCK or Native.WTS_SESSION_UNLOCK:
                _filter.Reset(); // 잠금 중 떼기 이벤트를 놓쳤을 수 있다
                MarkLayoutChanged();
                break;
            case Native.WM_APP_STOP:
                Native.KillTimer(hWnd, (UIntPtr)RegistrationTimerId);
                Native.DestroyWindow(hWnd);
                return IntPtr.Zero;
            case Native.WM_DESTROY:
                Native.PostQuitMessage(0);
                return IntPtr.Zero;
        }
        return Native.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void MarkLayoutChanged() => Interlocked.Exchange(ref _layoutChanged, 1);

    /// <summary>진단용: 이 프로세스의 키보드 Raw Input 등록이 아직 우리 창을 가리키는지와 마지막 키 이벤트 뒤 경과 시간.</summary>
    public string Describe()
    {
        var kb = FindKeyboardRegistration();
        string reg = kb is not { } d ? "keyboard=none"
            : $"keyboard target={(d.hwndTarget == _hwnd ? "ours" : $"0x{d.hwndTarget:X}")} flags=0x{d.dwFlags:X}";
        return $"{reg} reRegistered={ReRegistrations} thread={(_thread?.IsAlive == true ? "alive" : "dead")} lastKey={_sinceLastEvent.Elapsed.TotalSeconds:0}s";
    }

    private unsafe void HandleRawInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)sizeof(Native.RAWINPUTHEADER);
        uint size = 0;
        Native.GetRawInputData(hRawInput, Native.RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0 || size > 1024) return;

        byte* buffer = stackalloc byte[(int)size];
        if (Native.GetRawInputData(hRawInput, Native.RID_INPUT, (IntPtr)buffer, ref size, headerSize) != size) return;

        var header = (Native.RAWINPUTHEADER*)buffer;
        if (header->dwType != Native.RIM_TYPEKEYBOARD) return;
        var kb = (Native.RAWKEYBOARD*)(buffer + headerSize);

        int makeCode = kb->MakeCode;
        bool e0 = (kb->Flags & Native.RI_KEY_E0) != 0;
        bool e1 = (kb->Flags & Native.RI_KEY_E1) != 0;
        bool isBreak = (kb->Flags & Native.RI_KEY_BREAK) != 0;

        if (makeCode == 0xFF || kb->VKey == Native.VK_FAKE) return; // 키보드 오버런, Pause의 가짜 패킷
        if (makeCode == 0 && kb->VKey != 0)
        {
            // 스캔코드 없이 들어온 입력(일부 가상 입력): 가상 키에서 스캔코드를 되짚는다
            uint sc = Native.MapVirtualKey(kb->VKey, Native.MAPVK_VK_TO_VSC_EX);
            makeCode = (int)(sc & 0xFF);
            e0 |= (sc & 0xFF00) == 0xE000;
            if (makeCode == 0) return;
        }

        if (_sinceLastEvent.Elapsed > StaleAfter)
            _filter.Reset();
        _sinceLastEvent.Restart();

        // 세지 않는 키(수식 키, 한/영 등)는 눌림 상태에도 넣지 않는다. 떼기 신호가 없는 한/영 키가 상태에 남지 않게.
        var group = KeyGroupMap.Classify(makeCode, e0, e1);
        if (group == KeyGroup.None) return;
        if (_filter.Accept(makeCode, e0, isBreak))
            _counter.Increment(group);
    }

    private void Cleanup()
    {
        var device = new[]
        {
            new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = Native.RIDEV_REMOVE, hwndTarget = IntPtr.Zero },
        };
        Native.RegisterRawInputDevices(device, 1, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
        Native.UnregisterClass(ClassName, Native.GetModuleHandle(null));
        _hwnd = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_thread == null) return;
        if (_hwnd != IntPtr.Zero)
        {
            Native.WTSUnRegisterSessionNotification(_hwnd);
            Native.PostMessage(_hwnd, Native.WM_APP_STOP, IntPtr.Zero, IntPtr.Zero);
        }
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        _ready.Dispose();
    }
}
