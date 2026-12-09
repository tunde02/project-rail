using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// pixelfx(tools/pixelfx/fx.mjs sheets)가 구운 투명 스프라이트 시트(game/assets/fx/*.png + *.json) 한 장.
/// - JSON은 meta.pixelfx(fps, loop, frames, frameSize, pivot, columns)만 읽는다.
/// - 희귀 날씨·풍경이 켜진 동안만 텍스처를 올린다. 마지막 사용 뒤 IdleReleaseMs가 지나면 Sweep()이 내린다
///   (불꽃 시트 한 장이 VRAM 약 13MB라 상시 보관하지 않는다).
/// - 없거나 깨진 시트는 null로 캐시에 남겨 매 프레임 다시 읽지 않는다(Sweep도 지우지 않는다).
/// - 내보낸 빌드에서는 PNG가 임포트된 리소스로만 들어가므로 ResourceLoader로 대신 읽는다(ArtAssets와 같은 방식).
///   JSON은 리소스가 아니라 export_presets.cfg의 include_filter(assets/fx/*.json)로 넣는다.
/// - 그리기는 도트 1칸 = px 화면 픽셀의 정수 배율이고, 위치는 효과의 기준점(pivot)을 화면 좌표에 맞춘다.
/// </summary>
public sealed class PixelFxSheet
{
    private const ulong IdleReleaseMs = 8000;
    private static readonly Dictionary<string, PixelFxSheet?> Cache = new(StringComparer.Ordinal);

    private readonly Texture2D _texture;
    private readonly bool _ownsTexture;
    private ulong _lastUsedMs;

    public int FrameW { get; }
    public int FrameH { get; }
    public int Columns { get; }
    public int Frames { get; }
    public float Fps { get; }
    public bool Loop { get; }
    public Vector2 Pivot { get; }
    public float Duration => Frames / Fps;

    private PixelFxSheet(Texture2D texture, bool ownsTexture, int frameW, int frameH, int columns, int frames, float fps, bool loop, Vector2 pivot)
    {
        _texture = texture;
        _ownsTexture = ownsTexture;
        FrameW = frameW;
        FrameH = frameH;
        Columns = Math.Max(1, columns);
        Frames = Math.Max(1, frames);
        Fps = fps > 0f ? fps : 15f;
        Loop = loop;
        Pivot = pivot;
    }

    /// <summary>game/assets/fx/{name}.png·.json을 읽는다. 없거나 깨졌으면 null(호출부는 그 효과를 건너뛴다).</summary>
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

    /// <summary>한동안 그리지 않은 시트를 내린다. 매 프레임 불러도 된다.</summary>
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

    /// <summary>앱 종료 때 모든 시트를 내린다.</summary>
    public static void ReleaseAll()
    {
        foreach (var sheet in Cache.Values)
            sheet?.Release();
        Cache.Clear();
    }

    /// <summary>
    /// 효과가 쓸 시트를 미리 올린다. 매 프레임 불러도 되고, 아직 없는 시트를 한 번에 한 장만 읽는다.
    /// 첫 사용 프레임(예: 불꽃이 터지는 순간)의 디코드 끊김(한 장 약 25ms)을 없애되,
    /// 여러 장을 한 프레임에 몰아 읽어 끊김이 커지지(4장 약 120ms, 2026-12-09 측정) 않게 한다.
    /// </summary>
    public static void Prewarm(ReadOnlySpan<string> names)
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

    // ImageTexture는 우리가 만든 것이라 바로 해제하고, 임포트 리소스는 ResourceLoader 캐시가 소유하므로 참조만 놓는다.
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
            // 메타를 모두 읽은 뒤에 텍스처를 만든다(키가 빠진 JSON에서 텍스처만 새는 일이 없게).
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(json));
            var meta = doc.RootElement.GetProperty("meta").GetProperty("pixelfx");
            var size = meta.GetProperty("frameSize");
            var pivot = meta.GetProperty("pivot");
            int frameW = size[0].GetInt32(), frameH = size[1].GetInt32();
            int columns = meta.GetProperty("columns").GetInt32();
            int frames = meta.GetProperty("frames").GetInt32();
            float fps = meta.GetProperty("fps").GetSingle();
            bool loop = meta.GetProperty("loop").GetBoolean();
            var pivotV = new Vector2(pivot[0].GetSingle(), pivot[1].GetSingle());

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
            return new PixelFxSheet(tex, rawPng, frameW, frameH, columns, frames, fps, loop, pivotV);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"pixelfx sheet broken: {name} ({ex.Message})");
            return null;
        }
    }

    /// <summary>경과 시간(초)의 프레임. 반복이면 감고, 한 번이면 끝난 뒤 -1.</summary>
    public int FrameAt(float seconds)
    {
        int f = (int)MathF.Floor(seconds * Fps);
        if (Loop)
            return ((f % Frames) + Frames) % Frames;
        return f < 0 || f >= Frames ? -1 : f;
    }

    /// <summary>프레임 하나를 기준점(pivot)이 pivotPos에 오도록 px 배율로 그린다. flipX면 좌우 반전(기준점 기준).</summary>
    public void Draw(CanvasItem canvas, int frame, Vector2 pivotPos, float px, Color modulate, bool flipX = false)
    {
        if (frame < 0 || modulate.A <= 0.004f) return;
        var src = new Rect2((frame % Columns) * FrameW, (frame / Columns) * FrameH, FrameW, FrameH);
        float x = Mathf.Floor(pivotPos.X);
        float y = Mathf.Floor(pivotPos.Y) - Pivot.Y * px;
        if (!flipX)
        {
            canvas.DrawTextureRectRegion(_texture, new Rect2(x - Pivot.X * px, y, FrameW * px, FrameH * px), src, modulate);
            return;
        }
        canvas.DrawSetTransform(new Vector2(x, 0f), 0f, new Vector2(-1f, 1f));
        canvas.DrawTextureRectRegion(_texture, new Rect2(-Pivot.X * px, y, FrameW * px, FrameH * px), src, modulate);
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>
    /// 가로(와 세로)로 이어지는 타일 효과를 [left, right) x [top, bottom) 영역에 깐다.
    /// 타일 격자는 anchorX(세계 고정 X)와 bottom에 맞춰, 뷰가 바뀌어도 세계에 붙어 있다.
    /// </summary>
    public void DrawTiled(CanvasItem canvas, int frame, float anchorX, float left, float right, float top, float bottom, float px, Color modulate)
    {
        if (frame < 0 || modulate.A <= 0.004f) return;
        float tw = FrameW * px;
        float th = FrameH * px;
        var src = new Rect2((frame % Columns) * FrameW, (frame / Columns) * FrameH, FrameW, FrameH);
        float startX = anchorX + MathF.Floor((left - anchorX) / tw) * tw;
        for (float ty = bottom - th; ty + th > top; ty -= th)
            for (float tx = startX; tx < right; tx += tw)
                canvas.DrawTextureRectRegion(_texture, new Rect2(Mathf.Floor(tx), Mathf.Floor(ty), tw, th), src, modulate);
    }
}
