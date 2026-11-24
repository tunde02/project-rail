namespace DesktopRail.Core;

/// <summary>
/// 키를 누른 채 OS가 보내는 자동 반복을 걸러 낸다. 떼기 전에 다시 온 누름은 세지 않는다(GDD 4.4.5).
/// 한 스레드(입력 스레드)에서만 호출한다.
/// </summary>
public sealed class KeyRepeatFilter
{
    private readonly HashSet<int> _pressed = new();

    /// <returns>새로 눌린 키면 true(1타로 센다), 자동 반복이거나 떼기면 false.</returns>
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

    /// <summary>포커스·세션이 바뀌어 떼기 이벤트를 놓쳤을 수 있을 때 상태를 비운다.</summary>
    public void Reset() => _pressed.Clear();
}
