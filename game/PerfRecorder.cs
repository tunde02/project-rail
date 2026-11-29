using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// --dev-perf 측정 기록기(docs/VIEW_RENDER_STUDY.md 11절).
/// user://perf/ 아래에 프레임별 CSV, 뷰 전환 CSV, 깜빡임 판정 CSV, 종료 요약 txt를 남긴다.
/// </summary>
public sealed class PerfRecorder : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly StreamWriter _frames;
    private readonly StreamWriter _transitions;
    private readonly StreamWriter _flicker;
    private readonly StreamWriter _probe;
    private readonly string _summaryPath;
    private readonly string _label;

    private readonly List<double> _frameMs = new();
    private readonly List<double> _processMs = new();
    private readonly List<double> _drawMs = new();
    private readonly List<double> _renderCpuMs = new();
    private readonly List<double> _renderGpuMs = new();
    private readonly List<double> _presentMs = new();
    private readonly List<double> _bgCmds = new();
    private readonly List<double> _drawCalls = new();
    private readonly List<double> _primitives = new();
    private readonly List<double> _postTransitionMs = new();
    private readonly List<double> _applyMs = new();
    private int _transitionCount;
    private int _resizeCount;
    private int _logicalResizeCount;
    private int _flickerTransitions;
    private readonly Dictionary<int, bool> _transitionMoving = new();
    private readonly int[] _probedBy = new int[2];   // [정지, 주행]
    private readonly int[] _flashBy = new int[2];
    private readonly int[] _resizeProbedBy = new int[2];
    private readonly Dictionary<int, bool> _transitionResized = new();
    private readonly Dictionary<int, bool> _transitionLogicalResized = new();
    private readonly Dictionary<int, string> _transitionDirection = new();
    private int _logicalGrowProbed;
    private int _logicalGrowFlash;
    private int _logicalShrinkProbed;
    private int _logicalShrinkFlash;
    private double _probeGapMaxMs;
    private int _probeGapOverFrameCount;
    private int _flashTotal;
    private int _transitionsWithFlash;
    private readonly long _startEpochMs;

    // 진행 중인 전환: 직후 3프레임 간격을 모아 한 줄로 쓴다.
    private string? _pendingRow;
    private readonly List<double> _pendingPost = new(3);

    public string Directory { get; }
    public string Prefix { get; }

    public PerfRecorder(string label, string? outputDirectory = null)
    {
        _label = label;
        _startEpochMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool customDir = !string.IsNullOrWhiteSpace(outputDirectory);
        Directory = customDir ? outputDirectory! : ProjectSettings.GlobalizePath("user://perf");
        System.IO.Directory.CreateDirectory(Directory);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv);
        Prefix = customDir
            ? Path.Combine(Directory, label)
            : Path.Combine(Directory, $"perf_{stamp}_{label}");
        _frames = new StreamWriter(Prefix + "_frames.csv");
        _transitions = new StreamWriter(Prefix + "_transitions.csv");
        _flicker = new StreamWriter(Prefix + "_flicker.csv");
        _probe = new StreamWriter(Prefix + "_probe.csv");
        _summaryPath = Prefix + "_summary.txt";
        _frames.WriteLine("t_s,frame_ms,process_ms,draw_cpu_ms,render_cpu_ms,render_gpu_ms,present_ms,bg_cmds,draw_calls,primitives,objects,state,view,win_w,win_h,since_transition");
        _transitions.WriteLine("id,t_s,from,to,motion,speed_px,old_w,old_h,new_w,new_h,size_changed,logical_changed,direction,resize_mode,apply_ms,post1_ms,post2_ms,post3_ms");
        _probe.WriteLine("transition_id,t_rel_ms,mean_luma,diff_prev,diff_pre_transition");
        _flicker.WriteLine("transition_id,samples,pre_samples,baseline_diff,threshold,flashes,longest_flash_ms,max_diff_after,settle_ms,sample_gap_mean_ms,sample_gap_max_ms");
    }

    public int FramesSinceTransition { get; private set; } = int.MaxValue;

    public void RecordFrame(double t, double frameMs, double processMs, double drawMs, double renderCpuMs, double renderGpuMs,
        double presentMs, int bgCmds, long drawCalls, long primitives, long objects, string state, string view, Vector2I win)
    {
        if (FramesSinceTransition != int.MaxValue) FramesSinceTransition++;
        _frames.WriteLine(string.Join(",",
            F(t), F(frameMs), F(processMs), F(drawMs), F(renderCpuMs), F(renderGpuMs), F(presentMs),
            bgCmds.ToString(Inv), drawCalls.ToString(Inv), primitives.ToString(Inv), objects.ToString(Inv),
            state, view, win.X.ToString(Inv), win.Y.ToString(Inv),
            FramesSinceTransition == int.MaxValue ? "" : FramesSinceTransition.ToString(Inv)));

        _frameMs.Add(frameMs);
        _processMs.Add(processMs);
        _drawMs.Add(drawMs);
        _renderCpuMs.Add(renderCpuMs);
        _renderGpuMs.Add(renderGpuMs);
        _presentMs.Add(presentMs);
        _bgCmds.Add(bgCmds);
        _drawCalls.Add(drawCalls);
        _primitives.Add(primitives);

        if (_pendingRow is not null)
        {
            _pendingPost.Add(frameMs);
            _postTransitionMs.Add(frameMs);
            if (_pendingPost.Count >= 3) FlushPending();
        }
    }

    /// <returns>전환 번호.</returns>
    public int NoteTransition(double t, string from, string to, Vector2I oldSize, Vector2I newSize,
        bool logicalBoundsChanged, string direction, string resizeMode, double applyMs,
        string motion, float speedPx)
    {
        if (_pendingRow is not null) FlushPending();
        _transitionCount++;
        bool sizeChanged = oldSize != newSize;
        if (sizeChanged) _resizeCount++;
        if (logicalBoundsChanged) _logicalResizeCount++;
        _applyMs.Add(applyMs);
        FramesSinceTransition = 0;
        _transitionMoving[_transitionCount] = speedPx > 0.5f;
        _transitionResized[_transitionCount] = sizeChanged;
        _transitionLogicalResized[_transitionCount] = logicalBoundsChanged;
        _transitionDirection[_transitionCount] = direction;
        _pendingRow = string.Join(",",
            _transitionCount.ToString(Inv), F(t), from, to, motion, F(speedPx),
            oldSize.X.ToString(Inv), oldSize.Y.ToString(Inv), newSize.X.ToString(Inv), newSize.Y.ToString(Inv),
            sizeChanged ? "1" : "0", logicalBoundsChanged ? "1" : "0", direction, resizeMode, F(applyMs));
        return _transitionCount;
    }

    public void RecordFlicker(int transitionId, FlickerAnalysis.Report r, IReadOnlyList<FlickerAnalysis.ProbeFrame> frames, double transitionMs)
    {
        // 원자료: 캡처 프레임마다 평균 휘도, 직전 프레임과의 차, 전환 직전 프레임과의 차
        byte[]? anchor = null;
        for (int i = 0; i < frames.Count && frames[i].TimeMs < transitionMs; i++) anchor = frames[i].Luma;
        for (int i = 0; i < frames.Count; i++)
        {
            var f = frames[i];
            double mean = 0;
            for (int k = 0; k < f.Luma.Length; k++) mean += f.Luma[k];
            mean /= Math.Max(1, f.Luma.Length);
            _probe.WriteLine(string.Join(",",
                transitionId.ToString(Inv), F(f.TimeMs - transitionMs), F(mean),
                i > 0 ? F(FlickerAnalysis.Diff(frames[i - 1].Luma, f.Luma)) : "",
                anchor is not null ? F(FlickerAnalysis.Diff(anchor, f.Luma)) : ""));
        }
        _probe.Flush();

        double gapSum = 0, gapMax = 0;
        int gapCount = 0;
        for (int i = 1; i < frames.Count; i++)
        {
            double gap = frames[i].TimeMs - frames[i - 1].TimeMs;
            gapSum += gap;
            if (gap > gapMax) gapMax = gap;
            gapCount++;
        }
        double gapMean = gapCount > 0 ? gapSum / gapCount : 0;
        if (gapMax > _probeGapMaxMs) _probeGapMaxMs = gapMax;
        if (gapMax > 16.7) _probeGapOverFrameCount++;

        _flickerTransitions++;
        int m = _transitionMoving.TryGetValue(transitionId, out bool mv) && mv ? 1 : 0;
        if (_transitionLogicalResized.TryGetValue(transitionId, out bool lrs) && lrs)
        {
            _resizeProbedBy[m]++;
            _probedBy[m]++;
            if (r.FlashCount > 0) _flashBy[m]++;

            string dir = _transitionDirection.TryGetValue(transitionId, out var d) ? d : "same";
            if (dir == "grow")
            {
                _logicalGrowProbed++;
                if (r.FlashCount > 0) _logicalGrowFlash++;
            }
            else if (dir == "shrink")
            {
                _logicalShrinkProbed++;
                if (r.FlashCount > 0) _logicalShrinkFlash++;
            }
        }
        _flashTotal += r.FlashCount;
        if (r.FlashCount > 0) _transitionsWithFlash++;
        _flicker.WriteLine(string.Join(",",
            transitionId.ToString(Inv), r.SampleCount.ToString(Inv), r.PreSampleCount.ToString(Inv),
            F(r.BaselineDiff), F(r.Threshold), r.FlashCount.ToString(Inv), F(r.LongestFlashMs), F(r.MaxDiffAfter), F(r.SettleMs),
            F(gapMean), F(gapMax)));
        _flicker.Flush();
    }

    private void FlushPending()
    {
        if (_pendingRow is null) return;
        var cells = new string[3];
        for (int i = 0; i < 3; i++) cells[i] = i < _pendingPost.Count ? F(_pendingPost[i]) : "";
        _transitions.WriteLine(_pendingRow + "," + string.Join(",", cells));
        _transitions.Flush();
        _pendingRow = null;
        _pendingPost.Clear();
    }

    public void Dispose()
    {
        FlushPending();
        _frames.Dispose();
        _transitions.Dispose();
        _flicker.Dispose();
        _probe.Dispose();
        long endEpochMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using var s = new StreamWriter(_summaryPath);
        s.WriteLine($"label={_label} frames={_frameMs.Count} transitions={_transitionCount} resizes={_resizeCount} logical_resizes={_logicalResizeCount} start_epoch_ms={_startEpochMs} end_epoch_ms={endEpochMs}");
        Line(s, "frame_ms", _frameMs);
        Line(s, "process_ms", _processMs);
        Line(s, "draw_cpu_ms", _drawMs);
        Line(s, "render_cpu_ms", _renderCpuMs);
        Line(s, "render_gpu_ms", _renderGpuMs);
        Line(s, "present_ms", _presentMs);
        Line(s, "bg_cmds", _bgCmds);
        Line(s, "draw_calls", _drawCalls);
        Line(s, "primitives", _primitives);
        Line(s, "apply_ms", _applyMs);
        Line(s, "post_transition_frame_ms", _postTransitionMs);
        s.WriteLine($"flicker: probed_transitions={_flickerTransitions} flashes={_flashTotal} transitions_with_flash={_transitionsWithFlash}");
        s.WriteLine($"flicker_resize_moving: probed={_resizeProbedBy[1]} with_flash={_flashBy[1]}");
        s.WriteLine($"flicker_resize_stopped: probed={_resizeProbedBy[0]} with_flash={_flashBy[0]}");
        s.WriteLine($"flicker_logical_grow: probed={_logicalGrowProbed} with_flash={_logicalGrowFlash}");
        s.WriteLine($"flicker_logical_shrink: probed={_logicalShrinkProbed} with_flash={_logicalShrinkFlash}");
        s.WriteLine($"flicker_probe_gap: max_ms={F(_probeGapMaxMs)} over_16_7ms_transitions={_probeGapOverFrameCount}");
    }

    private static void Line(StreamWriter s, string name, List<double> v) =>
        s.WriteLine($"{name}: mean={F(PerfStats.Mean(v))} p95={F(PerfStats.Percentile(v, 95))} max={F(PerfStats.Percentile(v, 100))}");

    private static string F(double v) => v.ToString("0.###", Inv);
}
