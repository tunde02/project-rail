using DesktopRail.Core;
using DesktopRail.Windows;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// DesktopListener가 키보드 Raw Input(RIDEV_INPUTSINK)을 등록·유지하는지 Win32 실측으로 검증한다(가상 입력 미발생).
/// 마우스 Raw Input(휠클릭 반투명 토글용)은 2026-11-26 반투명 제거와 함께 등록하지 않는다.
/// </summary>
public sealed class DesktopListenerRegistrationTests
{
    [Fact]
    public void DesktopListener_RegistersKeyboardRawInputSinkOnly()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var counter = new StrokeCounter();
        using var listener = new DesktopListener(counter);
        listener.Start();

        string desc = listener.Describe();
        Assert.Contains("keyboard target=ours", desc);
        Assert.Contains("flags=0x100", desc);
        Assert.Contains("mouse=none", desc); // 마우스 Raw Input 미등록(AGENTS.md: 마우스 입력은 건드리지 않는다)
        Assert.Contains("thread=alive", desc);
    }
}
