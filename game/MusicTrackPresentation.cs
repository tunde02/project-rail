using System;
using System.Collections.Generic;
using DesktopRail.Core.Companion;

namespace DesktopRail.Game;

/// <summary>
/// 오르골 악보 ID → Godot 리소스 경로 매핑 표(Game 표현 계층, 교차 검토 #15).
/// Core의 MusicBoxCatalog.All과 1:1 일치해야 한다.
/// </summary>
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
