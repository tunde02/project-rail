using System;
using System.Collections.Generic;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

public sealed record BiomeTheme(
    string Id,
    string SkySprite,
    Color SkyTopColor,
    string CloudsFallbackSprite,
    string CloudPrefix,
    int CloudCount,
    string FarHorizonSprite,
    string FarHorizonFallbackSprite,
    string[] CitySprites,
    string SeamPrefix,
    int SeamCount,
    string[] AirshipSprites,
    string ViaductSprite,
    string StationSprite,
    string StationSilhouetteSprite,
    string PropSignalSprite,
    string PropLampSprite,
    string PropFenceSprite,
    string CelebrationTunerSprite,
    string CelebrationPartySprite,
    string BgmOggPath,
    string BgmWavPath,
    string AsmrWavPath)
{
    public static readonly BiomeTheme TwilightDefault = new(
        Id: "twilight_viaduct",
        SkySprite: "sky_twilight",
        SkyTopColor: new Color(21f / 255f, 18f / 255f, 32f / 255f, 1f),
        CloudsFallbackSprite: "clouds_twilight",
        CloudPrefix: "cloud_pcg_",
        CloudCount: 6,
        FarHorizonSprite: "far_horizon_twilight",
        FarHorizonFallbackSprite: "far_city_twilight",
        CitySprites: new[] { "city_twilight", "city_residential", "city_industrial" },
        SeamPrefix: "seam_building_",
        SeamCount: 4,
        AirshipSprites: new[] { "airship_0", "airship_1" },
        ViaductSprite: "viaduct_twilight",
        StationSprite: "station_twilight",
        StationSilhouetteSprite: "station_silhouette_twilight",
        PropSignalSprite: "prop_signal",
        PropLampSprite: "prop_lamp",
        PropFenceSprite: "prop_fence",
        CelebrationTunerSprite: "stage_tuner",
        CelebrationPartySprite: "stage_party",
        BgmOggPath: "res://audio/bgm_main.ogg",
        BgmWavPath: "res://audio/bgm_main.wav",
        AsmrWavPath: "res://audio/asmr_rail_loop.wav");

    private static readonly Dictionary<string, BiomeTheme> Registry = new(StringComparer.OrdinalIgnoreCase)
    {
        [TwilightDefault.Id] = TwilightDefault,
    };

    public static BiomeTheme ForId(string? biomeId) =>
        !string.IsNullOrWhiteSpace(biomeId) && Registry.TryGetValue(biomeId.Trim(), out var theme)
            ? theme
            : TwilightDefault;
}

public static class SectionPresentation
{
    private static readonly string[] DefaultBiomeIds =
    {
        "twilight_viaduct",
        "twilight_viaduct",
        "twilight_viaduct",
        "twilight_viaduct",
        "twilight_viaduct",
        "twilight_viaduct",
        "twilight_viaduct",
    };

    public static string BiomeIdFor(StoryEngine? story, int section)
    {
        string? fromChapter = story?.GetChapter(section)?.BiomeId;
        if (!string.IsNullOrWhiteSpace(fromChapter))
            return fromChapter.Trim();
        int idx = Math.Clamp(section, 0, DefaultBiomeIds.Length - 1);
        return DefaultBiomeIds[idx];
    }

    public static BiomeTheme ThemeFor(StoryEngine? story, int section) =>
        BiomeTheme.ForId(BiomeIdFor(story, section));
}
