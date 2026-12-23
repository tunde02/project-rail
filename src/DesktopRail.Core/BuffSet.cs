namespace DesktopRail.Core;

public sealed class BuffSet
{
    public static readonly int[] StrokesToFull = { 40, 40, 40, 40 };

    private readonly BuffGauge[] _gauges;
    private readonly Random _rng;

    public BuffSet(
        double holdSeconds = BuffGauge.DefaultHoldSeconds,
        double fadeSeconds = BuffGauge.DefaultFadeSeconds,
        Random? rng = null)
    {
        _gauges = StrokesToFull.Select(n => new BuffGauge(n, holdSeconds, fadeSeconds)).ToArray();
        _rng = rng ?? new Random();
    }

    public BuffGauge this[KeyGroup group] => _gauges[(int)group - 1];

     public void Add(int[] strokes, double now)
    {
        for (int i = 0; i < 4; i++)
            _gauges[i].AddStrokes(strokes[i], now);
    }

        public int[] AddRandom(int totalStrokes, double now)
    {
        var dealt = new int[4];
        if (totalStrokes <= 0) return dealt;

        for (int g = 0; g < 4; g++)
            _gauges[g].Touch(now);

        for (int i = 0; i < totalStrokes; i++)
            dealt[_rng.Next(4)]++;

        for (int g = 0; g < 4; g++)
        {
            if (dealt[g] > 0)
                _gauges[g].AddStrokes(dealt[g], now);
        }

        return dealt;
    }
}
