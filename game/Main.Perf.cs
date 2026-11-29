using System;
using System.Diagnostics;
using System.Linq;
using DesktopRail.Core;
using DesktopRail.Core.Dev;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 뷰 렌더링 측정 도구(docs/VIEW_RENDER_STUDY.md 11절). 개발 옵션으로만 켜진다.
/// - --dev-perf: 프레임·전환 기록(user://perf/)
/// - --dev-window-mode=cycle: 일반 바 → 외부 뷰 → 구역 상세 → 외부 뷰 순환(강제 컷신 억제)
/// - --dev-cycle-seconds=N: 순환 간격(기본 3초)
/// - --dev-flicker-probe: 전환 전후 화면 하단 공통 띠를 캡처해 깜빡임 판정(순환 모드에서만)
/// - --dev-probe-region=full: 탐침 영역을 하단 띠 대신 확장 창 전체로(커질 때 윗부분 섬광까지 잡는다)
/// - --dev-motion=stopped: 다음 역에 세워 정차 상태로 측정
/// - --dev-perf-seconds=N: N초 뒤 자동 종료
/// </summary>
public partial class Main
{
    private const double ProbeLeadSeconds = 0.3;
    private const double ProbeDurationMs = 1100;

    private PerfRecorder? _perf;
    private bool _devWindowCycle;
    private bool _devFlickerProbe;
    private bool _devStartExpanded;
    private double _devPerfSeconds;
    private double _devCycleSeconds = 3.0;
    private double _windowCycleTimer;
    private int _windowCycleIndex;
    private bool _probeArmed;
    private ScreenStripProbe? _probe;
    private double _probeTransitionMs = -1;
    private int _probeTransitionId;
    private int _dockedHeightPx;
    private double _lastDrawMs;
    private readonly Stopwatch _drawWatch = new();
    private string _perfLastLabel = "";
    private int _perfLastLogicalHeight;
    private bool _measureRenderTime;
    private bool _probeFullWindow;
    private int _expandedHeightPx;

    private void InitDevPerf(string[] userArgs)
    {
        _devWindowCycle = string.Equals(ReadDevOptionValue(userArgs, "--dev-window-mode"), "cycle", StringComparison.OrdinalIgnoreCase);
        _devFlickerProbe = userArgs.Contains("--dev-flicker-probe");
        _probeFullWindow = string.Equals(ReadDevOptionValue(userArgs, "--dev-probe-region"), "full", StringComparison.OrdinalIgnoreCase);
        _devStartExpanded = string.Equals(ReadDevOptionValue(userArgs, "--dev-start-view"), "expanded", StringComparison.OrdinalIgnoreCase);
        _devAnimEnabled = !string.Equals(ReadDevOptionValue(userArgs, "--dev-anim"), "off", StringComparison.OrdinalIgnoreCase);
        if (string.Equals(ReadDevOptionValue(userArgs, "--dev-motion"), "stopped", StringComparison.OrdinalIgnoreCase))
        {
            // 정차 상태 측정: 다음 역에 바로 세우고 머무르기로 붙잡아 둔다(외부 뷰는 첫 Update에서 감속 연출 없이 스냅).
            DevJumps.JumpToNextStation(_session);
            if (Sim.MotionState == TrainMotionState.DockedAtStation)
                Sim.ToggleStay();
            GD.Print($"dev-perf: motion={Sim.MotionState}");
        }
        _devPerfSeconds = ReadDevNumber(userArgs, "--dev-perf-seconds", 0, 0, 3600);
        _devCycleSeconds = ReadDevNumber(userArgs, "--dev-cycle-seconds", 3.0, 1.0, 60.0);
        if (!userArgs.Contains("--dev-perf") && !_devWindowCycle) return;

        string? outDir = ReadDevOptionValue(userArgs, "--dev-perf-out");
        string label = ReadDevOptionValue(userArgs, "--dev-perf-label") ?? ResizeModeName;
        _perf = new PerfRecorder(label, outDir);
        var rid = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(rid, true);
        _measureRenderTime = true;
        if (_devFlickerProbe) _probe = new ScreenStripProbe();
        GD.Print($"dev-perf: recording to {_perf.Prefix} (cycle={_devWindowCycle} probe={_devFlickerProbe} resize={ResizeModeName} anim={_devAnimEnabled} start_expanded={_devStartExpanded})");
    }

    private static double ReadDevNumber(string[] args, string flagName, double fallback, double min, double max)
    {
        string? raw = ReadDevOptionValue(args, flagName);
        if (raw is not null
            && double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
            && !double.IsNaN(v))
            return Math.Clamp(v, min, max);
        return fallback;
    }

    private string PerfStateLabel() => $"{_state}/{_view}{(_cutscene.IsActive ? "/cut" : "")}";

    /// <summary>_Process 맨 앞에서 부른다. 직전 프레임의 그리기 시간과 렌더 모니터를 기록한다.</summary>
    private void PerfFrame(double delta)
    {
        if (_perf is null) return;
        double renderCpu = 0, renderGpu = 0;
        if (_measureRenderTime)
        {
            var rid = GetViewport().GetViewportRid();
            renderCpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
            renderGpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        }
        _perf.RecordFrame(
            _clock.Elapsed.TotalSeconds,
            delta * 1000.0,
            Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0,
            _lastDrawMs,
            renderCpu,
            renderGpu,
            0.0,
            _exterior.BackgroundCommandCount,
            (long)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame),
            (long)Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame),
            (long)Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame),
            _state.ToString(), _view.ToString(), _winSize);

        UpdateWindowCycle(delta);
        CollectProbeResult();

        if (_devPerfSeconds > 0 && _clock.Elapsed.TotalSeconds >= _devPerfSeconds)
        {
            _devPerfSeconds = 0;
            Quit(save: false);
        }
    }

    private void PerfBeginDraw()
    {
        if (_perf is not null) _drawWatch.Restart();
    }

    private void PerfEndDraw()
    {
        if (_perf is null) return;
        _drawWatch.Stop();
        _lastDrawMs = _drawWatch.Elapsed.TotalMilliseconds;
    }

    /// <summary>현재 화면에 보이는 논리 뷰 높이(px). 고정 크기 창 도입 후에도 기존 모드와 동일한 분모로 전환을 센다.</summary>
    private int LogicalVisibleHeightPx() => _state switch
    {
        DockState.Docked => _dockedHeightPx > 0 ? _dockedHeightPx : _winSize.Y,
        DockState.Expanded => _expandedHeightPx > 0 ? _expandedHeightPx : _winSize.Y,
        _ => _winSize.Y,
    };

    /// <summary>ApplyState 끝에서 부른다. oldOsSize는 직전 OS 창 크기다.</summary>
    private void PerfNoteApply(Vector2I oldOsSize, double applyMs)
    {
        if (_perf is null) return;
        string label = PerfStateLabel();
        int newLogicalH = LogicalVisibleHeightPx();
        if (label == _perfLastLabel && oldOsSize == _osWinSize && newLogicalH == _perfLastLogicalHeight)
            return; // 레이아웃만 다시 잡은 호출은 전환으로 세지 않는다

        bool isInitial = string.IsNullOrEmpty(_perfLastLabel);
        bool logicalChanged = !isInitial && newLogicalH != _perfLastLogicalHeight;
        string direction = !logicalChanged ? "same" : (newLogicalH > _perfLastLogicalHeight ? "grow" : "shrink");
        Vector2I reportedOldSize = isInitial ? _osWinSize : oldOsSize;
        int id = _perf.NoteTransition(_clock.Elapsed.TotalSeconds, _perfLastLabel, label, reportedOldSize, _osWinSize,
            logicalChanged, direction, ResizeModeName, applyMs,
            Sim.MotionState.ToString(), _exterior.LastSpeedPx);
        _perfLastLabel = label;
        _perfLastLogicalHeight = newLogicalH;
        if (_probeArmed && _probeTransitionMs < 0)
        {
            _probeTransitionMs = ScreenStripProbe.NowMs() - applyMs;
            _probeTransitionId = id;
        }
    }

    private void UpdateWindowCycle(double delta)
    {
        if (!_devWindowCycle) return;
        _windowCycleTimer += delta;

        if (_probe is not null && !_probeArmed && !_probe.IsRunning && _windowCycleTimer >= _devCycleSeconds - ProbeLeadSeconds)
            ArmProbe();

        if (_windowCycleTimer < _devCycleSeconds) return;
        _windowCycleTimer = 0;
        _windowCycleIndex = (_windowCycleIndex + 1) % 4;
        switch (_windowCycleIndex)
        {
            case 0: SwitchToNormalBar(); break;
            case 1: SwitchToExteriorView(expanded: true, hideHud: true); break;
            case 2: SwitchToInteriorView(); break;
            default: SwitchToExteriorView(expanded: true, hideHud: true); break;
        }
    }

    /// <summary>하단 공통 띠(일반 바 높이)의 오른쪽 1/4을 캡처한다. HUD·패널이 덮지 않는 풍경 구간이다.</summary>
    private void ArmProbe()
    {
        if (_probe is null || _state == DockState.Collapsed) return;
        if (!WindowGeometry.TryGetRect(NativeHandle(), out int x, out int y, out int w, out int h)) return;
        int stripH = Math.Min(h, Math.Max(8, _dockedHeightPx));
        int stripW = Math.Max(8, w / 4);
        int px = x + w - stripW;
        if (_probeFullWindow)
        {
            // 확장 창 전체(가장 큰 상태)를 본다: 새로 드러나거나 사라지는 윗부분의 섬광까지 잡는다.
            stripH = Math.Max(stripH, _expandedHeightPx);
            stripW = w;
            px = x;
        }
        if (_probe.Start(px, y + h - stripH, stripW, stripH, ProbeDurationMs, step: _probeFullWindow ? 8 : 4))
        {
            _probeArmed = true;
            _probeTransitionMs = -1;
        }
    }

    private void CollectProbeResult()
    {
        if (_probe is null || !_probeArmed || _probe.IsRunning) return;
        if (!_probe.TryTakeResult(out var frames)) return;
        _probeArmed = false;
        if (_probeTransitionMs < 0 || _perf is null) return;
        var report = FlickerAnalysis.Analyze(frames, _probeTransitionMs);
        _perf.RecordFlicker(_probeTransitionId, report, frames, _probeTransitionMs);
        if (_devDiag || report.FlashCount > 0)
            GD.Print($"flicker #{_probeTransitionId}: samples={report.SampleCount} flashes={report.FlashCount} longest={report.LongestFlashMs:0.0}ms settle={report.SettleMs:0.0}ms thr={report.Threshold:0.0}");
    }

    private void ShutdownDevPerf()
    {
        _probe?.Dispose();
        _probe = null;
        _perf?.Dispose();
        _perf = null;
    }
}
