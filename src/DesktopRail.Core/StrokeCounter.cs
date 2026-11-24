namespace DesktopRail.Core;

/// <summary>
/// 입력 스레드가 그룹별 입력 수를 올리고, 게임 스레드가 비워 가는 잠금 없는 카운터.
/// </summary>
public sealed class StrokeCounter
{
    private readonly int[] _counts = new int[5]; // 인덱스 = KeyGroup, 0(None)은 쓰지 않는다

    public void Increment(KeyGroup group)
    {
        if (group != KeyGroup.None)
            Interlocked.Increment(ref _counts[(int)group]);
    }

    /// <summary>쌓인 수를 가져오고 0으로 되돌린다. 결과 인덱스 0~3 = 그룹 1~4.</summary>
    public int[] Drain()
    {
        var result = new int[4];
        for (int g = 1; g <= 4; g++)
            result[g - 1] = Interlocked.Exchange(ref _counts[g], 0);
        return result;
    }
}
