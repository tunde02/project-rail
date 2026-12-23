namespace DesktopRail.Core;

public sealed class KeyRepeatFilter
{
    private readonly HashSet<int> _pressed = new();

     public bool Accept(int makeCode, bool e0, bool isBreak)
    {
        int key = e0 ? makeCode | 0xE000 : makeCode;
        if (isBreak)
        {
            _pressed.Remove(key);
            return false;
        }
        return _pressed.Add(key);
    }

     public void Reset() => _pressed.Clear();
}
