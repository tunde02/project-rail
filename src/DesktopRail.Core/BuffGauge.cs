namespace DesktopRail.Core;

public sealed class BuffGauge
{
    public const double DefaultHoldSeconds = 5;    public const double DefaultFadeSeconds = 3;    public const double MaxBonus = 0.5;        
    private readonly double _hold;
    private readonly double _fade;
    private double _levelAtLastInput;
    private double _lastInput = double.NegativeInfinity;

    public BuffGauge(int strokesToFull, double holdSeconds = DefaultHoldSeconds, double fadeSeconds = DefaultFadeSeconds)
    {
        if (strokesToFull <= 0) throw new ArgumentOutOfRangeException(nameof(strokesToFull));
        StrokesToFull = strokesToFull;
        _hold = holdSeconds;
        _fade = fadeSeconds;
    }

    public int StrokesToFull { get; }

     public double Level(double now)
    {
        double idle = now - _lastInput;
        if (idle <= _hold) return _levelAtLastInput;
        if (idle >= _hold + _fade) return 0;
        return _levelAtLastInput * (1 - (idle - _hold) / _fade);
    }

     public double Multiplier(double now) => 1 + MaxBonus * Level(now);

     public void AddStrokes(int n, double now)
    {
        if (n <= 0) return;
        _levelAtLastInput = Math.Min(1.0, Level(now) + (double)n / StrokesToFull);
        _lastInput = now;
    }

     public void Touch(double now)
    {
        double cur = Level(now);
        if (cur <= 0) return;
        _levelAtLastInput = cur;
        _lastInput = now;
    }
}
