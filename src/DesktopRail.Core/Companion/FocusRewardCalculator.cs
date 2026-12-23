namespace DesktopRail.Core.Companion;

public readonly record struct FocusRewardTier(int SessionWorkMinutes, int Blocks, double CoinMinutes, double FuelRatio)
{
     public bool Eligible => Blocks > 0;
}

public sealed record FocusRewardResult(
    int SessionWorkMinutes,
    int Blocks,
    double Coins,
    double FuelAdded,
    double FuelRatio,
    bool TimeCheckPassed)
{
     public bool Granted => Coins > 1e-9 || FuelAdded > 1e-9;
}

public static class FocusRewardCalculator
{
    public const int BlockMinutes = 5;
    public const int MaxBlocks = 10;
    public const int TriangularBlocks = 5;

     public const double MinActiveRatio = 0.95;

    public static FocusRewardTier Calculate(int sessionWorkMinutes)
    {
        int minutes = Math.Max(0, sessionWorkMinutes);
        int b = Math.Min(MaxBlocks, minutes / BlockMinutes);
        if (b <= 0)
            return new FocusRewardTier(minutes, 0, 0.0, 0.0);

        double coinMinutes;
        double fuelRatio;
        if (b <= TriangularBlocks)
        {
            coinMinutes = 0.375 * b * (b + 3);
            fuelRatio = 0.00625 * b * (b + 3);
        }
        else
        {
            coinMinutes = 15.0 + (b - TriangularBlocks) * 3.0;
            fuelRatio = 0.25 + (b - TriangularBlocks) * 0.05;
        }
        return new FocusRewardTier(minutes, b, coinMinutes, fuelRatio);
    }

     public static bool PassesActiveTimeCheck(double activeFocusedSeconds, int sessionWorkMinutes) =>
        activeFocusedSeconds + 1e-9 >= Math.Max(0, sessionWorkMinutes) * 60.0 * MinActiveRatio;
}
