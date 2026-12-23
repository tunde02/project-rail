using System;
using System.Linq;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

public partial class Main
{
    private enum ResizeMode { Default, B2, B2NoCopy, B2Force, DwmSync, FixedCanvas }

     private ResizeMode _resizeMode = ResizeMode.FixedCanvas;

    private bool IsFixedCanvasMode => _resizeMode == ResizeMode.FixedCanvas;
    private bool IsFixedCanvasActive => IsFixedCanvasMode && _state is DockState.Docked or DockState.Expanded;

    private string ResizeModeName => _resizeMode switch
    {
        ResizeMode.Default => "default",
        ResizeMode.B2NoCopy => "b2-nocopy",
        ResizeMode.B2Force => "b2-force",
        ResizeMode.B2 => "b2",
        ResizeMode.DwmSync => "dwm-sync",
        _ => "fixed-canvas",
    };

    private bool InitResizeMode(string[] userArgs)
    {
             string? raw = ReadDevOptionValue(userArgs, "--dev-resize");
        if (raw is null)
        {
            _resizeMode = ResizeMode.FixedCanvas;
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

             Vector2I curPos = DisplayServer.WindowGetPosition();
        Vector2I curSize = DisplayServer.WindowGetSize();
        if (curPos == win.Position && curSize == win.Size)
            return;

        IntPtr hwnd = NativeHandle();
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

        private void ForceDrawAfterResize() => RenderingServer.ForceDraw();
}
