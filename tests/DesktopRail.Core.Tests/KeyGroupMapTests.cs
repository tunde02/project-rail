using DesktopRail.Core;

namespace DesktopRail.Core.Tests;

public class KeyGroupMapTests
{
    [Theory]
    // 그룹 1: 두벌식 자음 자리
    [InlineData(0x10, false, KeyGroup.Fuel)]   // Q (ㅂ)
    [InlineData(0x22, false, KeyGroup.Fuel)]   // G (ㅎ)
    [InlineData(0x2F, false, KeyGroup.Fuel)]   // V (ㅍ)
    // 그룹 2: 두벌식 모음 자리, B(ㅠ) 포함
    [InlineData(0x15, false, KeyGroup.Engine)] // Y (ㅛ)
    [InlineData(0x26, false, KeyGroup.Engine)] // L (ㅣ)
    [InlineData(0x30, false, KeyGroup.Engine)] // B (ㅠ)
    [InlineData(0x32, false, KeyGroup.Engine)] // M (ㅡ)
    // 그룹 3: 제어 키
    [InlineData(0x39, false, KeyGroup.Inn)]    // Space
    [InlineData(0x1C, false, KeyGroup.Inn)]    // Enter
    [InlineData(0x1C, true, KeyGroup.Inn)]     // 키패드 Enter
    [InlineData(0x0E, false, KeyGroup.Inn)]    // Backspace
    [InlineData(0x48, true, KeyGroup.Inn)]     // ↑
    [InlineData(0x53, true, KeyGroup.Inn)]     // Delete
    // 그룹 4: 숫자·기호·기능 키, 숫자 키패드
    [InlineData(0x02, false, KeyGroup.Workshop)] // 1
    [InlineData(0x0C, false, KeyGroup.Workshop)] // -
    [InlineData(0x35, false, KeyGroup.Workshop)] // /
    [InlineData(0x3B, false, KeyGroup.Workshop)] // F1
    [InlineData(0x48, false, KeyGroup.Workshop)] // 키패드 8 (E0 없는 0x48)
    [InlineData(0x35, true, KeyGroup.Workshop)]  // 키패드 /
    // 세지 않음
    [InlineData(0x2A, false, KeyGroup.None)]   // 왼쪽 Shift
    [InlineData(0x36, false, KeyGroup.None)]   // 오른쪽 Shift
    [InlineData(0x1D, false, KeyGroup.None)]   // 왼쪽 Ctrl
    [InlineData(0x38, true, KeyGroup.None)]    // 오른쪽 Alt (한/영 키로 쓰이는 경우)
    [InlineData(0x72, false, KeyGroup.None)]   // 한/영
    [InlineData(0x5B, true, KeyGroup.None)]    // 왼쪽 Win
    [InlineData(0x2A, true, KeyGroup.None)]    // 가짜 Shift (방향키와 함께 오는 E0 2A)
    [InlineData(0x45, false, KeyGroup.None)]   // NumLock
    [InlineData(0x46, false, KeyGroup.None)]   // ScrollLock
    [InlineData(0x37, true, KeyGroup.None)]    // PrintScreen
    [InlineData(0x30, true, KeyGroup.None)]    // 볼륨 올림 (E0 30, B와 같은 make code)
    [InlineData(0x2E, true, KeyGroup.None)]    // 볼륨 내림 (E0 2E, C와 같은 make code)
    [InlineData(0x22, true, KeyGroup.None)]    // 재생/일시정지
    [InlineData(0x5D, true, KeyGroup.None)]    // Menu
    public void Classify_UsesPhysicalPosition(int makeCode, bool e0, KeyGroup expected)
    {
        Assert.Equal(expected, KeyGroupMap.Classify(makeCode, e0));
    }

    [Fact]
    public void Pause_IsNotCounted()
    {
        Assert.Equal(KeyGroup.None, KeyGroupMap.Classify(0x1D, e0: false, e1: true));
    }

    [Fact]
    public void EveryLetterKey_HasAGroup()
    {
        int[] letters = { 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19,
                          0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26,
                          0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32 };
        Assert.Equal(26, letters.Length);
        Assert.Equal(14, letters.Count(k => KeyGroupMap.Classify(k, false) == KeyGroup.Fuel));
        Assert.Equal(12, letters.Count(k => KeyGroupMap.Classify(k, false) == KeyGroup.Engine));
    }
}
