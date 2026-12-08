using System;
using System.Collections.Generic;
using System.IO;
using DesktopRail.Core;
using DesktopRail.Core.Audio;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3D-2 3채널 오디오 컨트롤러(docs/PHASE3D_TECH.md 6.2절).
/// - Master 아래 ASMR / BGM / SFX 3개 버스를 제어한다.
/// - GameSession의 6개 도메인 이벤트를 구독하고 _ExitTree에서 해제한다.
/// - ASMR은 주행 중 반복 재생, 정차·연료 정지·차고·부재 시 1초 페이드아웃한다.
/// - BGM(bgm_main.ogg)은 빈 자리로, 파일이 없으면 경고 로그 1회 후 조용히 건너뛴다.
/// - SFX는 SfxCooldownTracker(0.3초)로 같은 소리의 중복 재생을 막는다.
/// </summary>
public partial class AudioController : Node
{
    public const string BusAsmr = "ASMR";
    public const string BusBgm = "BGM";
    public const string BusSfx = "SFX";

    private const string AsmrResPath = "res://audio/asmr_rail_loop.wav";
    private const string RainAsmrResPath = "res://audio/asmr_rain_loop.wav";
    private const string BgmResPath = "res://audio/bgm_main.ogg";
    private const string BgmFallbackWavPath = "res://audio/bgm_main.wav";
    private const int SfxPoolSize = 6;
    private const float AsmrFadeOutSeconds = 1.0f;
    private const float AsmrFadeInSeconds = 0.4f;
    private const float BgmCrossfadeSeconds = 1.2f;

    private static AudioController? _activeInstance;

    public static void TryPlaySfx(string key, float volumeLinear = 1.0f) => _activeInstance?.PlaySfx(key, volumeLinear);

    private GameSession? _session;
    private Func<double>? _clockSeconds;
    private readonly SfxCooldownTracker _sfxCooldown = new(0.3);
    private readonly Dictionary<string, AudioStream> _sfxStreams = new(StringComparer.Ordinal);

    private AudioStreamPlayer? _asmrPlayer;
    private AudioStreamPlayer? _rainAsmrPlayer;
    private AudioStreamPlayer? _bgmPlayer;
    private AudioStreamPlayer? _bgmFadeOutPlayer;
    private readonly List<AudioStreamPlayer> _sfxPool = new(SfxPoolSize);
    private int _sfxPoolCursor;

    private AudioStream? _asmrStream;
    private AudioStream? _rainAsmrStream;
    private AudioStream? _bgmStream;
    private AudioStream? _bgmFadeOutStream;
    private string? _loadedBgmKey;
    private float _asmrFade;
    private float _bgmCrossfade = 1f;
    private bool _bgmMissingLogged;

    public void Initialize(GameSession session, Func<double> clockSeconds)
    {
        Unsubscribe();
        _activeInstance = this;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _clockSeconds = clockSeconds ?? throw new ArgumentNullException(nameof(clockSeconds));

        EnsureBusesExist();
        SetupPlayers();
        LoadStreams();

        _session.StationArrived += OnStationArrived;
        _session.TrainDeparted += OnTrainDeparted;
        _session.FuelStalled += OnFuelStalled;
        _session.EmotionUnlocked += OnEmotionUnlocked;
        _session.NarrativeAlert += OnNarrativeAlert;
        _session.SectionAdvanced += OnSectionAdvanced;

        ApplySettings(_session.AudioSettings);

        // 시작 시 주행 중이면 페이드 1로 바로 시작할 수 있게 준비
        _asmrFade = AmbientPlaybackPolicy.ShouldPlayAsmr(
            _session.Simulation.MotionState,
            _session.IsInGarage,
            _session.IsAway) ? 1f : 0f;
    }

    public void ApplySettings(AudioSettingsSnapshot settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ApplyBus(BusAsmr, settings.AsmrVolume, settings.AsmrMuted);
        ApplyBus(BusBgm, settings.BgmVolume, settings.BgmMuted);
        ApplyBus(BusSfx, settings.SfxVolume, settings.SfxMuted);
    }

    public void UpdatePlayback(float dt, float rainIntensity = 0f)
    {
        if (_session is null) return;

        // ASMR: 주행 중 반복 재생, 정차·연료 정지·차고·부재면 1초 페이드아웃
        if (_asmrPlayer is not null && _asmrStream is not null)
        {
            bool wantAsmr = AmbientPlaybackPolicy.ShouldPlayAsmr(
                _session.Simulation.MotionState,
                _session.IsInGarage,
                _session.IsAway);

            if (wantAsmr)
                _asmrFade = MathF.Min(1f, _asmrFade + dt / AsmrFadeInSeconds);
            else
                _asmrFade = MathF.Max(0f, _asmrFade - dt / AsmrFadeOutSeconds);

            if (_asmrFade > 0.001f)
            {
                if (!_asmrPlayer.Playing)
                    _asmrPlayer.Play();
                var (db, _) = AudioMath.LinearToDbOrMute(_asmrFade, muted: false);
                _asmrPlayer.VolumeDb = db;
            }
            else if (_asmrPlayer.Playing)
            {
                _asmrPlayer.Stop();
            }
        }

        // 희귀 기상(가랑비) 빗소리 ASMR 레이어
        if (_rainAsmrPlayer is not null && _rainAsmrStream is not null)
        {
            float effRain = (!_session.IsInGarage && !_session.IsAway) ? Math.Clamp(rainIntensity, 0f, 1f) : 0f;
            if (effRain > 0.01f)
            {
                if (!_rainAsmrPlayer.Playing)
                    _rainAsmrPlayer.Play();
                var (db, _) = AudioMath.LinearToDbOrMute(effRain * 0.65f, muted: false);
                _rainAsmrPlayer.VolumeDb = db;
            }
            else if (_rainAsmrPlayer.Playing)
            {
                _rainAsmrPlayer.Stop();
            }
        }

        // BGM: 부재·차고 중 정지, 복귀 시 재개 + 오르골/구간 전환 크로스페이드(교차 검토 #7)
        if (_bgmPlayer is not null && _bgmStream is not null)
        {
            bool wantBgm = AmbientPlaybackPolicy.ShouldPlayBgm(_session.IsInGarage, _session.IsAway);
            if (wantBgm && !_bgmPlayer.Playing)
                _bgmPlayer.Play();
            else if (!wantBgm && _bgmPlayer.Playing)
                _bgmPlayer.Stop();

            if (_bgmCrossfade < 1f)
            {
                _bgmCrossfade = MathF.Min(1f, _bgmCrossfade + dt / BgmCrossfadeSeconds);
                var (inDb, _) = AudioMath.LinearToDbOrMute(_bgmCrossfade, muted: false);
                _bgmPlayer.VolumeDb = inDb;

                if (_bgmFadeOutPlayer is not null)
                {
                    float outVol = MathF.Max(0f, 1f - _bgmCrossfade);
                    if (wantBgm && outVol > 0.01f)
                    {
                        var (outDb, _) = AudioMath.LinearToDbOrMute(outVol, muted: false);
                        _bgmFadeOutPlayer.VolumeDb = outDb;
                    }
                    else
                    {
                        StopAndDisposeFadeOutBgm();
                    }
                }
            }
            else if (_bgmFadeOutPlayer is { Playing: true })
            {
                StopAndDisposeFadeOutBgm();
            }
            else
            {
                _bgmPlayer.VolumeDb = 0f;
            }
        }
    }

    public void PlayUiClick() => PlaySfx("ui_click");

    public void OnKeyStrokes(int strokeCount)
    {
        if (_session is null || strokeCount <= 0) return;
        if (!_session.AudioSettings.KeyClickSfx || _session.IsAway || _session.IsInGarage) return;
        PlaySfx("ui_click");
    }

    public void PlaySfx(string key, float volumeLinear = 1.0f)
    {
        if (_session is null || _session.IsAway) return;
        if (!_sfxStreams.TryGetValue(key, out var stream)) return;
        double now = _clockSeconds?.Invoke() ?? 0.0;
        if (!_sfxCooldown.TryConsume(key, now)) return;
        if (_sfxPool.Count == 0) return;

        var player = _sfxPool[_sfxPoolCursor % _sfxPool.Count];
        _sfxPoolCursor = (_sfxPoolCursor + 1) % _sfxPool.Count;
        player.Stream = stream;
        var (db, _) = AudioMath.LinearToDbOrMute(Math.Clamp(volumeLinear, 0.01f, 1.0f), muted: false);
        player.VolumeDb = db;
        player.Play();
    }

    private void OnStationArrived(StationArrivalEventArgs _) => PlaySfx("station_bell");
    private void OnTrainDeparted() => PlaySfx("depart_whistle");
    private void OnFuelStalled(int _) => PlaySfx("fuel_stall");
    private void OnEmotionUnlocked(EmotionUnlockResult _) => PlaySfx("unlock");
    private void OnNarrativeAlert(NarrativePresentation _) => PlaySfx("alert");
    private void OnSectionAdvanced(int newSection) => SwitchBgmForSection(newSection);

    private void EnsureBusesExist()
    {
        foreach (string name in new[] { BusAsmr, BusBgm, BusSfx })
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            int idx = AudioServer.BusCount;
            AudioServer.AddBus(idx);
            AudioServer.SetBusName(idx, name);
            AudioServer.SetBusSend(idx, "Master");
        }
    }

    private static void ApplyBus(string busName, float volume, bool muted)
    {
        int idx = AudioServer.GetBusIndex(busName);
        if (idx < 0) return;
        var (db, effectiveMute) = AudioMath.LinearToDbOrMute(volume, muted);
        AudioServer.SetBusVolumeDb(idx, db);
        AudioServer.SetBusMute(idx, effectiveMute);
    }

    private void SetupPlayers()
    {
        if (_asmrPlayer is null)
        {
            _asmrPlayer = new AudioStreamPlayer { Name = "AsmrPlayer", Bus = BusAsmr };
            AddChild(_asmrPlayer);
        }

        if (_rainAsmrPlayer is null)
        {
            _rainAsmrPlayer = new AudioStreamPlayer { Name = "RainAsmrPlayer", Bus = BusAsmr };
            AddChild(_rainAsmrPlayer);
        }

        if (_bgmPlayer is null)
        {
            _bgmPlayer = new AudioStreamPlayer { Name = "BgmPlayer", Bus = BusBgm };
            AddChild(_bgmPlayer);
        }

        if (_bgmFadeOutPlayer is null)
        {
            _bgmFadeOutPlayer = new AudioStreamPlayer { Name = "BgmFadeOutPlayer", Bus = BusBgm };
            AddChild(_bgmFadeOutPlayer);
        }

        if (_sfxPool.Count == 0)
        {
            for (int i = 0; i < SfxPoolSize; i++)
            {
                var p = new AudioStreamPlayer { Name = $"SfxPlayer{i}", Bus = BusSfx };
                AddChild(p);
                _sfxPool.Add(p);
            }
        }
    }

    private void LoadStreams()
    {
        var theme = _session is not null
            ? SectionPresentation.ThemeFor(_session.Story, _session.Simulation.Section)
            : BiomeTheme.TwilightDefault;

        _asmrStream = LoadWavStream(theme.AsmrWavPath, loop: true) ?? LoadWavStream(AsmrResPath, loop: true);
        if (_asmrPlayer is not null && _asmrStream is not null)
            _asmrPlayer.Stream = _asmrStream;

        _rainAsmrStream = LoadWavStream(RainAsmrResPath, loop: true);
        if (_rainAsmrPlayer is not null && _rainAsmrStream is not null)
            _rainAsmrPlayer.Stream = _rainAsmrStream;

        ApplyBgmTheme(theme);

        _sfxStreams.Clear();
        RegisterSfx("station_bell", "res://audio/sfx_station_bell.wav");
        RegisterSfx("depart_whistle", "res://audio/sfx_depart_whistle.wav");
        RegisterSfx("fuel_stall", "res://audio/sfx_fuel_stall.wav");
        RegisterSfx("alert", "res://audio/sfx_alert.wav");
        RegisterSfx("unlock", "res://audio/sfx_unlock.wav");
        RegisterSfx("ui_click", "res://audio/sfx_ui_click.wav");
        RegisterSfx("upgrade", "res://audio/sfx_upgrade.wav");
        RegisterSfx("car_expand", "res://audio/sfx_car_expand.wav");
        RegisterSfx("coin", "res://audio/sfx_coin.wav");
        RegisterSfx("crew_assign", "res://audio/sfx_crew_assign.wav");
        RegisterSfx("denied", "res://audio/sfx_denied.wav");
        RegisterSfx("page_turn", "res://audio/sfx_page_turn.wav");
        RegisterSfx("view_switch", "res://audio/sfx_view_switch.wav");
    }

    private void RegisterSfx(string key, string resPath)
    {
        var stream = LoadWavStream(resPath, loop: false);
        if (stream is not null)
            _sfxStreams[key] = stream;
    }

    public void RefreshActiveBgm()
    {
        if (_session is null) return;
        ApplyBgmTheme(SectionPresentation.ThemeFor(_session.Story, _session.Simulation.Section));
    }

    private void SwitchBgmForSection(int section)
    {
        if (_session is null) return;
        ApplyBgmTheme(SectionPresentation.ThemeFor(_session.Story, section));
    }

    private void ApplyBgmTheme(BiomeTheme theme)
    {
        string? selectedTrack = (_session is not null && _session.IsCompanionUnlocked)
            ? _session.CompanionSettings.SelectedTrackId
            : null;

        string oggPath = theme.BgmOggPath;
        string wavPath = theme.BgmWavPath;
        if (MusicTrackPresentation.TryGetAudioPaths(selectedTrack, out string trackOgg, out string trackWav))
        {
            oggPath = trackOgg;
            wavPath = trackWav;
        }

        string key = $"{oggPath}|{wavPath}";
        if (string.Equals(_loadedBgmKey, key, StringComparison.Ordinal) && _bgmStream is not null)
            return;

        AudioStream? next = LoadOptionalBgm(oggPath, wavPath);
        if (next is null && !string.Equals(oggPath, BgmResPath, StringComparison.Ordinal))
            next = LoadOptionalBgm(BgmResPath, BgmFallbackWavPath);
        if (next is null) return;

        bool wasPlaying = _bgmPlayer is { Playing: true };
        if (wasPlaying && _bgmStream is not null && _bgmFadeOutPlayer is not null && !ReferenceEquals(_bgmStream, next))
        {
            StopAndDisposeFadeOutBgm();
            _bgmFadeOutStream = _bgmStream;
            _bgmFadeOutPlayer.Stream = _bgmFadeOutStream;
            _bgmFadeOutPlayer.VolumeDb = _bgmPlayer!.VolumeDb;
            _bgmFadeOutPlayer.Play(_bgmPlayer.GetPlaybackPosition());
            _bgmCrossfade = 0f;
        }
        else
        {
            if (!ReferenceEquals(_bgmStream, next))
                _bgmStream?.Dispose();
            _bgmCrossfade = 1f;
        }

        if (_bgmPlayer is not null)
        {
            _bgmPlayer.Stop();
            _bgmPlayer.Stream = next;
            _bgmPlayer.VolumeDb = _bgmCrossfade < 1f ? -40f : 0f;
        }
        _bgmStream = next;
        _loadedBgmKey = key;
        if (wasPlaying && _bgmPlayer is not null)
            _bgmPlayer.Play();
    }

    private void StopAndDisposeFadeOutBgm()
    {
        if (_bgmFadeOutPlayer is not null && GodotObject.IsInstanceValid(_bgmFadeOutPlayer))
        {
            _bgmFadeOutPlayer.Stop();
            _bgmFadeOutPlayer.Stream = null;
        }
        _bgmFadeOutStream?.Dispose();
        _bgmFadeOutStream = null;
    }

    private AudioStream? LoadOptionalBgm(string oggPath, string wavFallbackPath)
    {
        if (ResourceLoader.Exists(oggPath))
        {
            var res = ResourceLoader.Load<AudioStream>(oggPath);
            if (res is not null) return res;
        }

        string globalPath = ProjectSettings.GlobalizePath(oggPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
        {
            var ogg = AudioStreamOggVorbis.LoadFromFile(globalPath);
            if (ogg is not null)
            {
                ogg.Loop = true;
                return ogg;
            }
        }

        // 최종 .ogg가 없으면 임시 합성 WAV를 폴백 루프로 로드한다(docs/AUDIO_SFX_CHECKLIST.md AUD-02).
        var wavFallback = LoadWavStream(wavFallbackPath, loop: true);
        if (wavFallback is not null)
            return wavFallback;

        if (!_bgmMissingLogged)
        {
            _bgmMissingLogged = true;
            GD.PushWarning($"BGM 파일 없음(빈 자리): {oggPath} — 조용히 건너뜁니다.");
        }
        return null;
    }

    /// <summary>
    /// 디스크 WAV 직접 파싱을 우선(에디터 재임포트 없이 최신 WAV 즉시 반영)하고,
    /// Export PCK 등 디스크 경로가 없을 때 ResourceLoader로 폴백하는 WAV 로더.
    /// </summary>
    private static AudioStream? LoadWavStream(string resPath, bool loop)
    {
        string? filePath = ResolveAudioFilePath(resPath);
        if (filePath is not null)
        {
            try
            {
                var parsed = ParsePcmWav(File.ReadAllBytes(filePath), loop);
                if (parsed is not null) return parsed;
            }
            catch (Exception e)
            {
                GD.PushWarning($"오디오 WAV 로드 실패({resPath}): {e.Message}");
            }
        }

        if (ResourceLoader.Exists(resPath))
        {
            var loaded = ResourceLoader.Load<AudioStream>(resPath);
            if (loaded is AudioStreamWav wavRes)
            {
                if (loop)
                {
                    wavRes.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                    wavRes.LoopBegin = 0;
                    int bytesPerSample = wavRes.Format == AudioStreamWav.FormatEnum.Format16Bits ? 2 : 1;
                    int channels = wavRes.Stereo ? 2 : 1;
                    if (wavRes.Data is { Length: > 0 })
                        wavRes.LoopEnd = wavRes.Data.Length / (bytesPerSample * channels);
                }
                return wavRes;
            }
            if (loaded is not null) return loaded;
        }

        return null;
    }

    private static string? ResolveAudioFilePath(string resPath)
    {
        string globalPath = ProjectSettings.GlobalizePath(resPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
            return globalPath;

        string? exeDir = Path.GetDirectoryName(OS.GetExecutablePath());
        if (!string.IsNullOrWhiteSpace(exeDir))
        {
            string fileName = Path.GetFileName(resPath);
            string adjacent = Path.Combine(exeDir, "audio", fileName);
            if (File.Exists(adjacent)) return adjacent;
        }
        return null;
    }

    private static AudioStreamWav? ParsePcmWav(byte[] raw, bool loop)
    {
        if (raw.Length < 44) return null;
        if (raw[0] != 'R' || raw[1] != 'I' || raw[2] != 'F' || raw[3] != 'F') return null;
        if (raw[8] != 'W' || raw[9] != 'A' || raw[10] != 'V' || raw[11] != 'E') return null;

        int channels = 1;
        int sampleRate = 44100;
        int bitsPerSample = 16;
        byte[]? pcm = null;

        int offset = 12;
        while (offset + 8 <= raw.Length)
        {
            string chunkId = System.Text.Encoding.ASCII.GetString(raw, offset, 4);
            int chunkSize = BitConverter.ToInt32(raw, offset + 4);
            offset += 8;
            if (chunkSize < 0 || offset + chunkSize > raw.Length) break;

            if (chunkId == "fmt " && chunkSize >= 16)
            {
                channels = BitConverter.ToInt16(raw, offset + 2);
                sampleRate = BitConverter.ToInt32(raw, offset + 4);
                bitsPerSample = BitConverter.ToInt16(raw, offset + 14);
            }
            else if (chunkId == "data")
            {
                pcm = new byte[chunkSize];
                Buffer.BlockCopy(raw, offset, pcm, 0, chunkSize);
                break;
            }

            offset += chunkSize + (chunkSize & 1);
        }

        if (pcm is null || pcm.Length == 0) return null;

        int bytesPerSample = Math.Max(1, bitsPerSample / 8);
        int frameCount = pcm.Length / (bytesPerSample * Math.Max(1, channels));

        return new AudioStreamWav
        {
            Format = bitsPerSample == 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Stereo = channels >= 2,
            Data = pcm,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = 0,
            LoopEnd = frameCount,
        };
    }

    private void Unsubscribe()
    {
        if (_session is null) return;
        _session.StationArrived -= OnStationArrived;
        _session.TrainDeparted -= OnTrainDeparted;
        _session.FuelStalled -= OnFuelStalled;
        _session.EmotionUnlocked -= OnEmotionUnlocked;
        _session.NarrativeAlert -= OnNarrativeAlert;
        _session.SectionAdvanced -= OnSectionAdvanced;
    }

    public override void _ExitTree()
    {
        if (_activeInstance == this)
            _activeInstance = null;
        Unsubscribe();
        if (_asmrPlayer is not null && GodotObject.IsInstanceValid(_asmrPlayer))
        {
            _asmrPlayer.Stop();
            _asmrPlayer.Stream = null;
        }
        if (_rainAsmrPlayer is not null && GodotObject.IsInstanceValid(_rainAsmrPlayer))
        {
            _rainAsmrPlayer.Stop();
            _rainAsmrPlayer.Stream = null;
        }
        if (_bgmPlayer is not null && GodotObject.IsInstanceValid(_bgmPlayer))
        {
            _bgmPlayer.Stop();
            _bgmPlayer.Stream = null;
        }
        StopAndDisposeFadeOutBgm();
        foreach (var p in _sfxPool)
        {
            if (GodotObject.IsInstanceValid(p))
            {
                p.Stop();
                p.Stream = null;
            }
        }
        _sfxPool.Clear();
        _asmrStream?.Dispose();
        _asmrStream = null;
        _rainAsmrStream?.Dispose();
        _rainAsmrStream = null;
        _bgmStream?.Dispose();
        _bgmStream = null;
        foreach (var s in _sfxStreams.Values)
            s.Dispose();
        _sfxStreams.Clear();
    }
}
