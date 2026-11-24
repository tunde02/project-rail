using Microsoft.Win32;

namespace DesktopRail.Windows;

/// <summary>
/// Windows 시작 시 자동 실행 등록(HKCU Run 키, 관리자 권한 불필요). docs/PHASE1_TECH.md 8절.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "DesktopRail";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    /// <param name="exePath">실행 파일 전체 경로. 공백이 있어도 되게 따옴표로 감싸 저장한다.</param>
    public static void Enable(string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ValueName, $"\"{exePath}\"");
    }

    public static void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
