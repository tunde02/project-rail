using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

public sealed record MusicTrackDefinition(
    string Id,
    string Title,
    string Subtitle,
    int CoinCost);

public static class MusicBoxCatalog
{
    public const string TwilightWaltzId = "musicbox_twilight_waltz";
    public const string NightRailId = "musicbox_night_rail";
    public const string BrassMorningId = "musicbox_brass_morning";

    public static ImmutableArray<MusicTrackDefinition> All { get; } = ImmutableArray.Create(
        new MusicTrackDefinition(
            Id: TwilightWaltzId,
            Title: "황혼의 왈츠",
            Subtitle: "3/4박자 황동 오르골",
            CoinCost: 3_000_000),
        new MusicTrackDefinition(
            Id: NightRailId,
            Title: "별밤의 선로",
            Subtitle: "잔잔한 밤열차 자장가",
            CoinCost: 5_000_000),
        new MusicTrackDefinition(
            Id: BrassMorningId,
            Title: "황동 아침의 종소리",
            Subtitle: "경쾌한 아침 아르페지오",
            CoinCost: 8_000_000));

    public static MusicTrackDefinition? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Length; i++)
        {
            if (string.Equals(All[i].Id, id, StringComparison.Ordinal))
                return All[i];
        }
        return null;
    }
}
