using System.Collections.Generic;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 도트 PNG 에셋 로더·캐시.
/// Godot 에디터의 사전 --import 없이 클린 체크아웃 직후 run.cmd나 스모크 러너를 실행해도
/// res://assets/art/icons/*.png를 에러 없이 즉시 Texture2D로 로드한다(Export PCK와 로컬 모두 호환).
/// </summary>
public static class ArtAssets
{
    private static readonly Dictionary<string, Texture2D?> IconCache = new();

    public static Texture2D? LoadIcon(string name)
    {
        if (IconCache.TryGetValue(name, out var cached))
            return cached;

        string resPath = $"res://assets/art/icons/{name}.png";
        Texture2D? tex = null;

        if (FileAccess.FileExists(resPath))
        {
            byte[] bytes = FileAccess.GetFileAsBytes(resPath);
            if (bytes.Length > 0)
            {
                using var img = new Image();
                if (img.LoadPngFromBuffer(bytes) == Error.Ok)
                    tex = ImageTexture.CreateFromImage(img);
            }
        }
        else if (ResourceLoader.Exists(resPath))
        {
            tex = ResourceLoader.Load<Texture2D>(resPath);
        }

        IconCache[name] = tex;
        return tex;
    }

    public static void ClearCache()
    {
        foreach (var tex in IconCache.Values)
            tex?.Dispose();
        IconCache.Clear();
    }
}
