namespace DesktopRail.Core;

/// <summary>
/// 물리 키 위치(스캔코드 세트 1)로 키 그룹을 정한다. 한/영 상태와 자판 배열에 상관없다.
/// 규칙은 docs/PHASE1_TECH.md 4절.
/// </summary>
public static class KeyGroupMap
{
    // 두벌식 자음 자리: Q W E R T / A S D F G / Z X C V
    private static readonly HashSet<int> FuelKeys = new() { 0x10, 0x11, 0x12, 0x13, 0x14, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x2C, 0x2D, 0x2E, 0x2F };

    // 두벌식 모음 자리: Y U I O P / H J K L / B N M (B = ㅠ는 모음이라 여기)
    private static readonly HashSet<int> EngineKeys = new() { 0x15, 0x16, 0x17, 0x18, 0x19, 0x23, 0x24, 0x25, 0x26, 0x30, 0x31, 0x32 };

    // E0 없는 제어 키: Esc, Backspace, Tab, Enter, Space
    private static readonly HashSet<int> InnKeys = new() { 0x01, 0x0E, 0x0F, 0x1C, 0x39 };

    // E0 붙은 제어 키: 키패드 Enter, 방향키, Insert/Delete/Home/End/PgUp/PgDn
    private static readonly HashSet<int> InnKeysE0 = new() { 0x1C, 0x48, 0x4B, 0x4D, 0x50, 0x52, 0x53, 0x47, 0x4F, 0x49, 0x51 };

    // E0 붙은 4그룹 키: 키패드 / 하나뿐. 나머지 E0 키(Win, Menu, 미디어·볼륨·브라우저 키, PrintScreen 등)는 세지 않는다.
    private const int KeypadDivideE0 = 0x35;

    // E0 없는 세지 않는 키: Ctrl, Shift(좌우), Alt, CapsLock, NumLock, ScrollLock, 한자(0x71·0xF1), 한/영(0x72·0xF2)
    private static readonly HashSet<int> IgnoredKeys = new() { 0x1D, 0x2A, 0x36, 0x38, 0x3A, 0x45, 0x46, 0x71, 0x72, 0xF1, 0xF2 };

    /// <param name="makeCode">스캔코드(make code).</param>
    /// <param name="e0">E0 접두(확장 키) 여부.</param>
    /// <param name="e1">E1 접두 여부(Pause 키).</param>
    public static KeyGroup Classify(int makeCode, bool e0, bool e1 = false)
    {
        if (e1)
            return KeyGroup.None; // Pause/Break: 떼기 신호가 없고 타이핑과 무관
        if (e0)
        {
            if (InnKeysE0.Contains(makeCode)) return KeyGroup.Inn;
            if (makeCode == KeypadDivideE0) return KeyGroup.Workshop;
            return KeyGroup.None; // 오른쪽 Ctrl/Alt(한자·한/영), Win, Menu, 가짜 Shift, 미디어·볼륨 키, PrintScreen
        }
        if (IgnoredKeys.Contains(makeCode)) return KeyGroup.None;
        if (FuelKeys.Contains(makeCode)) return KeyGroup.Fuel;
        if (EngineKeys.Contains(makeCode)) return KeyGroup.Engine;
        if (InnKeys.Contains(makeCode)) return KeyGroup.Inn;
        return KeyGroup.Workshop; // 숫자 줄, 기호, F 키, 숫자 키패드, 그 밖의 키
    }
}
