using System;

namespace DesktopRail.Core;

/// <summary>
/// 정류장 도착 연출 시퀀스(docs/VIEW_RENDER_STUDY.md 17절). 이전 방식(내부 도착 뒤 8초 감속, 고배속 75~100% 선형 접근)을 대체한다.
/// 1배속 기준으로 "정류장이 화면 오른쪽 밖에서 나타나 일정 속도로 다가오다가 감속해 화면 가운데에 멈추는" 화면상 움직임 하나를 정의하고,
/// 현재 속도로 남은 거리를 달리는 데 걸리는 실제 시간(남은 도착 시간)이 시퀀스 길이와 같아지는 순간 시퀀스를 시작한다.
/// 진행도는 남은 도착 시간에 맞춰 적응하므로, 속도가 도중에 바뀌어도 화면상 정차 순간이 Core 도착 판정과 같은 프레임에 온다.
/// 속도가 일정하면 진행 속도는 정확히 1(실시간)이라 배속·버프와 관계없이 화면 연출이 같다.
/// </summary>
public static class ArrivalSequence
{
    /// <summary>
    /// 감속 구간 길이(초). 기존 오너 조정값(8초)을 그대로 쓴다. 감속 거리 = v0 × 이 값 / 3(선로 무슬립 C¹ 연속).
    /// 값은 StationApproachMath.DefaultBrakeDurationSeconds 한곳에서 바꾼다.
    /// </summary>
    public static double BrakeSeconds => StationApproachMath.DefaultBrakeDurationSeconds;

    /// <summary>정류장이 나타나는 위치: 정류장 왼쪽 끝이 화면 오른쪽 끝에서 이만큼(dp) 바깥. 완전히 화면 밖에서 들어온다.</summary>
    public const double EntryMarginDp = 16.0;

    /// <summary>시퀀스 시작 전 이 시간(초) 동안 선로 속도를 버프 배율(v0×m)에서 기준 속도(v0)로 부드럽게 맞춘다.</summary>
    public const double PreRollSeconds = 2.0;

    /// <summary>진행 속도(rate)가 목표로 따라가는 시간 상수(초). 출발 가속·연료 정지·버프 변화 때 화면 속도가 튀지 않게 한다.</summary>
    public const double RateSmoothingSeconds = 0.5;

    /// <summary>진행 속도 상한. 남은 시간이 매우 짧을 때(오프라인 복귀 직후 등) 비현실적인 속도를 막는다(그 이상은 도착 시 맞춤).</summary>
    public const double MaxRate = 12.0;

    /// <summary>1배속 시퀀스의 화면상 움직임. x는 정류장 왼쪽 끝(px).</summary>
    public readonly record struct Profile(double V0, double EntryX, double CenterX, double BrakeDistance, double CruiseSeconds, double BrakeDurationSeconds)
    {
        public double TotalSeconds => CruiseSeconds + BrakeDurationSeconds;

        /// <summary>시퀀스 시각 tau(초)의 정류장 x.</summary>
        public double StationX(double tau)
        {
            double t = Math.Clamp(tau, 0.0, TotalSeconds);
            if (t < CruiseSeconds) return EntryX - V0 * t;
            double u = BrakeDurationSeconds > 0 ? Math.Clamp((t - CruiseSeconds) / BrakeDurationSeconds, 0.0, 1.0) : 1.0;
            double k = 1.0 - u;
            return CenterX + BrakeDistance * k * k * k;
        }

        /// <summary>시퀀스 시각 tau에서 정류장(=선로)의 화면 속도 크기(px/시퀀스초). 감속 시작점에서 V0와 연속.</summary>
        public double Speed(double tau)
        {
            double t = Math.Clamp(tau, 0.0, TotalSeconds);
            if (t < CruiseSeconds) return V0;
            if (BrakeDurationSeconds <= 0) return 0;
            double u = Math.Clamp((t - CruiseSeconds) / BrakeDurationSeconds, 0.0, 1.0);
            double k = 1.0 - u;
            return 3.0 * BrakeDistance / BrakeDurationSeconds * k * k;
        }
    }

    /// <param name="stationWidthPx">정류장 폭(px). 정차 위치는 정류장 가운데가 화면 가운데에 오는 곳.</param>
    public static Profile CreateProfile(double scale, double viewportX, double viewportWidth, double stationWidthPx,
        double baseScrollSpeed = StationApproachMath.BaseScrollSpeed)
    {
        double v0 = baseScrollSpeed * Math.Max(0.01, scale);
        double center = viewportX + viewportWidth * 0.5 - stationWidthPx * 0.5;
        double entry = viewportX + viewportWidth + EntryMarginDp * scale;
        double length = Math.Max(1.0, entry - center);
        // 화면이 좁아 감속 거리가 전체보다 길면 감속만으로 채우고, 시작 속도 v0 연속을 위해 감속 시간을 줄인다.
        double brakeDist = Math.Min(v0 * BrakeSeconds / 3.0, length);
        double brakeSec = 3.0 * brakeDist / v0;
        double cruiseSec = (length - brakeDist) / v0;
        return new Profile(v0, entry, center, brakeDist, cruiseSec, brakeSec);
    }

    /// <summary>
    /// 현재 속도로 남은 거리를 달리는 데 걸리는 실제 시간(초). 주행 중이 아니거나 속도가 0이면 무한대.
    /// Core: DistanceProgress += speed × (sim분 / BaseStopMinutes), sim초 = 실제초 × simSpeedScale.
    /// </summary>
    public static double RemainingRealSeconds(double remainingDistance, double speedMultiplier, double simSpeedScale, bool running)
    {
        if (!running || speedMultiplier <= 1e-9 || simSpeedScale <= 1e-9) return double.PositiveInfinity;
        return Math.Max(0.0, remainingDistance) * EconomyRules.BaseStopMinutes * 60.0 / (speedMultiplier * simSpeedScale);
    }

    /// <summary>
    /// 시퀀스 밖 주행 중 선로 속도 배율. 평소에는 버프 배율 m, 시퀀스 시작 PreRollSeconds 전부터 1로 맞춘다
    /// (시퀀스는 1배속 기준 화면이므로 시작 순간 선로가 v0로 달리고 있어야 정류장과 미끄러지지 않는다).
    /// </summary>
    public static double PreRollSpeedFactor(double speedMultiplier, double remainingSeconds, double totalSeconds)
    {
        if (double.IsInfinity(remainingSeconds)) return speedMultiplier;
        double w = Math.Clamp((totalSeconds + PreRollSeconds - remainingSeconds) / PreRollSeconds, 0.0, 1.0);
        return speedMultiplier + (1.0 - speedMultiplier) * w;
    }
}

/// <summary>
/// 도착 시퀀스 진행도 추적(순수 상태). 매 프레임 남은 도착 시간 R을 받아 시퀀스 시각 tau를 진행한다.
/// 목표 진행 속도 = (전체 − tau) / R: 속도가 일정하면 1, 도중에 빨라지거나 느려지면 그만큼 조정되어 R → 0일 때 tau → 전체.
/// </summary>
public sealed class ArrivalSequenceTracker
{
    private const double Frame60 = 1.0 / 60.0;

    public bool Active { get; private set; }
    public double Tau { get; private set; }
    public double Rate { get; private set; }

    /// <summary>출발·초기화: 시퀀스를 끈다.</summary>
    public void Reset()
    {
        Active = false;
        Tau = 0;
        Rate = 0;
    }

    /// <summary>Core 도착 판정 순간: 정차 위치로 맞춘다(진행이 조금 늦었으면 여기서 따라잡는다).</summary>
    public void CompleteOnArrival(double totalSeconds)
    {
        Active = true;
        Tau = totalSeconds;
        Rate = 0;
    }

    /// <summary>
    /// 큰 dt·오프라인 복귀·접힘 해제: 연출 없이 현재 상태로 맞춘다.
    /// 남은 시간이 시퀀스 안이면 그 위치에서 이어 가고(진행 속도 1), 아니면 시퀀스 밖.
    /// </summary>
    public void SnapTo(double totalSeconds, double remainingSeconds)
    {
        if (remainingSeconds <= totalSeconds)
        {
            Active = true;
            Tau = Math.Clamp(totalSeconds - remainingSeconds, 0.0, totalSeconds);
            Rate = 1.0;
        }
        else
        {
            Reset();
        }
    }

    /// <param name="initialRate">시퀀스를 이번 프레임에 시작할 때의 진행 속도(출발 직후면 0, 평소 주행이면 1).</param>
    public void Step(double dt, double totalSeconds, double remainingSeconds, double initialRate = 1.0)
    {
        if (!Active)
        {
            if (remainingSeconds > totalSeconds) return;
            // 남은 시간이 시퀀스보다 짧아도(첫 역, 고배속, 출발 직후) 처음부터 재생하고 진행 속도로 압축한다.
            Active = true;
            Tau = 0;
            Rate = Math.Max(0.0, initialRate);
        }

        if (Tau >= totalSeconds) return;
        double target = double.IsInfinity(remainingSeconds)
            ? 0.0
            : (totalSeconds - Tau) / Math.Max(remainingSeconds, 1e-3);
        target = Math.Clamp(target, 0.0, ArrivalSequence.MaxRate);
        // 남은 시간이 짧을수록 평활을 줄여 도착 순간까지 따라잡는다(끝은 감속 구간이라 속도 변화가 눈에 띄지 않는다).
        double smoothing = Math.Min(ArrivalSequence.RateSmoothingSeconds, Math.Max(Frame60, remainingSeconds * 0.25));
        double k = 1.0 - Math.Exp(-Math.Max(0.0, dt) / smoothing);
        Rate += (target - Rate) * k;
        Tau = Math.Min(totalSeconds, Tau + Rate * dt);
    }
}
