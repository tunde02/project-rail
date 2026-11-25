using DesktopRail.Core;
using DesktopRail.Windows;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 오너 실기 피드백 1차 #3: DesktopListener가 키보드와 마우스 Raw Input(RIDEV_INPUTSINK)을
/// 충돌 없이 동시에 등록·유지하는지 Win32 실측으로 검증한다(가상 입력 미발생).
/// </summary>
public sealed class DesktopListenerRegistrationTests
{
    [Fact]
    public void DesktopListener_RegistersBothKeyboardAndMouseRawInputSink()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var counter = new StrokeCounter();
        using var listener = new DesktopListener(counter);
        listener.Start();

        string desc = listener.Describe();
        Assert.Contains("keyboard target=ours", desc);
        Assert.Contains("flags=0x100", desc);
        Assert.Contains("mouse target=ours", desc);
        Assert.Contains("thread=alive", desc);
        Assert.Empty(listener.DrainMiddleClicks());
    }
}
