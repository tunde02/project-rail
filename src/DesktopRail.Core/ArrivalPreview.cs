using System;
using System.Collections.Generic;

namespace DesktopRail.Core;

/// <summary>
/// 정류장 도착 예고 연출 배치(docs/VIEW_RENDER_STUDY.md 19절).
/// 선로 위 요소는 "정류장 왼쪽 끝에서 열차 쪽으로 몇 px 앞"(선로 거리)에 놓여, 정류장과 같은 선로 좌표로 움직인다(미끄러짐 없음).
/// 역 실루엣은 원경 깊이로 정류장 남은 거리에 비례해 다가온다(시퀀스 시작 때 화면 오른쪽 밖 → 정차 때 정류장 뒤편).
/// </summary>
public static class ArrivalPreview
{
    public enum Kind
    {
        DistanceSign,   // 이정표(역 이름 도트 표지판)
        OuterSignal,    // 원방 신호기(주의, 노란 등)
        LampPost,       // 역 외곽 가로등
        Warehouse,      // 역 외곽 창고
        HomeSignal,     // 장내 신호기(접근 중 초록, 정차 중 빨강)
        PlatformFence,  // 승강장 끝 울타리
    }

    /// <param name="DistancePx">정류장 왼쪽 끝에서 열차 쪽(왼쪽)으로 떨어진 선로 거리(px). 화면 x = 정류장 x − DistancePx.</param>
    public readonly record struct Item(Kind Kind, double DistancePx);

    /// <summary>예고 구간 선로 거리에 대한 비율로 둔 요소(먼 것부터). 1에 가까울수록 시퀀스 초반에 화면에 들어온다.</summary>
    private static readonly (Kind Kind, double Fraction)[] PreviewFractions =
    {
        (Kind.DistanceSign, 0.92),
        (Kind.OuterSignal, 0.74),
        (Kind.LampPost, 0.55),
        (Kind.LampPost, 0.50),
        (Kind.LampPost, 0.45),
        (Kind.LampPost, 0.40),
        (Kind.Warehouse, 0.28),
    };

    /// <summary>정류장 가까이 고정 거리(dp)로 둔 요소. 정차 중에도 정류장 곁에 남는다.</summary>
    public const double HomeSignalDp = 250.0;
    public const double PlatformFenceDp = 26.0;

    /// <summary>시퀀스 프로파일에 맞춘 예고 요소 목록(먼 것부터). 예고 구간이 없으면 정류장 곁 요소만.</summary>
    public static List<Item> Items(ArrivalSequence.Profile p, double scale)
    {
        var list = new List<Item>(PreviewFractions.Length + 2);
        double dp = p.PreviewDistance;
        if (dp > 1.0)
            foreach (var (kind, f) in PreviewFractions)
                list.Add(new Item(kind, f * dp));
        list.Add(new Item(Kind.HomeSignal, HomeSignalDp * scale));
        list.Add(new Item(Kind.PlatformFence, PlatformFenceDp * scale));
        return list;
    }

    /// <summary>
    /// 역 실루엣의 깊이 배율: 시퀀스 시작(남은 거리 최대) 때 화면 오른쪽 밖(entryX)에 있고 정차 때 restX에 오도록
    /// 남은 선로 거리에 곱하는 값(0~1). 원경 층(0.14~0.30배)과 비슷한 깊이가 된다.
    /// </summary>
    public static double SilhouetteFactor(ArrivalSequence.Profile p, double entryX, double restX) =>
        p.TotalDistance > 1.0 ? Math.Clamp((entryX - restX) / p.TotalDistance, 0.0, 1.0) : 0.0;

    public static double SilhouetteX(ArrivalSequence.Profile p, double tau, double factor, double restX) =>
        restX + factor * p.Remaining(tau);

    /// <summary>
    /// 구간 k에서 가능한 최고 속도 배율: 기관실 최대 레벨 × 승무원 최대(사연 2명 + 일반 1명) × 키보드 버프 최대.
    /// </summary>
    public static double MaxSpeedMultiplier(int section)
    {
        int k = Math.Clamp(section, 0, EconomyRules.SectionDistances.Length - 1);
        double facility = EconomyRules.FacilityMultiplier(ZoneType.Engine, EconomyRules.MaxLevel(ZoneType.Engine, k));
        double crew = 1.0 + EconomyRules.StoryCrewBonus * EconomyRules.MaxStoryCrewPerCar
                          + EconomyRules.GeneralCrewBonus * EconomyRules.MaxGeneralCrewPerCar;
        return facility * crew * (1.0 + BuffGauge.MaxBonus);
    }

    /// <summary>1배속에서 구간 k 정류장 사이를 최고 속도로 달리는 실제 시간(초).</summary>
    public static double MinLegRealSeconds(int section) =>
        EconomyRules.SectionDistances[Math.Clamp(section, 0, EconomyRules.SectionDistances.Length - 1)]
        * EconomyRules.BaseStopMinutes * 60.0 / MaxSpeedMultiplier(section);
}
