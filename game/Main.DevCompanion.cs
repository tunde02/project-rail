using System;
using System.Collections.Generic;
using System.Globalization;
using DesktopRail.Core.Companion;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

public partial class Main
{
    private string? _devUiMode;
    private bool _devUiApplied;
    private Vector2I _devScreenSize;
    private float _devScreenScale;

    private void InitDevCompanion(string[] userArgs)
    {
        for (int i = 0; i < userArgs.Length; i++)
        {
            if (TryMatchDevArg(userArgs, ref i, "--dev-ui", out string uiVal))
                _devUiMode = uiVal.ToLowerInvariant();
            else if (TryMatchDevArg(userArgs, ref i, "--dev-screen", out string screenVal))
                TryParseDevScreen(screenVal);
        }
        if (_devUiMode is not null && !_noSaveMode)
        {
            GD.PushWarning("--dev-ui는 세이브를 바꾸므로 --no-save와 함께일 때만 적용한다.");
            _devUiMode = null;
        }
    }

    private void TryParseDevScreen(string value)
    {
             string[] atParts = value.Split('@');
        string[] wh = atParts[0].Split('x', 'X');
        if (wh.Length != 2 || !int.TryParse(wh[0], out int w) || !int.TryParse(wh[1], out int h) || w < 640 || h < 360) return;
        float scale = 1f;
        if (atParts.Length > 1 && !float.TryParse(atParts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out scale)) return;
        _devScreenSize = new Vector2I(w, h);
        _devScreenScale = Math.Clamp(scale, 1f, 3f);
    }

     private void ApplyDevScreenOverride(ref Rect2I usable, ref Vector2I screenSize)
    {
        if (_devScreenSize.X <= 0) return;
        _scale = _devScreenScale;
        int taskbar = Mathf.RoundToInt(40f * _devScreenScale);
        screenSize = _devScreenSize;
        usable = new Rect2I(usable.Position, _devScreenSize.X, _devScreenSize.Y - taskbar);
    }

       private DesktopRail.Core.GameSession CreateDevUiSession(DesktopRail.Core.GameSession fresh, IReadOnlyList<DesktopRail.Core.Story.StoryChapterData> chapters,
        DesktopRail.Core.Codex.CodexCatalog? codex, DateTimeOffset utcNow)
    {
        if (_devUiMode is not ("weather-tuner" or "quest-popup" or "quest-popup-expanded" or "quest-story" or "quest-medium" or "quest-mini"
            or "codex-postcards" or "codex-postcard-detail" or "sighting-obs")) return fresh;
        var snap = fresh.CaptureSnapshot(utcNow);
        snap.Story.UnlockedEmotionIds.Add(CompanionGate.FirstEmotionId);
        return DesktopRail.Core.GameSession.FromSnapshot(snap, chapters, codex);
    }

    private void UpdateDevCompanionUi()
    {
        if (_devUiMode is null || _devUiApplied || _clock.Elapsed.TotalSeconds < 0.6) return;
        _devUiApplied = true;
        var utcNow = DateTimeOffset.UtcNow;

        void SeedTodos()
        {
            if (_session.TodoItems.Count > 0) return;
            _session.AddTodo("기획서 PPT 정리", utcNow);
            _session.AddTodo("API 문서 읽기", utcNow);
            _session.AddTodo("docker 이미지 빌드", utcNow);
        }

        switch (_devUiMode)
        {
            case "todo":
                SeedTodos();
                _todoPanel?.Open();
                break;
            case "todo-expanded":
                SwitchToInteriorView();
                SeedTodos();
                _todoPanel?.Open();
                break;
            case "choice":
            case "choice-dot":
                SeedTodos();
                _chatPrompt.Arm(_girlChat, BuildGirlChatContext(), _session.TodoItems, "chat_todo_progress_before");
                if (_devUiMode == "choice")
                    OpenGirlCasualChat();
                break;
            case "stamps":
                SeedTodos();
                _session.SetTodoCompleted(_session.TodoItems[^1].Id, true, utcNow);
                _session.RecordDailyKeystrokes(10_500, utcNow);
                SwitchToJournalView();
                _journalTab?.OpenStampView();
                break;
            case "lifetime":
                SeedTodos();
                _session.SetTodoCompleted(_session.TodoItems[^1].Id, true, utcNow);
                _session.RecordDailyKeystrokes(3_210, utcNow);
                SwitchToResourceView();
                break;
            case "sound-mixer":
            case "sound-mixer-expanded":
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                if (_devUiMode == "sound-mixer-expanded")
                    SwitchToInteriorView();
                _soundPanel?.SetMixerExpanded(true);
                if (_soundPanel is { IsOpen: false })
                    ToggleSoundPanel();
                break;
            case "weather-tuner":
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                Sim.GrantResources(0, 30_000);
                DesktopRail.Core.Dev.DevJumps.SetLegProgressRatio(_session, 0.1);
                Sim.SetFuelTank(Sim.TankCapacity);
                foreach (var k in new[] { WeatherKind.Fireflies, WeatherKind.LightRain, WeatherKind.FrostSnow, WeatherKind.SunshowerSparkle })
                    _session.TryUnlockWeatherModule(k, out _);
                if (!_session.TryStartWeatherTuner(WeatherKind.Fireflies, out string? tunerFail))
                    GD.PushWarning($"dev-ui weather-tuner: 가동 실패 {tunerFail}");
                SwitchToInteriorView();
                _tunerCard?.SelectWeatherTab(true);
                break;
            case "quest-medium":
            case "quest-mini":
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                SeedDevQuests(utcNow);
                if (_devUiMode == "quest-medium") { SwitchToMediumView(); break; }
                DrainAllPendingNarrative();
                CollapseToMiniTab();
                break;
            case "quest-popup":
            case "quest-popup-expanded":
            case "quest-story":
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                if (_devUiMode == "quest-popup-expanded")
                    SwitchToExteriorView(expanded: true, hideHud: false);
                string? storyId = SeedDevQuests(utcNow);
                if (_devUiMode == "quest-story" && storyId is not null)
                {
                    OpenQuestPanel();
                    TryStartQuestStory(storyId);
                }
                else
                {
                    OpenQuestPanel();
                }
                break;
            case "codex-postcards":
            case "codex-postcard-detail":
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                foreach (string id in DevPostcardSeed)
                {
                    _session.DiscoverPostcard(id);
                    if (_session.SightingScripts.FindByPostcardId(id) is { } seen) _session.MarkSightingScriptObserved(seen.Id);
                }
                SwitchToCodexView();
                if (_devUiMode == "codex-postcards") _codexTab?.SelectPostcardFilter();
                else _codexTab?.OpenPostcardDetail(PostcardCatalog.EtherAuroraId);
                break;
            case "sighting-obs":
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                DrainAllPendingNarrative();
                if (PostcardCatalog.FindById(PostcardCatalog.EtherAuroraId) is { } aurora && _session.DiscoverPostcard(aurora.Id)
                    && !TryPlaySightingObservationScript(aurora, fromUserClick: true))
                    GD.PushWarning("dev-ui sighting-obs: 관찰 대화를 열지 못함");
                break;
            default:
                GD.PushWarning($"알 수 없는 --dev-ui 값: {_devUiMode}");
                break;
        }
        GD.Print($"dev-ui: applied {_devUiMode} state={_state} view={_view} scale={_scale:0.00} win={_winSize}");
    }

     private static readonly string[] DevPostcardSeed =
    {
        PostcardCatalog.AirshipFleetId, PostcardCatalog.SunsetBirdsId,
        PostcardCatalog.ClocktowerFireworksEtherId, PostcardCatalog.EtherAuroraId,
    };

     private static bool TryParseDevWeatherKind(string value, out WeatherKind kind)
    {
        kind = value.ToLowerInvariant() switch
        {
            "rain" or "lightrain" => WeatherKind.LightRain,
            "fireflies" => WeatherKind.Fireflies,
            "meteor" or "meteorshower" => WeatherKind.MeteorShower,
            "frost" or "frostsnow" => WeatherKind.FrostSnow,
            "mist" or "goldensteammist" => WeatherKind.GoldenSteamMist,
            "sunshower" or "sunshowersparkle" => WeatherKind.SunshowerSparkle,
            _ => WeatherKind.Clear,
        };
        return kind != WeatherKind.Clear;
    }

     private static string ResolveDevSightingId(string value) => value.ToLowerInvariant() switch
    {
        "airship" => PostcardCatalog.AirshipFleetId,
        "birds" => PostcardCatalog.SunsetBirdsId,
        "fireworks" => PostcardCatalog.ClocktowerFireworksId,
        "express" => PostcardCatalog.ExpressPassId,
        "airship-gold" => PostcardCatalog.AirshipFleetGoldId,
        "birds-frost" => PostcardCatalog.SunsetBirdsFrostId,
        "fireworks-ether" => PostcardCatalog.ClocktowerFireworksEtherId,
        "express-midnight" => PostcardCatalog.ExpressPassMidnightId,
        "aurora" => PostcardCatalog.EtherAuroraId,
        _ => value,
    };

        private string? SeedDevQuests(DateTimeOffset utcNow)
    {
        string? Accept(string questId)
        {
            string? id = _session.ForceOfferQuest(questId);
            if (id is not null) _session.AcceptQuest(id);
            else GD.PushWarning($"dev-ui quest: 제안 실패 {questId}");
            return id;
        }

        Sim.GrantResources(0, 4_000);
        Accept("q_focus_watchmaker");
        Accept("q_focus_cartographer");
        Accept("q_key_stenographer");
        Accept("q_key_typesetter");
        _session.RecordDailyKeystrokes(350, utcNow);
        _session.RecordDailyKeystrokes(420, utcNow);
        Accept("q_deliver_gears_coins");
        string? storyId = Accept("q_story_old_ticket");
        _session.ForceOfferQuest("q_weather_meteor");
        return storyId;
    }

    private sealed class TodoInputSmokeScenario : ISmokeScenario
    {
        private int _step;
        private double _nextAt = 0.5;
        private WindowStyles.ExStyleSnapshot _exBefore;
        private bool _granted;
        private bool _firstGranted;
        private IntPtr _prev;
        private bool _restoredToPrev;
        private string _exits = "";

        public string Name => "todo-input";
        public bool SuppressForcedCutscene => true;

        public SmokeStepResult Tick(Main host, double elapsedSeconds, out string? message)
        {
            message = null;
            if (elapsedSeconds < _nextAt)
                return SmokeStepResult.Continue;
            _nextAt = elapsedSeconds + 0.4;
            IntPtr hwnd = NativeHandle();

            switch (_step++)
            {
                case 0:
                    if (host._cutscene.IsActive) host._cutscene.CloseWithoutComplete();
                    host._preCutsceneState = null;
                    host.ApplyState(DockState.Docked);
                    host.ToggleSoundPanel();
                    return SmokeStepResult.Continue;

                case 1:
                    if (host._todoPanel is null)
                    {
                        message = "TodoPopupPanel not mounted";
                        return SmokeStepResult.Failed;
                    }
                    if (host._soundPanel is { IsOpen: false })
                    {
                        message = "sound panel did not open (precondition for dock exclusivity)";
                        return SmokeStepResult.Failed;
                    }
                    _exBefore = WindowStyles.ReadExStyle(hwnd);
                    host.ToggleTodoPanel();
                    return SmokeStepResult.Continue;

                case 2:
                    if (!host._todoPanel!.IsOpen || (host._soundPanel?.IsOpen ?? false))
                    {
                        message = $"dock exclusivity failed (todo={host._todoPanel.IsOpen}, sound={host._soundPanel?.IsOpen})";
                        return SmokeStepResult.Failed;
                    }
                    host._todoPanel.BeginEditing();
                    if (!host._isTextInputFocused)
                    {
                        message = "BeginEditing did not enter text input mode (EditingToggled not raised)";
                        return SmokeStepResult.Failed;
                    }
                    _granted = host._textInputForegroundGranted;
                    _firstGranted = _granted;
                    _prev = host._prevForeground;
                    _nextAt = elapsedSeconds + 0.15;
                    return SmokeStepResult.Continue;

                case 3:
                    if (!CheckStyles(hwnd, "during-input", out message))
                        return SmokeStepResult.Failed;
                    if (_granted)
                    {
                        if (!WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow()))
                        {
                            message = "SetForeground reported success but foreground is not ours";
                            return SmokeStepResult.Failed;
                        }
                        if (!host._isTextInputFocused)
                        {
                            message = $"text input exited early (reason={host._lastTextInputExitReason})";
                            return SmokeStepResult.Failed;
                        }
                    }
                    host._todoPanel!.SetInputTextForTest("스모크 메모 PPT");
                    host.OnTodoAddRequested();
                    return SmokeStepResult.Continue;

                case 4:
                    if (_granted && (!host._isTextInputFocused || !host._todoPanel!.IsEditing))
                    {
                        message = $"submit did not keep text input focused (focused={host._isTextInputFocused}, editing={host._todoPanel!.IsEditing})";
                        return SmokeStepResult.Failed;
                    }
                    _exits += "submit-kept";
                    if (host._session.TodoItems.Count != 1 || host._session.TodoItems[0].Text != "스모크 메모 PPT")
                    {
                        message = $"todo not added (count={host._session.TodoItems.Count})";
                        return SmokeStepResult.Failed;
                    }
                    if (!CheckStyles(hwnd, "after-submit", out message))
                        return SmokeStepResult.Failed;
                    if (!host._isTextInputFocused) host._todoPanel!.BeginEditing();
                    host.CollapseToMiniTab();
                    return SmokeStepResult.Continue;

                case 5:
                    if (host._isTextInputFocused || host._lastTextInputExitReason != "view-change" || host._todoPanel!.IsOpen)
                    {
                        message = $"collapse did not exit text input/close memo (focused={host._isTextInputFocused}, reason={host._lastTextInputExitReason}, open={host._todoPanel!.IsOpen})";
                        return SmokeStepResult.Failed;
                    }
                    _exits += ",view-change";
                    host.ApplyState(DockState.Docked);
                    return SmokeStepResult.Continue;

                case 6:
                    host.ToggleTodoPanel();
                    host._todoPanel!.BeginEditing();
                                                      _granted = host._textInputForegroundGranted;
                    _nextAt = elapsedSeconds + 0.1;
                    return SmokeStepResult.Continue;

                case 7:
                    if (_granted && !host._isTextInputFocused)
                    {
                        message = $"second text input exited early (reason={host._lastTextInputExitReason})";
                        return SmokeStepResult.Failed;
                    }
                    host.HandleTextInputKey(new InputEventKey { Pressed = true, Keycode = Key.Escape });
                    return SmokeStepResult.Continue;

                case 8:
                    if (host._isTextInputFocused || (_granted && host._lastTextInputExitReason != "escape"))
                    {
                        message = $"Esc did not exit text input (focused={host._isTextInputFocused}, reason={host._lastTextInputExitReason})";
                        return SmokeStepResult.Failed;
                    }
                    _exits += "," + host._lastTextInputExitReason;
                    if (!CheckRestored(host, "escape", out message))
                        return SmokeStepResult.Failed;
                    if (!AssertOverlayWindowState(host, "DockedAfterTodo", expectClickThrough: null, out _, out message))
                        return SmokeStepResult.Failed;
                    message = $"fgSwitched=first:{_firstGranted},second:{_granted} prev=0x{_prev:X} restoredToPrev={_restoredToPrev} exits={_exits} " +
                              $"styles=ok clickThrough=unchanged exclusivity=ok";
                    return SmokeStepResult.Passed;

                default:
                    message = $"invalid step {_step}";
                    return SmokeStepResult.Failed;
            }
        }

        private bool CheckStyles(IntPtr hwnd, string label, out string? error)
        {
            error = null;
            var ex = WindowStyles.ReadExStyle(hwnd);
            if (!ex.Layered || !ex.ToolWindow || !ex.NoActivate || ex.AppWindow)
            {
                error = $"{label}: overlay style changed (ex=0x{ex.Raw:X})";
                return false;
            }
            // 클릭 투과(WS_EX_TRANSPARENT)는 입력 모드가 바꾸지 않는다(5.2절 핵심 원칙).
            if (ex.Transparent != _exBefore.Transparent)
            {
                error = $"{label}: WS_EX_TRANSPARENT changed {_exBefore.Transparent} -> {ex.Transparent}";
                return false;
            }
            return true;
        }

        private bool CheckRestored(Main host, string label, out string? error)
        {
            error = null;
            if (!_granted) return true;
            IntPtr fg = WindowStyles.GetForegroundWindow();
            if (WindowStyles.IsWindowInCurrentProcess(fg))
            {
                error = $"{label}: foreground still ours after exit (fg=0x{fg:X})";
                return false;
            }
            if (_prev != IntPtr.Zero && WindowStyles.IsValidForegroundTarget(_prev))
                _restoredToPrev = fg == _prev;
            return true;
        }
    }
}
