using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 시작 처리: 명령행 인자 해석, GameSession·대본·도감 로드, 단일 인스턴스, 전역 키보드 감지 시작.
/// </summary>
public partial class Main
{
    public override void _Ready()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        if (!userArgs.Contains("--dev-multi") && !AcquireSingleInstance())
        {
            GD.Print("DesktopRail이 이미 실행 중이다. 이 인스턴스는 종료한다.");
            GetTree().Quit();
            return;
        }
        _devStrokes = userArgs.Contains("--dev-strokes");
        _devDiag = userArgs.Contains("--dev-diag");
        _devCycle = userArgs.Contains("--dev-cycle");
        _devStoryMode = userArgs.Contains("--dev-story");
        _noSaveMode = userArgs.Contains("--no-save");
        bool devFastMode = userArgs.Contains("--dev-fast");
        if (devFastMode) _simSpeedScale = 20.0;
        if (_devStoryMode) _simSpeedScale = 40.0;
        // L-3: --dev-speed는 --dev-story 또는 --dev-fast와 함께 전달된 개발 실행에서만 허용
        if ((_devStoryMode || devFastMode) && TryParseDevSpeed(userArgs, out double customSpeed))
            _simSpeedScale = customSpeed;
        if (userArgs.Contains("--dev-log")) ToggleInputLog();
        if (userArgs.Contains("--dev-steal-raw"))
            GetTree().CreateTimer(5).Timeout += () => { DesktopListener.SimulateForeignRegistration(); GD.Print($"raw input: simulated foreign registration, now {_listener?.Describe()}"); };

        // --dev-ui는 무저장 세션 생성(CreateDevUiSession)에 쓰이므로 세션 초기화보다 먼저 읽는다(인자 파싱만 한다).
        InitDevCompanion(userArgs);
        InitializeSession(userArgs);
        _glossary = UiGlossary.Load();

        if (!InitResizeMode(userArgs)) return;
        InitDevPerf(userArgs);
        InitDevShot(userArgs);
        Engine.MaxFps = 30;
        GetViewport().TransparentBg = true;
        TextureFilter = TextureFilterEnum.Nearest;
        GetTree().AutoAcceptQuit = false;
        StartListener();
        WireSessionEndingHook();
        SetupAudio();
        SetupMenus();
        SetupWorldCanvas();
        SetupControlUi();
        SetupCompanionUi();
        ApplyState(DockState.Docked);
        switch (_devStartView)
        {
            case DevStartView.Expanded:
                SwitchToExteriorView(expanded: true, hideHud: true);
                break;
            case DevStartView.Medium:
                SwitchToMediumView();
                break;
            case DevStartView.Collapsed:
                CollapseToMiniTab();
                break;
        }
        UpdateControlUiLayout(0f);
        SyncForcedCutscene();
        Callable.From(ReleaseStartupFocus).CallDeferred();
    }

    private void SetupAudio()
    {
        _audio = new AudioController { Name = "AudioController" };
        AddChild(_audio);
        _audio.Initialize(_session, () => _clock.Elapsed.TotalSeconds);
    }

    private static bool TryParseDevSpeed(string[] userArgs, out double speed)
    {
        speed = 1.0;
        for (int i = 0; i < userArgs.Length; i++)
        {
            string arg = userArgs[i];
            const string prefix = "--dev-speed=";
            string? raw = null;
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                raw = arg[prefix.Length..];
            else if (string.Equals(arg, "--dev-speed", StringComparison.OrdinalIgnoreCase) && i + 1 < userArgs.Length)
                raw = userArgs[i + 1];

            if (raw is not null && double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed)
                && !double.IsNaN(parsed) && !double.IsInfinity(parsed))
            {
                speed = Math.Clamp(parsed, 1.0, 200.0);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 스토리 대본 로드 및 GameSession 파사드 초기화.
    /// Phase 3D 세이브/로드(SaveService → GameSession.LoadAndSettle)가 이 메서드 경계에 바로 결합된다.
    /// </summary>
    private void InitializeSession(string[] userArgs)
    {
        var chapters = LoadStoryChapters(out _storyLoadError);
        var codexChapters = LoadCodexChapters();
        _girlChat = LoadGirlChatCatalog();
        _ambientChatter = LoadAmbientChatterCatalog();
        _ambientChatterScheduler = new DesktopRail.Core.Companion.AmbientChatterScheduler(_ambientChatter, _rng);
        // L-4: 시작 시 스토리-도감 교차 검증 결과를 경고 로그로 남기고, 중복 ID 등 생성 예외 시 빈 도감으로 안전 폴백
        var codexValidationErrors = CodexLoader.Validate(codexChapters, chapters);
        for (int i = 0; i < codexValidationErrors.Count; i++)
            GD.PushWarning($"도감 교차 검증 경고: {codexValidationErrors[i]}");

        CodexCatalog codex;
        try
        {
            codex = new CodexCatalog(codexChapters);
        }
        catch (Exception e)
        {
            GD.PushWarning($"도감 카탈로그 초기화 실패(빈 도감으로 계속 진행): {e.Message}");
            codex = CodexCatalog.Empty;
        }
        DateTimeOffset utcNow = DateTimeOffset.UtcNow;
        _session = LoadOrCreateSession(userArgs, chapters, codex, utcNow, out bool isFreshGame, out string? startupToast);
        _session.Story.StateMutated += OnStoryStateMutated;
        _session.OfflineSettled += OnRuntimeOfflineSettled;
        _session.Simulation.CabinQueueProcessed += OnCabinQueueProcessed;
        _cutscene.Stage.SetEventIds(EmotionTunerPanel.CelebrationEventIds(_session.Story));
        InitCompanionV2(utcNow);
        InitWeatherTuner();
        _unreadCacheDirty = true;
        _exteriorHeightPercent = SnapshotJson.SanitizeExteriorHeightPercent(_session.UiSettings.ExteriorHeightPercent);
        _alwaysOnTop = _session.UiSettings.AlwaysOnTop;
        _frameGuard = new SessionFrameGuard(utcNow);

        // --dev-rich / --dev-story 초기 자원 지급은 새 게임에서만(PHASE3D_TECH 4.4절)
        if (isFreshGame)
        {
            if (userArgs.Contains("--dev-rich"))
                Sim.GrantResources(50_000_000, 500_000);
            else if (_devStoryMode)
                Sim.GrantResources(3_000_000, 20_000);
        }

        _session.Start();

        if (_storyLoadError is not null)
            ShowStatusToast($"⚠ 스토리 대본 로드 실패: {_storyLoadError}", _clock.Elapsed.TotalSeconds, 10.0);
        else if (startupToast is not null)
            ShowStatusToast(startupToast, _clock.Elapsed.TotalSeconds, 8.0);
    }

    private void OnStoryStateMutated() => _unreadCacheDirty = true;

    private static string? TryReadResOrAdjacentJson(string resPath, string fileName)
    {
        // 1순위: Godot 리소스 경로(개발 프로젝트 및 Export PCK 내부 모두 지원)
        if (Godot.FileAccess.FileExists(resPath))
        {
            using var file = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
            if (file is not null)
                return file.GetAsText();
        }

        // 2순위(개발 폴백): 프로젝트 실제 파일 경로
        string globalPath = ProjectSettings.GlobalizePath(resPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
            return File.ReadAllText(globalPath);

        // 3순위(Export 외부 파일 폴백, M-D): 실행 파일 옆 data/<fileName>
        string? exeDir = Path.GetDirectoryName(OS.GetExecutablePath());
        if (!string.IsNullOrWhiteSpace(exeDir))
        {
            string adjacentPath = Path.Combine(exeDir, "data", fileName);
            if (File.Exists(adjacentPath))
                return File.ReadAllText(adjacentPath);
        }

        return null;
    }

    private static GirlChatCatalog LoadGirlChatCatalog()
    {
        try
        {
            string? json = TryReadResOrAdjacentJson("res://data/girl_chat.json", "girl_chat.json");
            if (string.IsNullOrWhiteSpace(json))
            {
                GD.PushWarning("일상 대화 파일(girl_chat.json)을 찾을 수 없습니다.");
                return GirlChatCatalog.Empty;
            }
            return GirlChatCatalog.LoadFromJson(json);
        }
        catch (Exception e)
        {
            GD.PushWarning($"일상 대화 카탈로그 로드 실패(비활성): {e.Message}");
            return GirlChatCatalog.Empty;
        }
    }

    private static GirlChatCatalog LoadAmbientChatterCatalog()
    {
        try
        {
            string? json = TryReadResOrAdjacentJson("res://data/ambient_chatter.json", "ambient_chatter.json");
            if (string.IsNullOrWhiteSpace(json))
            {
                GD.PushWarning("자율 잡담 파일(ambient_chatter.json)을 찾을 수 없습니다.");
                return GirlChatCatalog.Empty;
            }
            return GirlChatCatalog.LoadAmbientFromJson(json);
        }
        catch (Exception e)
        {
            GD.PushWarning($"자율 잡담 카탈로그 로드 실패(비활성): {e.Message}");
            return GirlChatCatalog.Empty;
        }
    }

    private static IReadOnlyList<StoryChapterData> LoadStoryChapters(out string? loadError)
    {
        loadError = null;
        var chapters = new List<StoryChapterData>();
        int sectionCount = EconomyRules.Sections.Count;
        for (int k = 0; k < sectionCount; k++)
        {
            string fileName = $"story_ch{k}.json";
            string resPath = $"res://data/{fileName}";
            try
            {
                string? json = TryReadResOrAdjacentJson(resPath, fileName);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    chapters.Add(StoryScriptLoader.LoadFromJson(json));
                }
                else if (k == 0)
                {
                    loadError = $"{resPath} 파일을 찾을 수 없습니다(PCK/data 폴더 확인 필요).";
                    GD.PushError($"스토리 대본 로드 실패: {loadError}");
                }
            }
            catch (Exception e)
            {
                if (k == 0)
                    loadError = e.Message;
                GD.PushError($"스토리 대본 로드 실패({resPath}): {e.Message}");
            }
        }

        return chapters;
    }

    private static IReadOnlyList<CodexChapterData> LoadCodexChapters()
    {
        var chapters = new List<CodexChapterData>();
        int sectionCount = EconomyRules.Sections.Count;
        for (int k = 0; k < sectionCount; k++)
        {
            string fileName = $"codex_ch{k}.json";
            string resPath = $"res://data/{fileName}";
            try
            {
                string? json = TryReadResOrAdjacentJson(resPath, fileName);
                if (!string.IsNullOrWhiteSpace(json))
                    chapters.Add(CodexLoader.LoadFromJson(json));
                else if (k == 0)
                    GD.PushWarning($"도감 데이터 파일 없음({resPath}): 빈 도감으로 시작합니다.");
            }
            catch (Exception e)
            {
                GD.PushError($"도감 데이터 로드 실패({resPath}): {e.Message}");
            }
        }

        return chapters;
    }

    private void ReleaseStartupFocus()
    {
        IntPtr to = WindowStyles.ReleaseForeground(NativeHandle());
        if (_devStrokes)
            GD.Print(to == IntPtr.Zero ? "focus: not taken or not released" : $"focus: released to window 0x{to:X}");
    }

    private bool AcquireSingleInstance()
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool createdNew);
        if (createdNew) return true;
        _instanceMutex.Dispose();
        _instanceMutex = null;
        return false;
    }

    private static IntPtr NativeHandle() =>
        (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);

    private void StartListener()
    {
        _listener = new DesktopListener(_counter);
        try
        {
            _listener.Start();
        }
        catch (Exception e)
        {
            _listenerError = e.Message;
            GD.PushError($"전역 키보드 감지 시작 실패: {e.Message}");
            _listener.Dispose();
            _listener = null;
        }
    }
}
