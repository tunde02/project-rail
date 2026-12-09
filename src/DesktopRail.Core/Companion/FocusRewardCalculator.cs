namespace DesktopRail.Core.Companion;

/// <summary>
/// 포모도로 5분 단위 점진 보상 표의 한 칸(COMPANION_V2_TECH 4절, 오너 결정 D-V2-2).
/// CoinMinutes는 현재 구간 기본 분당 수입(BaseCoinIncomePerMin) 몇 분치인지, FuelRatio는 탱크 용량 대비 보충 비율이다.
/// </summary>
public readonly record struct FocusRewardTier(int SessionWorkMinutes, int Blocks, double CoinMinutes, double FuelRatio)
{
    /// <summary>5분 미만이면 보상이 없다.</summary>
    public bool Eligible => Blocks > 0;
}

/// <summary>실제로 지급한 포모도로 보상(토스트·대사 표시용).</summary>
public sealed record FocusRewardResult(
    int SessionWorkMinutes,
    int Blocks,
    double Coins,
    double FuelAdded,
    double FuelRatio,
    bool TimeCheckPassed)
{
    /// <summary>실제로 금화나 연료가 지급되었는지.</summary>
    public bool Granted => Coins > 1e-9 || FuelAdded > 1e-9;
}

/// <summary>
/// 5분 블록 점진 보상 계산기(순수 함수, COMPANION_V2_TECH 4절 표 기준).
/// - b = min(10, 집중 분 / 5). 5분 미만(b = 0)은 0.
/// - 1 ≤ b ≤ 5: 금화 0.375·b·(b+3)분치(1.5, 3.75, 6.75, 10.5, 15.0), 연료 0.00625·b·(b+3)(2.5%..25%).
///   25분 1회(15.0분치)가 5분×5회(7.5분치)보다 정확히 2배 유리해 짧게 쪼개는 동기가 없다.
/// - 6 ≤ b ≤ 10: 5분마다 +3.0분치 금화·+5% 연료(50분 = 30.0분치·50%). 50분이 상한.
/// 설계서 4절 본문의 "b·(b+1)/30" 표기는 같은 절 표와 어긋나는 오기라 표를 따른다(rail 지시 조건 2).
/// </summary>
public static class FocusRewardCalculator
{
    public const int BlockMinutes = 5;
    public const int MaxBlocks = 10;
    public const int TriangularBlocks = 5;

    /// <summary>보상 자격에 필요한 실제 집중 경과 비율(시스템 시계 앞당김 차단, #3).</summary>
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

    /// <summary>실제 집중 경과가 설정 길이의 95% 이상인지.</summary>
    public static bool PassesActiveTimeCheck(double activeFocusedSeconds, int sessionWorkMinutes) =>
        activeFocusedSeconds + 1e-9 >= Math.Max(0, sessionWorkMinutes) * 60.0 * MinActiveRatio;
}
