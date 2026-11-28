using System;
using System.Collections.Generic;
using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 도트 PNG 에셋 로더·캐시.
/// Godot 에디터의 사전 --import 없이 클린 체크아웃 직후 run.cmd나 스모크 러너를 실행해도
/// res://assets/art/{icons,portraits,train}/*.png를 에러 없이 즉시 Texture2D로 로드한다(Export PCK와 로컬 모두 호환).
/// </summary>
public static class ArtAssets
{
    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.Ordinal);

    public static Texture2D? LoadIcon(string name) => LoadPath($"res://assets/art/icons/{name}.png");

    /// <summary>
    /// 화자 ID·표정·화자명으로 0구간 초상화 PNG를 로드한다.
    /// 매칭되지 않으면 null을 반환해 호출부가 폴백 표시할 수 있게 한다.
    /// </summary>
    public static Texture2D? LoadPortrait(string? speaker, string? mood = null, string? speakerName = null)
    {
        string? key = ResolvePortraitKey(speaker, mood, speakerName);
        return key is null ? null : LoadPath($"res://assets/art/portraits/{key}.png");
    }

    public static Texture2D? LoadTrainCar(ZoneType zone)
    {
        string name = zone switch
        {
            ZoneType.Engine => "car_engine",
            ZoneType.Fuel => "car_fuel",
            ZoneType.Inn => "car_inn",
            ZoneType.Workshop => "car_workshop",
            _ => "car_inn",
        };
        return LoadPath($"res://assets/art/train/{name}.png");
    }

    public static Texture2D? LoadInteriorCar(ZoneType zone)
    {
        string name = zone switch
        {
            ZoneType.Engine => "interior_engine",
            ZoneType.Fuel => "interior_fuel",
            ZoneType.Inn => "interior_inn",
            ZoneType.Workshop => "interior_workshop",
            _ => "interior_inn",
        };
        return LoadPath($"res://assets/art/interior/{name}.png");
    }

    public static Texture2D? LoadWorldSprite(string name) => LoadPath($"res://assets/art/world/{name}.png");

    private static string? ResolvePortraitKey(string? speaker, string? mood, string? speakerName)
    {
        string sp = (speaker ?? string.Empty).Trim().ToLowerInvariant();
        if (sp == "narrator" || string.IsNullOrEmpty(sp))
            return null;

        if (sp == "scientist")
            return "scientist";

        if (sp == "girl")
        {
            bool happy = string.Equals(mood, "smile", StringComparison.OrdinalIgnoreCase)
                || string.Equals(mood, "joy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(mood, "warm", StringComparison.OrdinalIgnoreCase);
            return happy ? "girl_smile" : "girl_neutral";
        }

        string name = (speakerName ?? string.Empty).Trim();
        if (name.Contains("루카", StringComparison.Ordinal) || sp.Contains("luka", StringComparison.Ordinal))
            return "luka";
        if (name.Contains("클라라", StringComparison.Ordinal) || sp.Contains("clara", StringComparison.Ordinal))
            return "clara";
        if (name.Contains("마르타", StringComparison.Ordinal) || sp.Contains("marta", StringComparison.Ordinal))
            return "marta";

        return null;
    }

    private static Texture2D? LoadPath(string resPath)
    {
        if (Cache.TryGetValue(resPath, out var cached))
            return cached;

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

        Cache[resPath] = tex;
        return tex;
    }

    public static void ClearCache()
    {
        foreach (var tex in Cache.Values)
            tex?.Dispose();
        Cache.Clear();
    }
}
