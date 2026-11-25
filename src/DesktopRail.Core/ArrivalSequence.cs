using System;

namespace DesktopRail.Core;

/// <summary>
/// 정류장 도착 연출 시퀀스(docs/VIEW_RENDER_STUDY.md 17·19절). 이전 방식(내부 도착 뒤 8초 감속, 고배속 75~100% 선형 접근)을 대체한다.
/// 1배속 기준 화면 움직임 하나(약 2분)를 정의한다.
/// ① 예고: 선로는 기준 속도 v0로 달리고 역 실루엣·신호기·이정표·외곽 풍경이 차례로 지나간다.
/// ② 느린 접근: 정류장이 화면 오른쪽 밖에서 나타나고 화면상 속도를 v0에서 v0×SlowSpeedRatio로 서서히 낮춘다.
/// ③ 감속: 7초 EaseOutCubic으로 화면 가운데에 멈춘다.
/// 현재 속도로 남은 거리를 달리는 데 걸리는 실제 시간(남은 도착 시간)이 시퀀스 길이와 같아지는 순간 시작하고,
/// 진행도는 남은 도착 시간에 맞춰 적응하므로 속도가 도중에 바뀌어도 화면상 정차 순간이 Core 도착 판정과 같은 프레임에 온다.
/// 보이는 속도만 바뀌고 Core 경제 속도·정산 시점은 그대로다.
/// </summary>
public static class ArrivalSequence
{
    /// <summary>1배속 기준 시퀀스 전체 길이(초). 오너 조정값. 예고 구간이 화면 폭 차이를 흡수해 이 길이를 지킨다.</summary>
    public const double SequenceSeconds = 120.0;

    /// <summary>
    /// 접근 구간(느린 접근 + 감속) 길이를 정하는 기준: 감속 시작 속도 v0 × SlowSpeedRatio, 감속 ApproachReferenceBrakeSeconds초일 때의 길이.
    /// 감속을 8초에서 7초로 줄이면서(2026-11-26) 줄어든 1초를 느린 접근에 더하기 위해 기준을 8초로 고정했다.
    /// 실제 감속 시작 속도는 이 길이와 실제 감속 시간에 맞춰 다시 풀린다(1080p 약 0.36 × v0).
    /// </summary>
    public const double SlowSpeedRatio = 0.4;

    public const double ApproachReferenceBrakeSeconds = 8.0;

    /// <summary>
    /// 감속 구간 길이(초). 오너 조정값(8초 → 2026-11-26 7초). 감속 거리 = 감속 시작 속도 × 이 값 / 3(선로 무슬립 C¹ 연속).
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

    /// <summary>
    /// 1배속 시퀀스의 화면상 움직임. 정류장 왼쪽 끝 x = CenterX + 남은 선로 거리.
    /// 예고 중에는 정류장이 화면 밖(EntryX 오른쪽)에 있고, 예고 요소는 같은 선로 거리 좌표에 묶여 함께 움직인다.
    /// </summary>
    public readonly record struct Profile(
        double V0, double EntryX, double CenterX,
        double PreviewSeconds, double SlowSeconds, double SlowEndSpeed,
        double BrakeDistance, double BrakeDurationSeconds)
    {
        public double TotalSeconds => PreviewSeconds + SlowSeconds + BrakeDurationSeconds;
        public double ApproachStartSeconds => PreviewSeconds;
        public double BrakeStartSeconds => PreviewSeconds + SlowSeconds;
        public double PreviewDistance => V0 * PreviewSeconds;
        public double SlowDistance => (V0 + SlowEndSpeed) * 0.5 * SlowSeconds;
        public double TotalDistance => PreviewDistance + SlowDistance + BrakeDistance;

        /// <summary>시퀀스 시각 tau까지 달린 선로 거리(px).</summary>
        public double Traveled(double tau)
        {
            double t = Math.Clamp(tau, 0.0, TotalSeconds);
            if (t <= PreviewSeconds) return V0 * t;
            t -= PreviewSeconds;
            if (t <= SlowSeconds)
            {
                double accel = SlowSeconds > 0 ? (V0 - SlowEndSpeed) / SlowSeconds : 0;
                return PreviewDistance + V0 * t - 0.5 * accel * t * t;
            }
            t -= SlowSeconds;
            double u = BrakeDurationSeconds > 0 ? Math.Clamp(t / BrakeDurationSeconds, 0.0, 1.0) : 1.0;
            double k = 1.0 - u;
            return PreviewDistance + SlowDistance + BrakeDistance * (1.0 - k * k * k);
        }

        /// <summary>정류장까지 남은 선로 거리(px). 0이면 정차 위치.</summary>
        public double Remaining(double tau) => Math.Max(0.0, TotalDistance - Traveled(tau));

        /// <summary>시퀀스 시각 tau의 정류장 x.</summary>
        public double StationX(double tau) => CenterX + Remaining(tau);

        /// <summary>시퀀스 시각 tau에서 선로의 화면 속도(px/시퀀스초). 구간 경계에서 연속.</summary>
        public double Speed(double tau)
        {
            double t = Math.Clamp(tau, 0.0, TotalSeconds);
            if (t <= PreviewSeconds) return PreviewSeconds > 0 || SlowSeconds > 0 ? V0 : SlowEndSpeed;
            t -= PreviewSeconds;
            if (t <= SlowSeconds)
                return SlowSeconds > 0 ? V0 - (V0 - SlowEndSpeed) * t / SlowSeconds : SlowEndSpeed;
            t -= SlowSeconds;
            if (BrakeDurationSeconds <= 0) return 0;
            double u = Math.Clamp(t / BrakeDurationSeconds, 0.0, 1.0);
            double k = 1.0 - u;
            return 3.0 * BrakeDistance / BrakeDurationSeconds * k * k;
        }
    }

    /// <param name="stationWidthPx">정류장 폭(px). 정차 위치는 정류장 가운데가 화면 가운데에 오는 곳.</param>
    /// <param name="sequenceSeconds">전체 길이(초). 접근·감속이 이보다 길면(아주 넓은 화면) 예고 없이 그 길이를 쓴다.</param>
    public static Profile CreateProfile(double scale, double viewportX, double viewportWidth, double stationWidthPx,
        double sequenceSeconds = SequenceSeconds, double baseScrollSpeed = StationApproachMath.BaseScrollSpeed)
    {
        double v0 = baseScrollSpeed * Math.Max(0.01, scale);
        double center = viewportX + viewportWidth * 0.5 - stationWidthPx * 0.5;
        double entry = viewportX + viewportWidth + EntryMarginDp * scale;
        double length = Math.Max(1.0, entry - center);

        // 1) 기준 접근 길이: 감속 시작 속도 v0×SlowSpeedRatio, 감속 ApproachReferenceBrakeSeconds초
        double vRef = v0 * SlowSpeedRatio;
        double refBrakeDist = vRef * ApproachReferenceBrakeSeconds / 3.0;
        double vb = vRef;
        double brakeDist, brakeSec, slowSec;
        if (refBrakeDist < length)
        {
            double refApproach = 2.0 * (length - refBrakeDist) / (v0 + vRef) + ApproachReferenceBrakeSeconds;
            // 2) 같은 접근 길이 안에서 감속을 BrakeSeconds로 두고, 남는 시간은 느린 접근에 더한다.
            //    느린 접근 거리 = length − vb·Tb/3, 시간 Ts = 2·거리/(v0+vb) → vb = (2·length − Ts·v0) / (Ts + 2·Tb/3)
            double tb = BrakeSeconds;
            double ts = refApproach - tb;
            double solved = (2.0 * length - ts * v0) / (ts + 2.0 * tb / 3.0);
            if (solved > 1e-3 && solved < v0)
                vb = solved;
        }
        // 화면이 아주 좁아 감속 거리보다 짧으면 감속만으로 채운다(감속 시작 속도 vb 유지).
        brakeDist = Math.Min(vb * BrakeSeconds / 3.0, length);
        brakeSec = 3.0 * brakeDist / vb;
        double slowDist = length - brakeDist;
        slowSec = slowDist > 0 ? 2.0 * slowDist / (v0 + vb) : 0.0;
        double previewSec = Math.Max(0.0, sequenceSeconds - slowSec - brakeSec);
        return new Profile(v0, entry, center, previewSec, slowSec, vb, brakeDist, brakeSec);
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
        StartTau = 0;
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

    /// <summary>시퀀스를 시작한 시각(예고를 앞에서 건너뛰었으면 0보다 크다).</summary>
    public double StartTau { get; private set; }

    /// <param name="initialRate">시퀀스를 이번 프레임에 시작할 때의 진행 속도(출발 직후면 0, 평소 주행이면 1).</param>
    /// <param name="maxSkipSeconds">
    /// 남은 시간이 시퀀스보다 짧을 때 앞에서 건너뛸 수 있는 최대 길이(보통 예고 구간 길이).
    /// 남은 시간이 접근·감속보다 길면 예고를 앞에서부터 잘라 실시간(진행 속도 1)으로 재생하고,
    /// 그보다 짧으면 예고를 모두 건너뛰고 접근·감속을 압축 재생한다.
    /// </param>
    public void Step(double dt, double totalSeconds, double remainingSeconds, double initialRate = 1.0, double maxSkipSeconds = 0.0)
    {
        if (!Active)
        {
            if (remainingSeconds > totalSeconds) return;
            Active = true;
            Tau = Math.Clamp(totalSeconds - remainingSeconds, 0.0, Math.Max(0.0, maxSkipSeconds));
            StartTau = Tau;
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
