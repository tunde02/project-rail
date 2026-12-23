namespace DesktopRail.Core;

public static class KeyGroupMap
{
     private static readonly HashSet<int> FuelKeys = new() { 0x10, 0x11, 0x12, 0x13, 0x14, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x2C, 0x2D, 0x2E, 0x2F };

     private static readonly HashSet<int> EngineKeys = new() { 0x15, 0x16, 0x17, 0x18, 0x19, 0x23, 0x24, 0x25, 0x26, 0x30, 0x31, 0x32 };

     private static readonly HashSet<int> InnKeys = new() { 0x01, 0x0E, 0x0F, 0x1C, 0x39 };

     private static readonly HashSet<int> InnKeysE0 = new() { 0x1C, 0x48, 0x4B, 0x4D, 0x50, 0x52, 0x53, 0x47, 0x4F, 0x49, 0x51 };

     private const int KeypadDivideE0 = 0x35;

     private static readonly HashSet<int> IgnoredKeys = new() { 0x1D, 0x2A, 0x36, 0x38, 0x3A, 0x45, 0x46, 0x71, 0x72, 0xF1, 0xF2 };

       public static KeyGroup Classify(int makeCode, bool e0, bool e1 = false)
    {
        if (e1)
            return KeyGroup.None;
        if (e0)
        {
            if (InnKeysE0.Contains(makeCode)) return KeyGroup.Inn;
            if (makeCode == KeypadDivideE0) return KeyGroup.Workshop;
            return KeyGroup.None;
        }
        if (IgnoredKeys.Contains(makeCode)) return KeyGroup.None;
        if (FuelKeys.Contains(makeCode)) return KeyGroup.Fuel;
        if (EngineKeys.Contains(makeCode)) return KeyGroup.Engine;
        if (InnKeys.Contains(makeCode)) return KeyGroup.Inn;
        return KeyGroup.Workshop;
    }
}
