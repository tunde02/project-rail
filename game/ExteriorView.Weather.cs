using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 희귀 날씨·풍경 그리기 어댑터. 어디에·언제 놓을지는 Core의 WeatherFxLayout·SightingFxLayout(순수 함수)이 정하고,
/// 여기서는 그 목록을 pixelfx 시트(PixelFxSheet)로 정해진 층에 그리기만 한다.
/// - 재사용 버퍼 두 개를 매 프레임 Clear()해서 채우므로 프레임마다 할당하지 않는다.
///   스프라이트 버퍼는 앞쪽 [0, _weatherSpriteEnd)가 날씨, 그 뒤가 풍경이다.
/// - 층: SkyBackdrop은 SkyLayerRenderer의 afterFarRidge 시점(도시 실루엣 뒤), SkyFront는 하늘 바로 뒤,
///   Foreground는 날씨면 열차·파티클 위(9번), 풍경이면 테두리선 뒤·정류장 앞(3.6번)이다(ExteriorView.Draw).
/// </summary>
public sealed partial class ExteriorView
{
    private static readonly Func<string, FxSheetMetrics?> FxMetricsLookup = PixelFxSheet.GetMetrics;

    private readonly List<FxTiledDraw> _fxTiledScratch = new(4);
    private readonly List<FxSpriteDraw> _fxSpritesScratch = new(512);
    private int _weatherSpriteEnd;
    private FxLayer _weatherLayer = FxLayer.Foreground;
    private FxLayer _sightingLayer = FxLayer.Foreground;
    private float _fxPx = 2f;

    /// <summary>이번 프레임의 날씨·풍경 그리기 목록과 클릭 영역을 만든다(Draw 시작 때 한 번).</summary>
    private void CollectRareFx(in FxViewport vp, WeatherKind weather, float weatherIntensity, PostcardDefinition? sighting, double progress)
    {
        _fxPx = vp.Px;
        _fxTiledScratch.Clear();
        _fxSpritesScratch.Clear();
        WeatherFxLayout.Collect(weather, weatherIntensity, _animTime, vp, FxMetricsLookup,
            _fxTiledScratch, _fxSpritesScratch, out _weatherLayer);
        _weatherSpriteEnd = _fxSpritesScratch.Count;
        CollectSightingFx(vp, sighting, progress);
    }

    // SkyLayerRenderer afterFarRidge 콜백(도시 실루엣 뒤 하늘 효과 → 원경 역 실루엣): 매 프레임 람다(클로저) 할당 없이 한 번 만든 대리자와 이번 Draw의 값을 쓴다.
    private Action<CanvasItem>? _afterFarRidge;
    private (Rect2 Viewport, float CameraShiftX, float RailY, TrainSimulation? Sim, float Scale) _ridgeCtx;

    private void DrawAfterFarRidge(CanvasItem c)
    {
        DrawSkyRareFx(c, FxLayer.SkyBackdrop);
        var (viewport, cameraShiftX, railY, sim, scale) = _ridgeCtx;
        if (sim is not null)
            DrawStationSilhouette(c, viewport, cameraShiftX, railY, sim, scale);
    }

    /// <summary>하늘 층(SkyBackdrop/SkyFront) 효과를 그린다. 유성을 먼저, 불꽃을 그 위에.</summary>
    private void DrawSkyRareFx(CanvasItem canvas, FxLayer layer)
    {
        if (_weatherLayer == layer)
            DrawWeatherFx(canvas);
        if (_sightingLayer == layer)
            DrawFxSprites(canvas, _weatherSpriteEnd, _fxSpritesScratch.Count);
    }

    /// <summary>전경 날씨(가랑비·반딧불이).</summary>
    private void DrawForegroundWeather(CanvasItem canvas)
    {
        if (_weatherLayer == FxLayer.Foreground)
            DrawWeatherFx(canvas);
    }

    private void DrawWeatherFx(CanvasItem canvas)
    {
        foreach (var d in _fxTiledScratch)
        {
            PixelFxSheet.Get(d.SheetId)?.DrawTiled(canvas, d.Frame, d.AnchorX, d.Left, d.Right, d.Top, d.Bottom, _fxPx,
                new Color(1f, 1f, 1f, d.Alpha));
        }
        DrawFxSprites(canvas, 0, _weatherSpriteEnd);
    }

    private void DrawFxSprites(CanvasItem canvas, int start, int end)
    {
        // 같은 시트가 이어지는 경우가 대부분이라 바로 앞 시트를 다시 쓴다.
        string? sheetId = null;
        PixelFxSheet? sheet = null;
        for (int i = start; i < end; i++)
        {
            var d = _fxSpritesScratch[i];
            if (!string.Equals(d.SheetId, sheetId, StringComparison.Ordinal))
            {
                sheetId = d.SheetId;
                sheet = PixelFxSheet.Get(sheetId);
            }
            if (sheet is null) continue;
            var color = d.UseNearTint ? NearModulate(d.Alpha) : new Color(1f, 1f, 1f, d.Alpha);
            sheet.Draw(canvas, d.Frame, new Vector2(d.PivotX, d.PivotY), _fxPx, color, d.FlipX);
        }
    }
}
