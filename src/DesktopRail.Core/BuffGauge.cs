namespace DesktopRail.Core;

/// <summary>
/// 그룹 하나의 버프 게이지(0~1). 입력으로 차고, 마지막 입력 뒤 유지 시간이 지나면 선형으로 줄어든다(GDD 4.4.5).
/// 시간은 호출하는 쪽이 단조 시계 초 단위로 넘긴다.
/// </summary>
public sealed class BuffGauge
{
    public const double DefaultHoldSeconds = 5;   // 5초 유지
    public const double DefaultFadeSeconds = 3;   // 이어서 3초에 걸쳐 0으로
    public const double MaxBonus = 0.5;           // 버프 배율 상한 1.5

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

    /// <summary>now 시점의 게이지(0~1).</summary>
    public double Level(double now)
    {
        double idle = now - _lastInput;
        if (idle <= _hold) return _levelAtLastInput;
        if (idle >= _hold + _fade) return 0;
        return _levelAtLastInput * (1 - (idle - _hold) / _fade);
    }

    /// <summary>버프 배율 = 1 + 0.5 × 게이지.</summary>
    public double Multiplier(double now) => 1 + MaxBonus * Level(now);

    /// <summary>입력 n타를 반영한다. 감소 중이면 그 값에서 다시 오르고 유지 시간이 새로 시작된다.</summary>
    public void AddStrokes(int n, double now)
    {
        if (n <= 0) return;
        _levelAtLastInput = Math.Min(1.0, Level(now) + (double)n / StrokesToFull);
        _lastInput = now;
    }

    /// <summary>타수를 더하지 않고 현재 레벨을 고정한 채 유지 시간을 새로 시작한다(공용 유지용, PHASE3E_TECH 4.2절).</summary>
    public void Touch(double now)
    {
        double cur = Level(now);
        if (cur <= 0) return;
        _levelAtLastInput = cur;
        _lastInput = now;
    }
}
