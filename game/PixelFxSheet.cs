using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text.Json;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

public sealed class PixelFxSheet
{
    private const ulong IdleReleaseMs = 8000;
    private static readonly Dictionary<string, PixelFxSheet?> Cache = new(StringComparer.Ordinal);

    private readonly Texture2D _texture;
    private readonly bool _ownsTexture;
    private ulong _lastUsedMs;

    public FxSheetMetrics Metrics { get; }

    private PixelFxSheet(Texture2D texture, bool ownsTexture, FxSheetMetrics metrics)
    {
        _texture = texture;
        _ownsTexture = ownsTexture;
        Metrics = metrics;
    }

     public static PixelFxSheet? Get(string name)
    {
        if (!Cache.TryGetValue(name, out var sheet))
        {
            sheet = Load(name);
            Cache[name] = sheet;
        }
        if (sheet is not null)
            sheet._lastUsedMs = Time.GetTicksMsec();
        return sheet;
    }

     public static FxSheetMetrics? GetMetrics(string name) => Get(name)?.Metrics;

     public static void Sweep()
    {
        if (Cache.Count == 0) return;
        ulong now = Time.GetTicksMsec();
        List<string>? drop = null;
        foreach (var (name, sheet) in Cache)
        {
            if (sheet is null || now - sheet._lastUsedMs < IdleReleaseMs) continue;
            (drop ??= new List<string>()).Add(name);
        }
        if (drop is null) return;
        foreach (string name in drop)
        {
            Cache[name]?.Release();
            Cache.Remove(name);
        }
    }

     public static void ReleaseAll()
    {
        foreach (var sheet in Cache.Values)
            sheet?.Release();
        Cache.Clear();
    }

         public static void Prewarm(ImmutableArray<string> names)
    {
        foreach (string name in names)
        {
            if (Cache.TryGetValue(name, out var cached))
            {
                if (cached is not null) cached._lastUsedMs = Time.GetTicksMsec();
                continue;
            }
            Get(name);
            return;
        }
    }

     private void Release()
    {
        if (_ownsTexture)
            _texture.Dispose();
    }

    private static PixelFxSheet? Load(string name)
    {
        string png = $"res://assets/fx/{name}.png";
        string json = $"res://assets/fx/{name}.json";
        bool rawPng = FileAccess.FileExists(png);
        if ((!rawPng && !ResourceLoader.Exists(png)) || !FileAccess.FileExists(json))
        {
            GD.PushWarning($"pixelfx sheet missing: {name}");
            return null;
        }

        try
        {
                     using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(json));
            var meta = doc.RootElement.GetProperty("meta").GetProperty("pixelfx");
            var size = meta.GetProperty("frameSize");
            var pivot = meta.GetProperty("pivot");
            var metrics = new FxSheetMetrics(
                frameW: size[0].GetInt32(),
                frameH: size[1].GetInt32(),
                columns: meta.GetProperty("columns").GetInt32(),
                frames: meta.GetProperty("frames").GetInt32(),
                fps: meta.GetProperty("fps").GetSingle(),
                loop: meta.GetProperty("loop").GetBoolean(),
                pivotX: pivot[0].GetSingle(),
                pivotY: pivot[1].GetSingle());

            Texture2D? tex;
            if (rawPng)
            {
                using var img = new Image();
                if (img.LoadPngFromBuffer(FileAccess.GetFileAsBytes(png)) != Error.Ok)
                    return null;
                tex = ImageTexture.CreateFromImage(img);
            }
            else
            {
                tex = ResourceLoader.Load<Texture2D>(png);
            }
            if (tex is null) return null;
            return new PixelFxSheet(tex, rawPng, metrics);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"pixelfx sheet broken: {name} ({ex.Message})");
            return null;
        }
    }

     public int FrameAt(double seconds) => Metrics.FrameAt(seconds);

    private Rect2 SourceRect(int frame)
    {
        var m = Metrics;
        return new Rect2((frame % m.Columns) * m.FrameW, (frame / m.Columns) * m.FrameH, m.FrameW, m.FrameH);
    }

              public void Draw(CanvasItem canvas, int frame, Vector2 pivotPos, float px, Color modulate, bool flipX = false)
    {
        if (frame < 0 || modulate.A <= 0.004f) return;
        var m = Metrics;
        float x = Mathf.Floor(pivotPos.X);
        float y = Mathf.Floor(pivotPos.Y) - m.PivotY * px;
        float w = m.FrameW * px;
        var dest = flipX
            ? new Rect2(x - (m.FrameW - m.PivotX) * px, y, -w, m.FrameH * px)
            : new Rect2(x - m.PivotX * px, y, w, m.FrameH * px);
        canvas.DrawTextureRectRegion(_texture, dest, SourceRect(frame), modulate);
    }

        public void DrawTiled(CanvasItem canvas, int frame, float anchorX, float left, float right, float top, float bottom, float px, Color modulate)
    {
        if (frame < 0 || modulate.A <= 0.004f) return;
        var m = Metrics;
        float tw = m.FrameW * px;
        float th = m.FrameH * px;
        var src = SourceRect(frame);
        float startX = anchorX + MathF.Floor((left - anchorX) / tw) * tw;
        for (float ty = bottom - th; ty + th > top; ty -= th)
            for (float tx = startX; tx < right; tx += tw)
                canvas.DrawTextureRectRegion(_texture, new Rect2(Mathf.Floor(tx), Mathf.Floor(ty), tw, th), src, modulate);
    }
}
