namespace DesktopRail.Core;

public sealed class StrokeCounter
{
    private readonly int[] _counts = new int[5];

    public void Increment(KeyGroup group)
    {
        if (group != KeyGroup.None)
            Interlocked.Increment(ref _counts[(int)group]);
    }

     public int[] Drain()
    {
        var result = new int[4];
        for (int g = 1; g <= 4; g++)
            result[g - 1] = Interlocked.Exchange(ref _counts[g], 0);
        return result;
    }
}
