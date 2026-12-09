using System;
using System.Collections.Generic;
using System.Globalization;
using DesktopRail.Core.Companion;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 동반자 v2 단위 ① 개발 검증 도구(COMPANION_V2_TECH 10절).
/// - --dev-smoke=todo-input : 메모 입력 모드 진입/종료를 코드로 호출해 포그라운드 전환·복귀, 오버레이 확장 스타일 유지,
///                            클릭 투과 비트 불변, 우측 도킹 슬롯 배타, 이탈 조건(Enter·뷰 전환·Esc)을 단언한다.
///                            사용자 마우스·키보드 입력은 만들지 않는다(Esc는 Godot 입력 이벤트 객체를 처리 함수에 직접 넘긴다).
/// - --dev-ui=todo|todo-expanded|choice|choice-dot|stamps|lifetime : --dev-capture 캡처용 화면 준비(--no-save에서만).
/// - --dev-ui=sound-mixer|sound-mixer-expanded|weather-tuner : 단위 ② 믹서 펼침(일반 바·확장 5탭)·기상 조율 탭(예열 중) 캡처.
/// - --dev-ui=quest-popup|quest-popup-expanded|quest-story : 단위 ③ 승객 의뢰 팝업(일반 바·확대 외부 뷰)·이야기 말풍선 캡처.
/// - --dev-ui=quest-medium|quest-mini : 단위 ③ 중간 뷰 [의뢰 N] 배지·최소화 탭 "의뢰 N" 확인.
/// - --dev-ui=weather-tuner : 단위 ④부터 6종 중 4종 해금 + 예열 상태.
/// - --dev-ui=codex-postcards|codex-postcard-detail|sighting-obs : 단위 ④ 도감 엽서(수집 4 + 미수집 단서)·
///   엽서 상세(감상문 + 첫 목격 관찰 기록)·일반 바 [관찰] 말풍선 캡처.
/// - --dev-weather / --dev-sighting 값 해석(TryParseDevWeatherKind·ResolveDevSightingId)도 여기 둔다.
/// - --dev-screen=1280x720@1.25 : 주 모니터 해상도·배율을 흉내 내 720p·125% 배치를 이 PC에서 캡처한다.
/// </summary>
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
        // 형식: 1280x720@1.25
        string[] atParts = value.Split('@');
        string[] wh = atParts[0].Split('x', 'X');
        if (wh.Length != 2 || !int.TryParse(wh[0], out int w) || !int.TryParse(wh[1], out int h) || w < 640 || h < 360) return;
        float scale = 1f;
        if (atParts.Length > 1 && !float.TryParse(atParts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out scale)) return;
        _devScreenSize = new Vector2I(w, h);
        _devScreenScale = Math.Clamp(scale, 1f, 3f);
    }

    /// <summary>ApplyState에서 화면 정보를 읽은 직후 부른다. --dev-screen이 없으면 아무것도 바꾸지 않는다.</summary>
    private void ApplyDevScreenOverride(ref Rect2I usable, ref Vector2I screenSize)
    {
        if (_devScreenSize.X <= 0) return;
        _scale = _devScreenScale;
        int taskbar = Mathf.RoundToInt(40f * _devScreenScale);
        screenSize = _devScreenSize;
        usable = new Rect2I(usable.Position, _devScreenSize.X, _devScreenSize.Y - taskbar);
    }

    /// <summary>
    /// 단위 ② 캡처용 무저장 세션: 기상 조율 탭은 「기쁨」 해금 뒤에만 보이므로 해금 상태 세션을 만든다(--no-save 전용).
    /// </summary>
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
                Sim.GrantResources(0, 300);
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
                DrainAllPendingNarrative(); // 긴급 알림이 없을 때만 "의뢰 N"이 보이므로 대기 서사를 비운다.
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
                    && !TryPlaySightingObservationScript(aurora, _clock.Elapsed.TotalSeconds))
                    GD.PushWarning("dev-ui sighting-obs: 관찰 대화를 열지 못함");
                break;
            default:
                GD.PushWarning($"알 수 없는 --dev-ui 값: {_devUiMode}");
                break;
        }
        GD.Print($"dev-ui: applied {_devUiMode} state={_state} view={_view} scale={_scale:0.00} win={_winSize}");
    }

    /// <summary>캡처용 수집 엽서 4장(기본 2 + 변종 1 + 오로라). 나머지 5장은 미수집 단서로 보인다.</summary>
    private static readonly string[] DevPostcardSeed =
    {
        PostcardCatalog.AirshipFleetId, PostcardCatalog.SunsetBirdsId,
        PostcardCatalog.ClocktowerFireworksEtherId, PostcardCatalog.EtherAuroraId,
    };

    /// <summary>--dev-weather 값 → 기상(맑음이면 false).</summary>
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

    /// <summary>--dev-sighting 별칭 → 엽서 ID(별칭이 아니면 그대로 ID로 본다).</summary>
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

    /// <summary>
    /// 캡처용 의뢰 시드: 집중 2건(뒤쪽은 동종 대기)·완료 가능(타자)·진행(타자)·납품·이야기를 수락하고 감상 1건을 제안으로 둔다.
    /// 이야기 의뢰 인스턴스 id를 돌려준다.
    /// </summary>
    private string? SeedDevQuests(DateTimeOffset utcNow)
    {
        string? Accept(string questId)
        {
            string? id = _session.ForceOfferQuest(questId);
            if (id is not null) _session.AcceptQuest(id);
            else GD.PushWarning($"dev-ui quest: 제안 실패 {questId}");
            return id;
        }

        Sim.GrantResources(0, 40);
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
                    _nextAt = elapsedSeconds + 0.15; // 포그라운드 이탈 유예(0.25초) 안에 상태를 본다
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
                    if (host._isTextInputFocused || host._lastTextInputExitReason != "submit")
                    {
                        message = $"submit did not exit text input (focused={host._isTextInputFocused}, reason={host._lastTextInputExitReason})";
                        return SmokeStepResult.Failed;
                    }
                    _exits += "submit";
                    if (host._session.TodoItems.Count != 1 || host._session.TodoItems[0].Text != "스모크 메모 PPT")
                    {
                        message = $"todo not added (count={host._session.TodoItems.Count})";
                        return SmokeStepResult.Failed;
                    }
                    if (!CheckRestored(host, "submit", out message))
                        return SmokeStepResult.Failed;
                    if (!CheckStyles(hwnd, "after-submit", out message))
                        return SmokeStepResult.Failed;
                    host._todoPanel!.BeginEditing();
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
                    // 포그라운드를 돌려준 뒤에는 사용자 입력 없이 다시 얻지 못할 수 있다(Windows 포그라운드 잠금).
                    // 그때는 다음 프레임 판정으로 안전하게 정리되는지만 본다.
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
            if (!_granted) return true; // 포그라운드를 얻지 못했으면 되돌릴 것도 없다.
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
