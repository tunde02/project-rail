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
