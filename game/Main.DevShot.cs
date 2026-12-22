using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 개발용 화면 캡처(--dev-shot) 및 Phase 3D-1b Godot 스모크 러너(--dev-smoke)(docs/PHASE3D_TECH.md 5절).
/// - --dev-smoke=boot           : 3초 진행, 예외·지속 오류 없음, 리스너 keyboard target=ours 단언
/// - --dev-smoke=window         : 일반·확장·최소화 전환마다 확장 스타일 비트·창 Rect·클릭 투과 왕복 단언(마우스 미사용)
/// - --dev-smoke=medium-start   : --dev-start-view=medium 시작 직후 중간 뷰 크기·오버레이·강제 풍경 진행 단언
/// - --dev-smoke=party          : 조율 직전 점프 → Ready → AwaitingScene → 클라이맥스 완료 → Completed 단언
/// - --dev-smoke=save-roundtrip : 1회차(새 게임) 점프 후 저장 종료 / 2회차(복원) 정차·자원 일치 및 ~600초 1회 정산·배지 단언
/// - --dev-shot=tuner|party     : 기존 캡처 경로 유지(--dev-story 전용)
/// - --dev-capture=2,4.5,8      : 지정한 경과 초마다 화면을 <--dev-shot-out 접두>_<초>.png로 저장하고 마지막 뒤 종료(희귀 날씨·풍경 육안 검수용)
/// </summary>
public partial class Main
{
    private const double SmokeTimeoutSeconds = 25.0;

    private enum SmokeStepResult { Continue, Passed, PassedWithSave, Failed }

    private interface ISmokeScenario
    {
        string Name { get; }
        bool SuppressForcedCutscene { get; }
        SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message);
    }

    private string? _devShot;
    private string? _devShotOut;
    private int _devShotStep;
    private double _devShotAt;
    private double[]? _devCaptureTimes;
    private int _devCaptureIndex;

    private ISmokeScenario? _activeSmokeScenario;
    private string? _unknownSmokeName;
    private bool _smokeFinished;

    private static readonly IReadOnlyDictionary<string, Func<ISmokeScenario>> SmokeScenarioRegistry =
        new Dictionary<string, Func<ISmokeScenario>>(StringComparer.OrdinalIgnoreCase)
        {
            ["boot"] = () => new BootSmokeScenario(),
            ["window"] = () => new WindowSmokeScenario(),
            ["medium-start"] = () => new MediumStartSmokeScenario(),
            ["party"] = () => new PartySmokeScenario(),
            ["save-roundtrip"] = () => new SaveRoundtripSmokeScenario(),
            ["todo-input"] = () => new TodoInputSmokeScenario(),
        };

    private static bool TryMatchDevArg(string[] userArgs, ref int index, string optionName, out string value)
    {
        string arg = userArgs[index];
        string prefix = optionName + "=";
        if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            value = arg[prefix.Length..].Trim();
            return true;
        }
        // Windows cmd.exe(run.cmd)는 '='를 인자 구분자로 분리하므로 "--opt value" 형태도 함께 받는다.
        if (string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase) && index + 1 < userArgs.Length)
        {
            value = userArgs[++index].Trim();
            return true;
        }
        value = "";
        return false;
    }

    private void InitDevShot(string[] userArgs)
    {
        string? smokeName = null;
        for (int i = 0; i < userArgs.Length; i++)
        {
            if (TryMatchDevArg(userArgs, ref i, "--dev-smoke", out string smokeVal))
                smokeName = smokeVal;
            else if (TryMatchDevArg(userArgs, ref i, "--dev-shot-out", out string shotOutVal))
                _devShotOut = shotOutVal;
            else if (_devStoryMode && TryMatchDevArg(userArgs, ref i, "--dev-shot", out string shotVal))
                _devShot = shotVal;
            else if (TryMatchDevArg(userArgs, ref i, "--dev-capture", out string captureVal))
            {
                var times = new List<double>();
                foreach (string part in captureVal.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec) && sec >= 0)
                        times.Add(sec);
                times.Sort();
                if (times.Count > 0) _devCaptureTimes = times.ToArray();
            }
            else if (TryMatchDevArg(userArgs, ref i, "--dev-time", out string timeVal))
            {
                if (DesktopRail.Core.Companion.AtmosphereDirector.TryParseDevTime(timeVal, out double h))
                    _devTimeHours = h;
            }
            else if (TryMatchDevArg(userArgs, ref i, "--dev-weather", out string weatherVal))
            {
                TryParseDevWeatherKind(weatherVal, out var kind);
                if (kind != DesktopRail.Core.Companion.WeatherKind.Clear)
                {
                    _weatherDirector.ForceWeather(kind, 1800.0);
                    _devWeatherForced = true;
                }
            }
            else if (TryMatchDevArg(userArgs, ref i, "--dev-sighting", out string sightingVal))
            {
                string sid = ResolveDevSightingId(sightingVal);
                if (_rareSightingDirector.ForceSpawn(sid))
                    _devSightingForced = true;
            }
        }

        if (!string.IsNullOrEmpty(smokeName))
        {
            if (SmokeScenarioRegistry.TryGetValue(smokeName, out var factory))
                _activeSmokeScenario = factory();
            else
                _unknownSmokeName = smokeName;
        }
    }

    private void UpdateDevShot()
    {
        if (_unknownSmokeName is not null)
        {
            if (!_smokeFinished)
            {
                _smokeFinished = true;
                GD.PrintErr($"SMOKE_FAIL[{_unknownSmokeName}]: unknown smoke scenario (supported: {string.Join(", ", SmokeScenarioRegistry.Keys)})");
                Quit(exitCode: 1, save: false);
            }
            return;
        }

        if (_activeSmokeScenario is not null)
        {
            UpdateSmokeScenario();
            return;
        }

        if (_devCaptureTimes is not null)
        {
            UpdateDevCapture();
            return;
        }

        if (_devShot is null) return;
        double now = _clock.Elapsed.TotalSeconds;
        if (now < _devShotAt) return;

        switch (_devShotStep)
        {
            case 0:
                _devShotAt = now + 1.5;
                break;
            case 1:
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                DevJumps.JumpToSectionClimaxReady(_session);
                DrainAllPendingNarrative();
                if (_devShot == "party")
                {
                    _session.TryUnlockCurrentEmotion();
                    var state = EmotionTunerPanel.Evaluate(Story, Sim);
                    if (EmotionTunerPanel.FindPendingClimax(Story, state) is { } climax)
                    {
                        OpenCutscene(climax, isReplay: false);
                        _cutscene.DevJumpToLine(climax.Lines.Count - 1);
                    }
                }
                else if (_devShot is "room" or "room-normal" or "room-workshop" or "room-inn" or "room-fuel" or "room-engine")
                {
                    if (_devShot == "room-normal")
                        SwitchToNormalBar();
                    else
                        SwitchToInteriorView();
                    var z = _devShot switch
                    {
                        "room-inn" => DesktopRail.Core.ZoneType.Inn,
                        "room-fuel" => DesktopRail.Core.ZoneType.Fuel,
                        "room-engine" => DesktopRail.Core.ZoneType.Engine,
                        _ => DesktopRail.Core.ZoneType.Workshop,
                    };
                    OpenRoomDetail(z);
                }
                else if (_devShot == "resource")
                {
                    SwitchToResourceView();
                }
                else if (_devShot == "crew")
                {
                    SwitchToCrewView();
                }
                else if (_devShot == "codex")
                {
                    SwitchToCodexView();
                }
                else if (_devShot == "stamps")
                {
                    SwitchToJournalView();
                    _journalTab?.OpenStampView();
                }
                else
                {
                    SwitchToInteriorView();
                }
                _devShotAt = now + 2.5;
                break;
            case 2:
                SaveViewportPng(_devShotOut ?? ProjectSettings.GlobalizePath($"user://shots/{_devShot}.png"), _devShot);
                Quit(save: false);
                break;
        }
        _devShotStep++;
    }

    private void UpdateDevCapture()
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (_devCaptureIndex >= _devCaptureTimes!.Length || now < _devCaptureTimes[_devCaptureIndex]) return;

        string prefix = _devShotOut ?? ProjectSettings.GlobalizePath("user://shots/capture");
        if (prefix.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) prefix = prefix[..^4];
        string label = _devCaptureTimes[_devCaptureIndex].ToString("000.0", CultureInfo.InvariantCulture);
        SaveViewportPng($"{prefix}_{label}.png", $"capture {label}s");
        GD.Print($"dev-shot: away={_session.IsAway} garage={_session.IsInGarage} sighting={_rareSightingDirector.Active?.Id} p={_rareSightingDirector.Progress:F3} view={_view} state={_state}");
        _devCaptureIndex++;
        if (_devCaptureIndex >= _devCaptureTimes.Length)
            Quit(save: false);
    }

    private void UpdateSmokeScenario()
    {
        if (_smokeFinished || _activeSmokeScenario is null) return;

        double now = _clock.Elapsed.TotalSeconds;
        string name = _activeSmokeScenario.Name;

        if (now > SmokeTimeoutSeconds)
        {
            _smokeFinished = true;
            GD.PrintErr($"SMOKE_FAIL[{name}]: timeout after {now:F1}s");
            Quit(exitCode: 1, save: false);
            return;
        }

        try
        {
            SmokeStepResult result = _activeSmokeScenario.Tick(this, now, out string? msg);
            switch (result)
            {
                case SmokeStepResult.Continue:
                    return;
                case SmokeStepResult.Passed:
                    _smokeFinished = true;
                    GD.Print(string.IsNullOrEmpty(msg) ? $"SMOKE_PASS[{name}]" : $"SMOKE_PASS[{name}] {msg}");
                    Quit(exitCode: 0, save: false);
                    return;
                case SmokeStepResult.PassedWithSave:
                    _smokeFinished = true;
                    GD.Print(string.IsNullOrEmpty(msg) ? $"SMOKE_PASS[{name}]" : $"SMOKE_PASS[{name}] {msg}");
                    Quit(exitCode: 0, save: true);
                    return;
                case SmokeStepResult.Failed:
                    _smokeFinished = true;
                    GD.PrintErr($"SMOKE_FAIL[{name}]: {msg ?? "assertion failed"}");
                    Quit(exitCode: 1, save: false);
                    return;
            }
        }
        catch (Exception ex)
        {
            _smokeFinished = true;
            GD.PrintErr($"SMOKE_FAIL[{name}]: unhandled exception: {ex}");
            Quit(exitCode: 1, save: false);
        }
    }

    private void DrainAllPendingNarrative()
    {
        while (Story.TryPeekCutscene(out var cut) && cut is not null)
            _session.CompleteCutscene(cut.SourceId);
        while (Story.TryPeekBubble(out var bubble) && bubble is not null)
            _session.AcknowledgeBubble(bubble.EntryId);
    }

    private void SaveViewportPng(string path, string label)
    {
        // 파일 이름만 받으면(--dev-shot-out=shot.png) 디렉터리가 빈 문자열이다(교차 검토 L2).
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var err = GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"dev-shot: {label} -> {path} ({err})");
    }

    private sealed class BootSmokeScenario : ISmokeScenario
    {
        public string Name => "boot";
        public bool SuppressForcedCutscene => false;

        public SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message)
        {
            message = null;
            if (elapsedSeconds < 3.0)
                return SmokeStepResult.Continue;

            if (host._storyLoadError is not null)
            {
                message = $"story load error: {host._storyLoadError}";
                return SmokeStepResult.Failed;
            }
            if (host._listenerError is not null)
            {
                message = $"listener error: {host._listenerError}";
                return SmokeStepResult.Failed;
            }
            if (host.HasPersistentError)
            {
                message = $"persistent error active (saveReadOnly={host._saveReadOnlyReason})";
                return SmokeStepResult.Failed;
            }
            if (host._listener is null)
            {
                message = "DesktopListener is null";
                return SmokeStepResult.Failed;
            }
            string desc = host._listener.Describe();
            if (!desc.Contains("keyboard target=ours", StringComparison.Ordinal))
            {
                message = $"unexpected listener state: {desc}";
                return SmokeStepResult.Failed;
            }
            int chapters = host.Story.GetLoadedChapters().Count;
            if (chapters <= 0)
            {
                message = "no story chapters loaded";
                return SmokeStepResult.Failed;
            }

            message = $"elapsed={elapsedSeconds:F2}s chapters={chapters} {desc}";
            return SmokeStepResult.Passed;
        }
    }

    private sealed class WindowSmokeScenario : ISmokeScenario
    {
        private int _step;
        private double _nextAt = 0.35;
        private Vector2I _dockedSize;
        private float _dockedReveal;
        private Vector2I _expandedSize;
        private Vector2I _collapsedSize;
        private Vector2I _mediumSize;

        public string Name => "window";
        public bool SuppressForcedCutscene => true;

        public SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message)
        {
            message = null;
            if (elapsedSeconds < _nextAt)
                return SmokeStepResult.Continue;

            switch (_step)
            {
                case 0:
                    if (host._cutscene.IsActive) host._cutscene.CloseWithoutComplete();
                    host._preCutsceneState = null;
                    host.ApplyState(DockState.Docked);
                    _step = 1;
                    _nextAt = elapsedSeconds + 0.4;
                    return SmokeStepResult.Continue;

                case 1:
                    if (!AssertOverlayWindowState(host, "Docked", expectClickThrough: false, out _dockedSize, out message))
                        return SmokeStepResult.Failed;
                    _dockedReveal = host._revealAnim.CurrentHeight;
                    host.SwitchToExteriorView(expanded: true);
                    _step = 2;
                    _nextAt = elapsedSeconds + 0.4;
                    return SmokeStepResult.Continue;

                case 2:
                    if (!AssertOverlayWindowState(host, "Expanded", expectClickThrough: false, out _expandedSize, out message))
                        return SmokeStepResult.Failed;
                    // fixed-canvas에서는 OS 창 크기가 상태와 무관하게 같고, 노출 높이(_revealAnim)가 늘어난다.
                    float expandedReveal = host._revealAnim.CurrentHeight;
                    bool grew = host.IsFixedCanvasActive ? expandedReveal > _dockedReveal : _expandedSize.Y > _dockedSize.Y;
                    if (!grew)
                    {
                        message = $"expected Expanded to grow (size {_expandedSize.Y} vs {_dockedSize.Y}, reveal {expandedReveal} vs {_dockedReveal})";
                        return SmokeStepResult.Failed;
                    }
                    host.CollapseToMiniTab();
                    _step = 3;
                    _nextAt = elapsedSeconds + 0.4;
                    return SmokeStepResult.Continue;

                case 3:
                    if (!AssertOverlayWindowState(host, "Collapsed", expectClickThrough: null, out _collapsedSize, out message))
                        return SmokeStepResult.Failed;
                    var expectedCollapsed = new Vector2I(host.Px(CollapsedSizeDp.X), host.Px(CollapsedSizeDp.Y));
                    if (_collapsedSize != expectedCollapsed)
                    {
                        message = $"expected Collapsed tab {expectedCollapsed}, got {_collapsedSize}";
                        return SmokeStepResult.Failed;
                    }

                    IntPtr hwnd = NativeHandle();
                    WindowStyles.SetClickThrough(hwnd, true);
                    var exOn = WindowStyles.ReadExStyle(hwnd);
                    if (!exOn.Transparent)
                    {
                        message = $"SetClickThrough(true) did not set WS_EX_TRANSPARENT (ex=0x{exOn.Raw:X})";
                        return SmokeStepResult.Failed;
                    }
                    WindowStyles.SetClickThrough(hwnd, false);
                    var exOff = WindowStyles.ReadExStyle(hwnd);
                    if (exOff.Transparent)
                    {
                        message = $"SetClickThrough(false) did not clear WS_EX_TRANSPARENT (ex=0x{exOff.Raw:X})";
                        return SmokeStepResult.Failed;
                    }

                    host.SwitchToMediumView();
                    _step = 4;
                    _nextAt = elapsedSeconds + 0.4;
                    return SmokeStepResult.Continue;

                case 4:
                    if (!AssertOverlayWindowState(host, "Medium", expectClickThrough: false, out _mediumSize, out message))
                        return SmokeStepResult.Failed;
                    var expectedMedium = new Vector2I(host.Px(MediumSizeDp.X), host.Px(MediumSizeDp.Y));
                    if (_mediumSize != expectedMedium)
                    {
                        message = $"expected Medium view {expectedMedium}, got {_mediumSize}";
                        return SmokeStepResult.Failed;
                    }
                    if (host._hudRect.Size.X > 0f || (host._compactHud?.Visible ?? false) || (host._hudOverlays?.Visible ?? false)
                        || (host._bubblePanel?.Visible ?? false) || (host._cutscenePanel?.Visible ?? false)
                        || host._exteriorReturnBtnRect.Size.X > 0f || host._dialogueBadgeRect.Size.X > 0f)
                    {
                        message = $"Medium view leaked non-empty hitboxes/controls (hud={host._hudRect}, compactHud={host._compactHud?.Visible}, extRet={host._exteriorReturnBtnRect})";
                        return SmokeStepResult.Failed;
                    }

                    host.ApplyState(DockState.Docked);
                    _step = 5;
                    _nextAt = elapsedSeconds + 0.4;
                    return SmokeStepResult.Continue;

                case 5:
                    if (!AssertOverlayWindowState(host, "DockedRestored", expectClickThrough: false, out var restoredSize, out message))
                        return SmokeStepResult.Failed;
                    if (restoredSize != _dockedSize)
                    {
                        message = $"restored Docked size {restoredSize} != initial {_dockedSize}";
                        return SmokeStepResult.Failed;
                    }
                    message = $"docked={_dockedSize} expanded={_expandedSize} collapsed={_collapsedSize} medium={_mediumSize} clickThroughRoundtrip=ok";
                    return SmokeStepResult.Passed;

                default:
                    message = $"invalid step {_step}";
                    return SmokeStepResult.Failed;
            }
        }
    }

    private sealed class MediumStartSmokeScenario : ISmokeScenario
    {
        private int _step;
        private double _nextAt = 0.4;
        private Vector2I _mediumSize;
        private double _initialProgress;

        public string Name => "medium-start";
        public bool SuppressForcedCutscene => true;

        public SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message)
        {
            message = null;
            if (elapsedSeconds < _nextAt)
                return SmokeStepResult.Continue;

            switch (_step)
            {
                case 0:
                    if (host._state != DockState.Medium)
                    {
                        message = $"expected initial DockState.Medium from --dev-start-view=medium, got {host._state}";
                        return SmokeStepResult.Failed;
                    }
                    if (!AssertOverlayWindowState(host, "MediumStart", expectClickThrough: false, out _mediumSize, out message))
                        return SmokeStepResult.Failed;
                    var expectedMedium = new Vector2I(host.Px(MediumSizeDp.X), host.Px(MediumSizeDp.Y));
                    if (_mediumSize != expectedMedium)
                    {
                        message = $"expected Medium view {expectedMedium}, got {_mediumSize}";
                        return SmokeStepResult.Failed;
                    }
                    if (host._mediumOverlay is not { Visible: true })
                    {
                        message = $"expected MediumOverlay.Visible == true (exists={host._mediumOverlay is not null})";
                        return SmokeStepResult.Failed;
                    }
                    if (host._hudRect.Size.X > 0f || (host._compactHud?.Visible ?? false) || (host._hudOverlays?.Visible ?? false)
                        || (host._bubblePanel?.Visible ?? false) || (host._cutscenePanel?.Visible ?? false)
                        || host._exteriorReturnBtnRect.Size.X > 0f || host._dialogueBadgeRect.Size.X > 0f)
                    {
                        message = $"MediumStart leaked non-empty hitboxes/controls (hud={host._hudRect}, compactHud={host._compactHud?.Visible}, extRet={host._exteriorReturnBtnRect})";
                        return SmokeStepResult.Failed;
                    }
                    _initialProgress = host._rareSightingDirector.Progress;
                    _step = 1;
                    _nextAt = elapsedSeconds + 0.8;
                    return SmokeStepResult.Continue;

                case 1:
                    if (host._state != DockState.Medium)
                    {
                        message = $"expected DockState.Medium to persist, got {host._state}";
                        return SmokeStepResult.Failed;
                    }
                    double afterProgress = host._rareSightingDirector.Progress;
                    if (host._devSightingForced)
                    {
                        if (!host._rareSightingDirector.IsActive)
                        {
                            message = "forced rare sighting stopped unexpectedly in Medium view";
                            return SmokeStepResult.Failed;
                        }
                        if (afterProgress <= _initialProgress)
                        {
                            message = $"expected forced rare sighting progress to advance in Medium view ({_initialProgress:F4} -> {afterProgress:F4})";
                            return SmokeStepResult.Failed;
                        }
                    }
                    message = $"state={host._state} size={_mediumSize} sightingProgress={_initialProgress:F3}->{afterProgress:F3}";
                    return SmokeStepResult.Passed;

                default:
                    message = $"invalid step {_step}";
                    return SmokeStepResult.Failed;
            }
        }
    }

    private static bool AssertOverlayWindowState(
        Main host,
        string label,
        bool? expectClickThrough,
        out Vector2I actualSize,
        out string? error)
    {
        actualSize = DisplayServer.WindowGetSize();
        error = null;

        IntPtr hwnd = NativeHandle();
        if (hwnd == IntPtr.Zero)
        {
            error = $"{label}: native hwnd is zero";
            return false;
        }

        var ex = WindowStyles.ReadExStyle(hwnd);
        if (!ex.Layered || !ex.ToolWindow || !ex.NoActivate || ex.AppWindow)
        {
            error = $"{label}: overlay style mismatch (ex=0x{ex.Raw:X} layered={ex.Layered} tool={ex.ToolWindow} noActivate={ex.NoActivate} app={ex.AppWindow})";
            return false;
        }
        // fixed-canvas에서는 클릭 투과가 실제 마우스 위치(투명 여백 위인지)에 달려 있어 상태만으로 기대값을 정할 수 없다.
        // 투과 토글 자체는 SetClickThrough 왕복 검사가 맡는다.
        if (host.IsFixedCanvasActive && label != "Collapsed")
            expectClickThrough = null;
        if (expectClickThrough.HasValue && ex.Transparent != expectClickThrough.Value)
        {
            error = $"{label}: WS_EX_TRANSPARENT={ex.Transparent}, expected={expectClickThrough.Value}";
            return false;
        }
        if (actualSize != host._osWinSize)
        {
            error = $"{label}: DisplayServer size {actualSize} != target {host._osWinSize}";
            return false;
        }
        if (!WindowGeometry.TryGetRect(hwnd, out _, out _, out int nw, out int nh))
        {
            error = $"{label}: WindowGeometry.TryGetRect failed";
            return false;
        }
        if (nw != host._osWinSize.X || nh != host._osWinSize.Y)
        {
            error = $"{label}: native rect size ({nw}x{nh}) != target ({host._osWinSize.X}x{host._osWinSize.Y})";
            return false;
        }
        return true;
    }

    private sealed class PartySmokeScenario : ISmokeScenario
    {
        private int _step;
        private double _nextAt = 0.4;
        private string? _climaxSourceId;

        public string Name => "party";
        public bool SuppressForcedCutscene => true;

        public SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message)
        {
            message = null;
            if (elapsedSeconds < _nextAt)
                return SmokeStepResult.Continue;

            switch (_step)
            {
                case 0:
                    if (host._cutscene.IsActive) host._cutscene.CloseWithoutComplete();
                    host._preCutsceneState = null;

                    if (!DevJumps.JumpToSectionClimaxReady(host._session))
                    {
                        message = "DevJumps.JumpToSectionClimaxReady returned false";
                        return SmokeStepResult.Failed;
                    }
                    host.DrainAllPendingNarrative();

                    var readyState = EmotionTunerPanel.Evaluate(host.Story, host.Sim);
                    if (readyState.Phase != EmotionTunerPhase.Ready)
                    {
                        message = $"expected EmotionTunerPhase.Ready, got {readyState.Phase}";
                        return SmokeStepResult.Failed;
                    }

                    var unlock = host._session.TryUnlockCurrentEmotion();
                    if (!unlock.Succeeded)
                    {
                        message = $"TryUnlockCurrentEmotion failed: {unlock}";
                        return SmokeStepResult.Failed;
                    }

                    var awaitingState = EmotionTunerPanel.Evaluate(host.Story, host.Sim);
                    if (awaitingState.Phase != EmotionTunerPhase.AwaitingScene)
                    {
                        message = $"expected EmotionTunerPhase.AwaitingScene after unlock, got {awaitingState.Phase}";
                        return SmokeStepResult.Failed;
                    }

                    var climax = EmotionTunerPanel.FindPendingClimax(host.Story, awaitingState);
                    if (climax is null)
                    {
                        message = "FindPendingClimax returned null";
                        return SmokeStepResult.Failed;
                    }

                    _climaxSourceId = climax.SourceId;
                    host.OpenCutscene(climax, isReplay: false);
                    host._cutscene.DevJumpToLine(climax.Lines.Count - 1);
                    _step = 1;
                    _nextAt = elapsedSeconds + 0.8;
                    return SmokeStepResult.Continue;

                case 1:
                    if (!string.IsNullOrEmpty(host._devShotOut))
                        host.SaveViewportPng(host._devShotOut, "party");

                    host._session.CompleteCutscene(_climaxSourceId!);
                    host._cutscene.CloseWithoutComplete();

                    var completedState = EmotionTunerPanel.Evaluate(host.Story, host.Sim);
                    if (completedState.Phase != EmotionTunerPhase.Completed)
                    {
                        message = $"expected EmotionTunerPhase.Completed after climax, got {completedState.Phase}";
                        return SmokeStepResult.Failed;
                    }

                    message = $"phases=Ready->AwaitingScene->Completed emotion={completedState.EmotionId}";
                    return SmokeStepResult.Passed;

                default:
                    message = $"invalid step {_step}";
                    return SmokeStepResult.Failed;
            }
        }
    }

    private sealed class SaveRoundtripSmokeScenario : ISmokeScenario
    {
        private int _step;
        private double _nextAt = 0.4;

        public string Name => "save-roundtrip";
        public bool SuppressForcedCutscene => true;

        public SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message)
        {
            message = null;
            if (elapsedSeconds < _nextAt)
                return SmokeStepResult.Continue;

            if (host._startedFreshGame)
            {
                if (!host.CanAutoSave)
                {
                    message = "write phase requires CanAutoSave == true (do not pass --no-save)";
                    return SmokeStepResult.Failed;
                }
                if (host._cutscene.IsActive) host._cutscene.CloseWithoutComplete();
                host._preCutsceneState = null;

                if (!DevJumps.JumpToSectionClimaxReady(host._session))
                {
                    message = "DevJumps.JumpToSectionClimaxReady returned false";
                    return SmokeStepResult.Failed;
                }
                host.DrainAllPendingNarrative();

                GD.Print(string.Create(
                    CultureInfo.InvariantCulture,
                    $"SMOKE_STATE stops={host.Sim.SectionStops} coins={host.Sim.Coins:R} gears={host.Sim.Gears:R}"));
                message = $"phase=write stops={host.Sim.SectionStops}";
                return SmokeStepResult.PassedWithSave;
            }

            // 2회차: 저장 복원 + ~600초 1회 오프라인 정산 + 배지 표시 단언
            switch (_step)
            {
                case 0:
                    if (host._cutscene.IsActive) host._cutscene.CloseWithoutComplete();
                    host._preCutsceneState = null;
                    host.UpdateControlUiLayout();

                    if (!host._startupSettlement.HasValue)
                    {
                        message = "startup settlement was null on reload";
                        return SmokeStepResult.Failed;
                    }
                    double applied = host._startupSettlement.Value.AppliedSeconds;
                    if (applied < 540.0 || applied > 660.0)
                    {
                        message = $"expected startup settlement ~600s (540..660), got {applied:F1}s";
                        return SmokeStepResult.Failed;
                    }
                    if (!host.Sim.HasPendingOfflineRewards)
                    {
                        message = "expected Sim.HasPendingOfflineRewards == true";
                        return SmokeStepResult.Failed;
                    }
                    if (Math.Abs(host.Sim.PendingOfflineSeconds - applied) > 1.0)
                    {
                        message = $"PendingOfflineSeconds ({host.Sim.PendingOfflineSeconds:F1}) != applied ({applied:F1})";
                        return SmokeStepResult.Failed;
                    }
                    if (host._offlineBadge is null || !host._offlineBadge.Visible)
                    {
                        message = $"expected OfflineReportBadge.Visible == true (badge={host._offlineBadge is not null})";
                        return SmokeStepResult.Failed;
                    }

                    _step = 1;
                    _nextAt = elapsedSeconds + 1.2;
                    return SmokeStepResult.Continue;

                case 1:
                    if (host._runtimeOfflineSettleCount != 0)
                    {
                        message = $"expected 0 runtime offline settles after startup settle, got {host._runtimeOfflineSettleCount}";
                        return SmokeStepResult.Failed;
                    }
                    double expectedApplied = host._startupSettlement!.Value.AppliedSeconds;
                    if (Math.Abs(host.Sim.PendingOfflineSeconds - expectedApplied) > 1.0)
                    {
                        message = $"offline settlement mutated after startup ({host.Sim.PendingOfflineSeconds:F1} vs {expectedApplied:F1})";
                        return SmokeStepResult.Failed;
                    }
                    if (host._offlineBadge is null || !host._offlineBadge.Visible)
                    {
                        message = "OfflineReportBadge hid unexpectedly";
                        return SmokeStepResult.Failed;
                    }

                    GD.Print(string.Create(
                        CultureInfo.InvariantCulture,
                        $"SMOKE_RESTORED stops={host._startupRestoredStops} coins={host._startupRestoredCoins:R} gears={host._startupRestoredGears:R} applied={expectedApplied:F1}"));
                    message = $"phase=verify stops={host._startupRestoredStops} applied={expectedApplied:F1}s";
                    return SmokeStepResult.Passed;

                default:
                    message = $"invalid step {_step}";
                    return SmokeStepResult.Failed;
            }
        }
    }
}
