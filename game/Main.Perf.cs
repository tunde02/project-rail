using System;
using System.Diagnostics;
using System.Linq;
using DesktopRail.Core;
using DesktopRail.Core.Dev;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

public partial class Main
{
    private const double ProbeLeadSeconds = 0.3;
    private const double ProbeDurationMs = 1100;

    private PerfRecorder? _perf;
    private bool _devWindowCycle;
    private bool _devFlickerProbe;
    private DevStartView _devStartView = DevStartView.Normal;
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
        _devStartView = DevStartViewParser.Parse(userArgs);
        _devAnimEnabled = !string.Equals(ReadDevOptionValue(userArgs, "--dev-anim"), "off", StringComparison.OrdinalIgnoreCase);
        if (string.Equals(ReadDevOptionValue(userArgs, "--dev-motion"), "stopped", StringComparison.OrdinalIgnoreCase))
        {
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
        GD.Print($"dev-perf: recording to {_perf.Prefix} (cycle={_devWindowCycle} probe={_devFlickerProbe} resize={ResizeModeName} anim={_devAnimEnabled} start_view={_devStartView})");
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

     private int LogicalVisibleHeightPx() => _state switch
    {
        DockState.Docked => _dockedHeightPx > 0 ? _dockedHeightPx : _winSize.Y,
        DockState.Expanded => _expandedHeightPx > 0 ? _expandedHeightPx : _winSize.Y,
        _ => _winSize.Y,
    };

     private void PerfNoteApply(Vector2I oldOsSize, double applyMs)
    {
        if (_perf is null) return;
        string label = PerfStateLabel();
        int newLogicalH = LogicalVisibleHeightPx();
        if (label == _perfLastLabel && oldOsSize == _osWinSize && newLogicalH == _perfLastLogicalHeight)
            return;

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

     private void ArmProbe()
    {
        if (_probe is null || _state == DockState.Collapsed) return;
        if (!WindowGeometry.TryGetRect(NativeHandle(), out int x, out int y, out int w, out int h)) return;
        int stripH = Math.Min(h, Math.Max(8, _dockedHeightPx));
        int stripW = Math.Max(8, w / 4);
        int px = x + w - stripW;
        if (_probeFullWindow)
        {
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
