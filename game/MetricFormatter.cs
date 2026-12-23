using System;
using DesktopRail.Core;

namespace DesktopRail.Game;

/// <summary>
/// Core의 MetricId / MetricDelta 원시 수치를 한국어 UI 문자열로 포맷하는 전담 포매터(docs/PHASE3B2_TECH.md 5.2절, L1).
/// </summary>
public static class MetricFormatter
{
    public static string FormatLabel(MetricId id) => id switch
    {
        MetricId.FuelProductionPerMin => "연료 생산",
        MetricId.ZoneProductionMultiplier => "구역 배율",
        MetricId.TrainSpeedMultiplier => "주행 속도",
        MetricId.FuelBurnPerMin => "연료 소비",
        MetricId.RestartFuelThreshold => "재출발 연료",
        MetricId.TotalSeats => "총 좌석",
        MetricId.FarePerStop => "정차당 운임",
        MetricId.GearProductionPerMin => "톱니 생산",
        MetricId.GearStorageCapacity => "공방 창고",
        MetricId.LoadMultiplier => "하중",
        MetricId.FuelTankCapacity => "탱크 용량",
        _ => id.ToString(),
    };

    public static string FormatShortLabel(MetricId id) => id switch
    {
        MetricId.FuelProductionPerMin => "연료",
        MetricId.ZoneProductionMultiplier => "배율",
        MetricId.TrainSpeedMultiplier => "속도",
        MetricId.FuelBurnPerMin => "소비",
        MetricId.RestartFuelThreshold => "재출발",
        MetricId.TotalSeats => "좌석",
        MetricId.FarePerStop => "운임",
        MetricId.GearProductionPerMin => "톱니",
        MetricId.GearStorageCapacity => "창고",
        MetricId.LoadMultiplier => "하중",
        MetricId.FuelTankCapacity => "탱크",
        _ => id.ToString(),
    };

    public static string FormatValue(MetricId id, double value) => id switch
    {
        MetricId.FuelProductionPerMin => $"{value:N0}/분",
        MetricId.ZoneProductionMultiplier => $"×{value:0.00}",
        MetricId.TrainSpeedMultiplier => $"×{value:0.00}",
        MetricId.FuelBurnPerMin => $"{value:N0}/분",
        MetricId.RestartFuelThreshold => $"{value:N0}",
        MetricId.TotalSeats => $"{value:0.0}석",
        MetricId.FarePerStop => $"{value:N0}G/정차",
        MetricId.GearProductionPerMin => $"{value:N0}/분",
        MetricId.GearStorageCapacity => $"{value:N0}",
        MetricId.LoadMultiplier => $"×{value:0.00}",
        MetricId.FuelTankCapacity => $"{value:N0}",
        _ => $"{value:N0}",
    };

    public static string FormatDeltaSigned(MetricId id, double delta)
    {
        string sign = delta >= 0 ? "+" : "-";
        double abs = Math.Abs(delta);
        return id switch
        {
            MetricId.FuelProductionPerMin => $"{sign}{abs:N0}/분",
            MetricId.ZoneProductionMultiplier => $"{sign}{abs:0.00}",
            MetricId.TrainSpeedMultiplier => $"{sign}{abs:0.00}",
            MetricId.FuelBurnPerMin => $"{sign}{abs:N0}/분",
            MetricId.RestartFuelThreshold => $"{sign}{abs:N0}",
            MetricId.TotalSeats => $"{sign}{abs:0.0}",
            MetricId.FarePerStop => $"{sign}{abs:N0}G",
            MetricId.GearProductionPerMin => $"{sign}{abs:N0}/분",
            MetricId.GearStorageCapacity => $"{sign}{abs:N0}",
            MetricId.LoadMultiplier => $"{sign}{abs:0.00}",
            MetricId.FuelTankCapacity => $"{sign}{abs:N0}",
            _ => $"{sign}{abs:N0}",
        };
    }

    /// <summary>버튼 2행에 들어갈 간결한 전후 수치 문자열(예: "좌석 7.0→12.0석 (+5.0)").</summary>
    public static string FormatCompactChange(MetricDelta delta) =>
        $"{FormatShortLabel(delta.Id)} {FormatValueBare(delta.Id, delta.Before)}→{FormatValue(delta.Id, delta.After)} ({FormatDeltaSigned(delta.Id, delta.Delta)})";

    /// <summary>칸 증설 Lv.10 미만 예상 변화 표시용 간결 증감 문자열(예: "+4.0석").</summary>
    public static string FormatExpectedDeltaOnly(MetricDelta delta)
    {
        string sign = delta.Delta >= 0 ? "+" : "-";
        double abs = Math.Abs(delta.Delta);
        return delta.Id switch
        {
            MetricId.FuelProductionPerMin => $"{sign}{abs:N0}/분",
            MetricId.TotalSeats => $"{sign}{abs:0.0}석",
            MetricId.FarePerStop => $"{sign}{abs:N0}G/정차",
            MetricId.GearProductionPerMin => $"{sign}{abs:N0}/분",
            MetricId.LoadMultiplier => $"{sign}{abs:0.00}",
            _ => FormatDeltaSigned(delta.Id, delta.Delta),
        };
    }

    /// <summary>호버 툴팁 한 줄 상세 표시(예: "연료 소비: 100/분 → 105/분 (+5/분)").</summary>
    public static string FormatDetailLine(MetricDelta delta) =>
        $"{FormatLabel(delta.Id)}: {FormatValue(delta.Id, delta.Before)} → {FormatValue(delta.Id, delta.After)} ({FormatDeltaSigned(delta.Id, delta.Delta)})";

    private static string FormatValueBare(MetricId id, double value) => id switch
    {
        MetricId.FuelProductionPerMin => $"{value:N0}",
        MetricId.ZoneProductionMultiplier => $"×{value:0.00}",
        MetricId.TrainSpeedMultiplier => $"×{value:0.00}",
        MetricId.FuelBurnPerMin => $"{value:N0}",
        MetricId.RestartFuelThreshold => $"{value:N0}",
        MetricId.TotalSeats => $"{value:0.0}",
        MetricId.FarePerStop => $"{value:N0}",
        MetricId.GearProductionPerMin => $"{value:N0}",
        MetricId.GearStorageCapacity => $"{value:N0}",
        MetricId.LoadMultiplier => $"×{value:0.00}",
        MetricId.FuelTankCapacity => $"{value:N0}",
        _ => $"{value:N0}",
    };
}
