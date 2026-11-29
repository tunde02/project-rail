using System;
using System.Linq;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 창 위치·크기 적용(docs/VIEW_RENDER_STUDY.md B2, 검토 3·9번).
/// 기본은 dwm-sync(합성 동기화 리사이즈): 같으면 아무것도 하지 않고, 다르면 다음 DWM 합성 직후(DwmFlush)에 SetWindowPos 한 번으로
/// 위치와 크기를 함께 바꾼 뒤 Godot DisplayServer가 같은 값을 보고하는지 확인하고(어긋나면 Godot 호출로 되돌림),
/// 같은 메인 루프 안에서 새 크기 프레임을 바로 내보낸다(ForceDraw).
/// --dev-resize=default|b2|b2-nocopy|b2-force|dwm-sync로 비교 측정한다.
/// </summary>
public partial class Main
{
    private enum ResizeMode { Default, B2, B2NoCopy, B2Force, DwmSync, FixedCanvas }

    // 기본은 dwm-sync: 2초 간격 순환 120초(크기 변경 31회) 실측에서 섬광이 default 20회, b2-force 9회, dwm-sync 1회.
    private ResizeMode _resizeMode = ResizeMode.DwmSync;

    private bool IsFixedCanvasMode => _resizeMode == ResizeMode.FixedCanvas;
    private bool IsFixedCanvasActive => IsFixedCanvasMode && _state is DockState.Docked or DockState.Expanded;

    private string ResizeModeName => _resizeMode switch
    {
        ResizeMode.Default => "default",
        ResizeMode.B2NoCopy => "b2-nocopy",
        ResizeMode.B2Force => "b2-force",
        ResizeMode.B2 => "b2",
        ResizeMode.FixedCanvas => "fixed-canvas",
        _ => "dwm-sync",
    };

    private bool InitResizeMode(string[] userArgs)
    {
        // cmd.exe 배치 파일(run.cmd)은 '='를 인자 구분자로 쪼개므로 "--dev-resize=X"와 "--dev-resize X"를 모두 지원한다.
        string? raw = ReadDevOptionValue(userArgs, "--dev-resize");
        if (raw is null)
        {
            _resizeMode = ResizeMode.DwmSync;
            return true;
        }
        switch (raw.ToLowerInvariant())
        {
            case "default": _resizeMode = ResizeMode.Default; break;
            case "b2-nocopy": _resizeMode = ResizeMode.B2NoCopy; break;
            case "b2-force": _resizeMode = ResizeMode.B2Force; break;
            case "b2": _resizeMode = ResizeMode.B2; break;
            case "dwm-sync": _resizeMode = ResizeMode.DwmSync; break;
            case "fixed-canvas": _resizeMode = ResizeMode.FixedCanvas; break;
            default:
                GD.PushError($"알 수 없는 --dev-resize 모드: '{raw}' (허용: default, b2, b2-nocopy, b2-force, dwm-sync, fixed-canvas)");
                GetTree().Quit(2);
                return false;
        }
        GD.Print($"resize-mode: {ResizeModeName}");
        return true;
    }

    private static string? ReadDevOptionValue(string[] args, string flagName)
    {
        string prefix = flagName + "=";
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string v = a[prefix.Length..].Trim();
                return v.Length > 0 ? v : null;
            }
            if (string.Equals(a, flagName, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string next = args[i + 1].Trim();
                if (next.Length > 0 && !next.StartsWith("--", StringComparison.Ordinal))
                    return next;
            }
        }
        return null;
    }

    private void ApplyWindowRect(Rect2I win)
    {
        if (_resizeMode == ResizeMode.Default)
        {
            DisplayServer.WindowSetSize(win.Size);
            DisplayServer.WindowSetPosition(win.Position);
            return;
        }

        // 검토 9번: 위치·크기가 같으면(뷰만 바뀐 전환, 레이아웃 재계산) 창을 건드리지 않는다.
        Vector2I curPos = DisplayServer.WindowGetPosition();
        Vector2I curSize = DisplayServer.WindowGetSize();
        if (curPos == win.Position && curSize == win.Size)
            return;

        IntPtr hwnd = NativeHandle();
        // Godot 좌표는 가장 왼쪽 위 모니터 기준이라 Win32 가상 화면 좌표와 원점이 다를 수 있다(다중 모니터).
        // 현재 창의 두 좌표 차이로 원점 차이를 구해 옮긴다.
        bool ok = WindowGeometry.TryGetRect(hwnd, out int nx, out int ny, out _, out _);
        if (ok)
        {
            if (_resizeMode is ResizeMode.DwmSync or ResizeMode.FixedCanvas)
                WindowStyles.WaitForComposition();
            int ox = nx - curPos.X, oy = ny - curPos.Y;
            ok = WindowStyles.SetBounds(hwnd, win.Position.X + ox, win.Position.Y + oy, win.Size.X, win.Size.Y,
                discardOldContents: _resizeMode == ResizeMode.B2NoCopy);
        }

        if (!ok || DisplayServer.WindowGetSize() != win.Size || DisplayServer.WindowGetPosition() != win.Position)
        {
            GD.PushWarning($"SetWindowPos 결과가 Godot 창 상태와 다름(ok={ok} size={DisplayServer.WindowGetSize()} pos={DisplayServer.WindowGetPosition()} 목표={win}). Godot 호출로 되돌린다.");
            DisplayServer.WindowSetSize(win.Size);
            DisplayServer.WindowSetPosition(win.Position);
        }

        if (_resizeMode is ResizeMode.B2Force or ResizeMode.DwmSync or ResizeMode.FixedCanvas)
            Callable.From(ForceDrawAfterResize).CallDeferred();
    }

    /// <summary>
    /// 리사이즈 직후 새 크기의 프레임을 다음 메인 루프를 기다리지 않고 바로 내보낸다.
    /// QueueRedraw()의 _Draw가 먼저 처리되도록 지연 호출 큐의 뒤에서 부른다.
    /// </summary>
    private void ForceDrawAfterResize() => RenderingServer.ForceDraw();
}
