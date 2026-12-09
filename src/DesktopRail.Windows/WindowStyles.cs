namespace DesktopRail.Windows;

/// <summary>
/// Godot 창에 오버레이용 확장 스타일을 붙인다(docs/PHASE1_TECH.md 7절).
/// Godot가 창 플래그를 바꿀 때 확장 스타일을 다시 쓸 수 있으므로, 창 상태·플래그를 바꾼 뒤마다 다시 호출한다.
/// </summary>
public static class WindowStyles
{
    /// <summary>
    /// 포커스를 빼앗지 않음(NOACTIVATE), 작업표시줄·Alt+Tab에서 숨김(TOOLWINDOW, APPWINDOW 제거),
    /// 클릭 투과를 켜고 끌 수 있게 LAYERED(불투명도 255)를 붙인다.
    /// </summary>
    public static void ApplyOverlayStyle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        long wanted = (ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_LAYERED) & ~Native.WS_EX_APPWINDOW;
        if (wanted == ex) return;

        // 이미 보이는 창은 작업표시줄 단추가 남으므로, 숨긴 채 스타일을 바꾸고 활성화 없이 다시 보인다
        bool addsToolWindow = (ex & Native.WS_EX_TOOLWINDOW) == 0 && Native.IsWindowVisible(hwnd);
        if (addsToolWindow) Native.ShowWindow(hwnd, Native.SW_HIDE);
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(wanted));
        if ((ex & Native.WS_EX_LAYERED) == 0)
            Native.SetLayeredWindowAttributes(hwnd, 0, 255, Native.LWA_ALPHA);
        Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
        if (addsToolWindow) Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
    }

    /// <summary>
    /// 클릭 투과를 켜거나 끈다. 켜면 이 창 위의 클릭이 뒤 창으로 간다. 그리기에는 영향이 없다.
    /// Godot의 WindowSetMousePassthrough는 Windows에서 영역 밖을 그리지 않으므로 대신 쓴다.
    /// </summary>
    /// <returns>오버레이 스타일(LAYERED·NOACTIVATE·TOOLWINDOW)이 누군가에 의해 빠져 있어 다시 걸었으면 true.</returns>
    public static bool SetClickThrough(IntPtr hwnd, bool enabled)
    {
        if (hwnd == IntPtr.Zero) return false;
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        bool restored = false;
        const long overlay = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
        if ((ex & overlay) != overlay)
        {
            // Godot가 창 메시지를 처리하며 확장 스타일을 다시 썼다. 오버레이 스타일부터 되살린다.
            ApplyOverlayStyle(hwnd);
            ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
            restored = true;
        }
        long wanted = enabled ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT;
        if (wanted != ex)
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(wanted));
        return restored;
    }

    /// <summary>
    /// 실행 직후 이 창이 포커스를 가져갔으면, Z 순서상 바로 아래의 일반 창(직전에 쓰던 창)에 되돌려 준다.
    /// Windows는 새로 뜬 창을 활성화하므로 NOACTIVATE를 붙여도 첫 표시 때는 포커스를 가져간다.
    /// </summary>
    /// <returns>포커스를 넘긴 창 핸들, 넘기지 않았으면 0.</returns>
    public static IntPtr ReleaseForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || Native.GetForegroundWindow() != hwnd) return IntPtr.Zero;
        for (IntPtr h = Native.GetWindow(hwnd, Native.GW_HWNDNEXT); h != IntPtr.Zero; h = Native.GetWindow(h, Native.GW_HWNDNEXT))
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.GetWindowTextLength(h) == 0) continue;
            long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0 || (ex & Native.WS_EX_NOACTIVATE) != 0) continue;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            return Native.SetForegroundWindow(h) ? h : IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// 창 위치와 크기를 SetWindowPos 한 번으로 바꾼다(docs/VIEW_RENDER_STUDY.md B2).
    /// 크기와 위치를 따로 바꾸면 그 사이 중간 모양(왼쪽 위 고정으로 늘어나거나 줄어든 창)이 한 번 합성될 수 있다.
    /// Z 순서·활성화는 건드리지 않는다(NOACTIVATE·TOPMOST 유지). 좌표는 Win32 가상 화면 좌표다.
    /// </summary>
    /// <param name="discardOldContents">true면 SWP_NOCOPYBITS: 이전 내용을 새 위치로 복사하지 않는다.</param>
    public static bool SetBounds(IntPtr hwnd, int x, int y, int width, int height, bool discardOldContents)
    {
        if (hwnd == IntPtr.Zero) return false;
        uint flags = Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
        if (discardOldContents) flags |= Native.SWP_NOCOPYBITS;
        return Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, flags);
    }

    /// <summary>
    /// 다음 DWM 합성이 끝날 때까지 기다린다. 리사이즈 직전에 부르면 리사이즈부터 다음 합성까지
    /// 한 화면 갱신 주기만큼의 여유가 생겨, 그 안에 새 크기 프레임을 내보낼 가능성이 커진다.
    /// </summary>
    public static void WaitForComposition() => Native.DwmFlush();

    /// <summary>진단용: 실제 창 영역과 확장 스타일.</summary>
    public static string Describe(IntPtr hwnd)
    {
        Native.GetWindowRect(hwnd, out var r);
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        return $"native=({r.Left},{r.Top})-({r.Right},{r.Bottom}) ex=0x{ex:X} layered={(ex & Native.WS_EX_LAYERED) != 0} transparent={(ex & Native.WS_EX_TRANSPARENT) != 0}";
    }

    public static bool HasOverlayStyle(IntPtr hwnd)
    {
        long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        return (ex & Native.WS_EX_NOACTIVATE) != 0 && (ex & Native.WS_EX_TOOLWINDOW) != 0;
    }

    public readonly record struct ExStyleSnapshot(
        long Raw,
        bool Layered,
        bool ToolWindow,
        bool NoActivate,
        bool AppWindow,
        bool Transparent);

    public static ExStyleSnapshot ReadExStyle(IntPtr hwnd)
    {
        long ex = hwnd == IntPtr.Zero ? 0 : Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        return new ExStyleSnapshot(
            Raw: ex,
            Layered: (ex & Native.WS_EX_LAYERED) != 0,
            ToolWindow: (ex & Native.WS_EX_TOOLWINDOW) != 0,
            NoActivate: (ex & Native.WS_EX_NOACTIVATE) != 0,
            AppWindow: (ex & Native.WS_EX_APPWINDOW) != 0,
            Transparent: (ex & Native.WS_EX_TRANSPARENT) != 0);
    }

    public static IntPtr GetForegroundWindow() => Native.GetForegroundWindow();

    /// <summary>
    /// 메모 입력처럼 키보드가 꼭 필요한 순간에만 이 창을 포그라운드로 올린다(COMPANION_V2_TECH 5.2절).
    /// NOACTIVATE 등 확장 스타일은 바꾸지 않는다. 포그라운드 잠금으로 거부되면 false.
    /// </summary>
    public static bool SetForeground(IntPtr hwnd) => hwnd != IntPtr.Zero && Native.SetForegroundWindow(hwnd);

    /// <summary>입력 종료 후 포커스를 되돌려 줄 창으로 아직 쓸 수 있는지(존재하고 보이는지).</summary>
    public static bool IsValidForegroundTarget(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && Native.IsWindow(hwnd) && Native.IsWindowVisible(hwnd);

    public static bool IsWindowInCurrentProcess(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == (uint)Environment.ProcessId;
    }

    public static bool IsAnyMouseButtonDown() =>
        (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0
        || (Native.GetAsyncKeyState(Native.VK_RBUTTON) & 0x8000) != 0
        || (Native.GetAsyncKeyState(Native.VK_MBUTTON) & 0x8000) != 0;
}

/// <summary>작업표시줄 상태.</summary>
public static class Taskbar
{
    /// <summary>작업표시줄 자동 숨김이 켜져 있으면 true. 이때는 사용 영역이 화면 전체라, 하단에 여백을 남겨야 작업표시줄이 올라온다.</summary>
    public static bool IsAutoHide()
    {
        var data = new Native.APPBARDATA { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.APPBARDATA>() };
        return ((int)Native.SHAppBarMessage(Native.ABM_GETSTATE, ref data).ToUInt32() & Native.ABS_AUTOHIDE) != 0;
    }
}
