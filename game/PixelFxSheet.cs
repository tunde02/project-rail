using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text.Json;
using DesktopRail.Core.Companion;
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
/// - 메타(FxSheetMetrics)와 프레임 계산은 Core(RareFxTypes.cs)에 있고, 배치는 Core의 WeatherFxLayout·SightingFxLayout이 정한다.
/// </summary>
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

    /// <summary>Core 배치 함수에 넘기는 메타 조회(필요하면 시트를 올린다). 없거나 깨진 시트는 null.</summary>
    public static FxSheetMetrics? GetMetrics(string name) => Get(name)?.Metrics;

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

    /// <summary>경과 시간(초)의 프레임. 반복이면 감고, 한 번이면 끝난 뒤 -1(FxSheetMetrics.FrameAt).</summary>
    public int FrameAt(double seconds) => Metrics.FrameAt(seconds);

    private Rect2 SourceRect(int frame)
    {
        var m = Metrics;
        return new Rect2((frame % m.Columns) * m.FrameW, (frame / m.Columns) * m.FrameH, m.FrameW, m.FrameH);
    }

    /// <summary>
    /// 프레임 하나를 기준점(pivot)이 pivotPos에 오도록 px 배율로 그린다. flipX면 좌우 반전(기준점 기준).
    /// 반전은 캔버스 변환(DrawSetTransform)을 건드리지 않고 목적 사각형의 음수 너비로 한다. 호출부가 걸어 둔 변환을
    /// 덮어쓰거나 단위 변환으로 되돌려 버리지 않게 하기 위해서다.
    /// Godot 4.7.2 Compatibility 실측(2026-12-09, --dev-capture, express_loco 기준점 (16,55) 비대칭 시트):
    /// - Rect2(x - (W - pivotX)*px, y, -W*px, H*px): 위치는 그대로 왼쪽 끝이고 [x-(W-pivotX)px, x+pivotX*px]에 좌우 반전으로 그려진다.
    ///   예전 DrawSetTransform(x, scale(-1, 1)) 방식과 픽셀 차이 0.
    /// - 위치를 x + pivotX*px로 두면(음수 너비 사각형을 정규화한다고 가정) W만큼 오른쪽으로 밀린다. 정규화하지 않는다.
    /// - src 너비를 음수로 줘도 같은 결과(차이 0)였다. 여기서는 목적 사각형 쪽을 쓴다.
    /// </summary>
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

    /// <summary>
    /// 가로(와 세로)로 이어지는 타일 효과를 [left, right) x [top, bottom) 영역에 깐다.
    /// 타일 격자는 anchorX(세계 고정 X)와 bottom에 맞춰, 뷰가 바뀌어도 세계에 붙어 있다.
    /// </summary>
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
