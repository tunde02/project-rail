using System;
using System.Collections.Generic;
using DesktopRail.Core.Companion;

namespace DesktopRail.Game;

public static class MusicTrackPresentation
{
    public static readonly IReadOnlyDictionary<string, (string OggPath, string WavFallbackPath)> Paths =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            [MusicBoxCatalog.TwilightWaltzId] = ("res://audio/bgm_musicbox_twilight_waltz.ogg", "res://audio/bgm_musicbox_twilight_waltz.wav"),
            [MusicBoxCatalog.NightRailId] = ("res://audio/bgm_musicbox_night_rail.ogg", "res://audio/bgm_musicbox_night_rail.wav"),
            [MusicBoxCatalog.BrassMorningId] = ("res://audio/bgm_musicbox_brass_morning.ogg", "res://audio/bgm_musicbox_brass_morning.wav"),
        };

    public static bool TryGetAudioPaths(string? trackId, out string oggPath, out string wavFallbackPath)
    {
        if (!string.IsNullOrWhiteSpace(trackId) && Paths.TryGetValue(trackId, out var pair))
        {
            oggPath = pair.OggPath;
            wavFallbackPath = pair.WavFallbackPath;
            return true;
        }
        oggPath = "";
        wavFallbackPath = "";
        return false;
    }
}
