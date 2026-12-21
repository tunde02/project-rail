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
    private static Font? _uiFont;
    private static bool _uiFontLoaded;
    private static Theme? _uiTheme;

    private const string UiFontPath = "res://assets/fonts/Galmuri14.ttf";

    /// <summary>
    /// 상업용 무료 도트 한글 폰트(Galmuri14, 16px 네이티브 격자, OFL-1.1)를 사전 import 없이 로드한다.
    /// 미지원 특수 기호(▲▼◀▶✓ 등) 깨짐 방지를 위해 ThemeDB.FallbackFont를 폴백 체인에 연결한다.
    /// </summary>
    public static Font LoadUiFont()
    {
        if (_uiFontLoaded)
            return _uiFont ?? ThemeDB.FallbackFont;

        _uiFontLoaded = true;
        if (FileAccess.FileExists(UiFontPath))
        {
            byte[] bytes = FileAccess.GetFileAsBytes(UiFontPath);
            if (bytes.Length > 0)
            {
                var ff = new FontFile
                {
                    Data = bytes,
                    Antialiasing = TextServer.FontAntialiasing.None,
                    Hinting = TextServer.Hinting.None,
                    SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
                    MultichannelSignedDistanceField = false,
                };
                ff.Fallbacks = new Godot.Collections.Array<Font> { ThemeDB.FallbackFont };
                _uiFont = ff;
                return _uiFont;
            }
        }
        else if (ResourceLoader.Exists(UiFontPath))
        {
            _uiFont = ResourceLoader.Load<Font>(UiFontPath);
            if (_uiFont is not null)
                return _uiFont;
        }

        return ThemeDB.FallbackFont;
    }

    /// <summary>전체 Control UI 및 팝업 메뉴 공용 도트 폰트 테마를 반환한다.</summary>
    public static Theme LoadUiTheme()
    {
        if (_uiTheme is not null)
            return _uiTheme;

        _uiTheme = new Theme
        {
            DefaultFont = LoadUiFont(),
            DefaultFontSize = UiStyle.PixelFontNativePx,
        };
        return _uiTheme;
    }

    public static Texture2D? LoadIcon(string name) => LoadPath($"res://assets/art/icons/{name}.png");

    /// <summary>
    /// 명시적 portraitKey → 화자·표정 규칙(`girl_{mood}`, `scientist`) → 레거시 이름 폴백 순으로 초상화 PNG를 로드한다.
    /// 매칭되지 않으면 null을 반환해 호출부가 폴백 표시할 수 있게 한다.
    /// </summary>
    public static Texture2D? LoadPortrait(string? speaker, string? mood = null, string? speakerName = null, string? portraitKey = null)
    {
        if (!string.IsNullOrWhiteSpace(portraitKey))
        {
            var direct = LoadPath($"res://assets/art/portraits/{portraitKey.Trim()}.png");
            if (direct is not null)
                return direct;
        }

        string sp = (speaker ?? string.Empty).Trim().ToLowerInvariant();
        if (sp == "girl" && !string.IsNullOrWhiteSpace(mood))
        {
            string moodKey = $"girl_{mood.Trim().ToLowerInvariant()}";
            var moodTex = LoadPath($"res://assets/art/portraits/{moodKey}.png");
            if (moodTex is not null)
                return moodTex;
        }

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

    /// <summary>객실 클릭 시 열리는 별개의 확대 내부 UI 전용 16:9 풀컷 아트(v2)를 로드한다.</summary>
    public static Texture2D? LoadInteriorDetail(ZoneType zone)
    {
        string name = zone switch
        {
            ZoneType.Engine => "interior_engine_v2",
            ZoneType.Fuel => "interior_fuel_v2",
            ZoneType.Inn => "interior_inn_v2",
            ZoneType.Workshop => "interior_workshop_v2",
            _ => "interior_inn_v2",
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
        if (name.Contains("브람", StringComparison.Ordinal) || sp.Contains("bram", StringComparison.Ordinal))
            return "bram";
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
        _uiTheme?.Dispose();
        _uiTheme = null;
        _uiFont?.Dispose();
        _uiFont = null;
        _uiFontLoaded = false;
    }
}
