using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Audio;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 동반자 v2 단위 ②: 설비 환경음 5채널 믹서(COMPANION_V2_TECH 2.4절).
/// - 레일(구간 테마 AsmrWavPath, 없으면 asmr_rail_loop.wav)·빗소리는 기존 플레이어를 쓰고, 화실·시계탑·밤바람 3채널을 더한다.
/// - 채널 음량은 AudioMath.ComputeEffectiveAsmrLayerVolume 하나로 계산하고 ASMR 버스(마스터 음량·음소거)를 거친다.
/// - 슬라이더 미리보기가 바로 들리도록 ApplySettings가 받은 설정(_mixSettings)을 기준으로 한다.
/// </summary>
public partial class AudioController
{
    private static readonly (AsmrLayerChannel Layer, string Name, string ResPath)[] ExtraLayers =
    {
        (AsmrLayerChannel.Firebox, "FireboxAsmrPlayer", "res://audio/asmr_firebox_loop.wav"),
        (AsmrLayerChannel.Clocktower, "ClocktowerAsmrPlayer", "res://audio/asmr_clocktower_loop.wav"),
        (AsmrLayerChannel.NightWind, "NightWindAsmrPlayer", "res://audio/asmr_night_wind_loop.wav"),
    };

    private readonly Dictionary<AsmrLayerChannel, AudioStreamPlayer> _extraLayerPlayers = new();
    private readonly Dictionary<AsmrLayerChannel, AudioStream> _extraLayerStreams = new();
    private AudioSettingsSnapshot? _mixSettings;
    private string? _loadedRailPath;

    private AudioSettingsSnapshot MixSettings => _mixSettings ?? _session?.AudioSettings ?? new AudioSettingsSnapshot();

    private void SetupExtraAsmrLayers()
    {
        foreach (var (layer, name, path) in ExtraLayers)
        {
            if (!_extraLayerPlayers.TryGetValue(layer, out var player))
            {
                player = new AudioStreamPlayer { Name = name, Bus = BusAsmr };
                AddChild(player);
                _extraLayerPlayers[layer] = player;
            }
            if (!_extraLayerStreams.ContainsKey(layer) && LoadWavStream(path, loop: true) is { } stream)
            {
                _extraLayerStreams[layer] = stream;
                player.Stream = stream;
            }
        }
    }

    /// <summary>레일 채널 음량(주행 페이드 × 레일 슬라이더). 0이면 정지한다.</summary>
    private float RailLayerVolume() =>
        _session is null ? 0f
        : AudioMath.ComputeEffectiveAsmrLayerVolume(MixSettings, AsmrLayerChannel.Rail, _session.IsAway, _session.IsInGarage, _asmrFade, 0f);

    /// <summary>빗소리 채널 음량(기상 연동이면 가랑비 세기 × 0.65와 슬라이더 중 큰 값).</summary>
    private float RainLayerVolume(float rainIntensity) =>
        _session is null ? 0f
        : AudioMath.ComputeEffectiveAsmrLayerVolume(MixSettings, AsmrLayerChannel.Rain, _session.IsAway, _session.IsInGarage, 1f, rainIntensity);

    private void UpdateExtraAsmrLayers()
    {
        if (_session is null) return;
        var settings = MixSettings;
        foreach (var (layer, _, _) in ExtraLayers)
        {
            if (!_extraLayerPlayers.TryGetValue(layer, out var player) || player.Stream is null) continue;
            float vol = AudioMath.ComputeEffectiveAsmrLayerVolume(settings, layer, _session.IsAway, _session.IsInGarage, 1f, 0f);
            ApplyLayerVolume(player, vol);
        }
    }

    private static void ApplyLayerVolume(AudioStreamPlayer player, float linear)
    {
        if (AudioMath.ShouldStopLayer(linear))
        {
            if (player.Playing) player.Stop();
            return;
        }
        if (!player.Playing) player.Play();
        var (db, _) = AudioMath.LinearToDbOrMute(linear, muted: false);
        player.VolumeDb = db;
    }

    /// <summary>구간이 바뀌면 레일 채널을 그 구간 테마의 레일음으로 바꾼다(같은 파일이면 그대로).</summary>
    private void RefreshRailLayerStream(int section)
    {
        if (_session is null || _asmrPlayer is null) return;
        var theme = SectionPresentation.ThemeFor(_session.Story, section);
        string path = string.IsNullOrEmpty(theme.AsmrWavPath) ? AsmrResPath : theme.AsmrWavPath;
        if (path == _loadedRailPath) return;
        var next = LoadWavStream(path, loop: true) ?? (path == AsmrResPath ? null : LoadWavStream(AsmrResPath, loop: true));
        if (next is null) return;
        bool wasPlaying = _asmrPlayer.Playing;
        _asmrPlayer.Stop();
        _asmrPlayer.Stream = next;
        _asmrStream?.Dispose();
        _asmrStream = next;
        _loadedRailPath = path;
        if (wasPlaying) _asmrPlayer.Play();
    }

    private void OnWeatherTunerStalled(WeatherKind _) => PlaySfx("weather_tuner_cool");

    private void TeardownExtraAsmrLayers()
    {
        foreach (var player in _extraLayerPlayers.Values)
        {
            if (!GodotObject.IsInstanceValid(player)) continue;
            player.Stop();
            player.Stream = null;
        }
        _extraLayerPlayers.Clear();
        foreach (var stream in _extraLayerStreams.Values)
            stream.Dispose();
        _extraLayerStreams.Clear();
    }
}
