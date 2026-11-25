using System.Diagnostics;
using System.Runtime.InteropServices;
using DesktopRail.Core;

namespace DesktopRail.Windows;

/// <summary>
/// 깜빡임 측정용 화면 캡처 탐침(docs/VIEW_RENDER_STUDY.md 11절, --dev-flicker-probe 전용).
/// DWM이 합성한 실제 화면을 GDI BitBlt(CAPTUREBLT)로 짧은 간격으로 캡처해, 축소 회색조 프레임 열을 만든다.
/// 게임 렌더 버퍼가 아니라 화면 결과를 보므로 리사이즈 순간 DWM이 보여 준 빈 화면·늘어난 화면도 잡힌다.
/// 캡처는 별도 스레드에서 정해진 시간 동안만 돈다(상시 실행 금지: CPU를 쓴다).
/// </summary>
public sealed class ScreenStripProbe : IDisposable
{
    private readonly object _gate = new();
    private Thread? _thread;
    private List<FlickerAnalysis.ProbeFrame>? _result;
    private volatile bool _stop;

    public static double NowMs() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    public bool IsRunning => _thread is { IsAlive: true };

    /// <summary>화면 좌표(Win32 가상 화면) 사각형을 durationMs 동안 캡처한다. 이미 돌고 있으면 false.</summary>
    public bool Start(int x, int y, int width, int height, double durationMs, int step = 4)
    {
        if (IsRunning || width <= 0 || height <= 0) return false;
        lock (_gate) _result = null;
        _stop = false;
        double until = NowMs() + durationMs;
        _thread = new Thread(() => Run(x, y, width, height, until, Math.Max(1, step)))
        {
            IsBackground = true,
            Name = "ScreenStripProbe",
        };
        _thread.Start();
        return true;
    }

    /// <summary>끝난 캡처 결과를 한 번 가져간다.</summary>
    public bool TryTakeResult(out List<FlickerAnalysis.ProbeFrame> frames)
    {
        lock (_gate)
        {
            if (_result is null || IsRunning)
            {
                frames = new List<FlickerAnalysis.ProbeFrame>();
                return false;
            }
            frames = _result;
            _result = null;
            return true;
        }
    }

    private void Run(int x, int y, int w, int h, double until, int step)
    {
        var frames = new List<FlickerAnalysis.ProbeFrame>(256);
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        var bmi = new BITMAPINFO
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFO>(),
            biWidth = w,
            biHeight = -h, // 위에서 아래로
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0,
        };
        IntPtr dib = CreateDIBSection(screenDc, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        IntPtr old = SelectObject(memDc, dib);
        try
        {
            int gw = (w + step - 1) / step, gh = (h + step - 1) / step;
            while (!_stop && NowMs() < until)
            {
                if (!BitBlt(memDc, 0, 0, w, h, screenDc, x, y, SRCCOPY | CAPTUREBLT))
                    break;
                double t = NowMs();
                var luma = new byte[gw * gh];
                unsafe
                {
                    byte* p = (byte*)bits;
                    int i = 0;
                    for (int gy = 0; gy < gh; gy++)
                    {
                        byte* row = p + (long)gy * step * w * 4;
                        for (int gx = 0; gx < gw; gx++)
                        {
                            byte* px = row + gx * step * 4; // BGRA
                            luma[i++] = (byte)((px[2] * 54 + px[1] * 183 + px[0] * 19) >> 8);
                        }
                    }
                }
                frames.Add(new FlickerAnalysis.ProbeFrame(t, luma));
            }
        }
        finally
        {
            SelectObject(memDc, old);
            DeleteObject(dib);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
        lock (_gate) _result = frames;
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(500);
    }

    private const uint SRCCOPY = 0x00CC0020;
    private const uint CAPTUREBLT = 0x40000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public uint biSize;
        public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
        public uint bmiColors;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
}

/// <summary>창의 실제 화면 사각형(Win32 좌표). Godot 좌표와 Win32 좌표의 원점 차이를 구할 때 쓴다.</summary>
public static class WindowGeometry
{
    public static bool TryGetRect(IntPtr hwnd, out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var r)) return false;
        x = r.Left; y = r.Top; width = r.Right - r.Left; height = r.Bottom - r.Top;
        return true;
    }
}
