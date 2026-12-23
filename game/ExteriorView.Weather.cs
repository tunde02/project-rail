using System;
using System.Collections.Generic;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

public sealed partial class ExteriorView
{
    private static readonly Func<string, FxSheetMetrics?> FxMetricsLookup = PixelFxSheet.GetMetrics;

    private readonly List<FxTiledDraw> _fxTiledScratch = new(4);
    private readonly List<FxSpriteDraw> _fxSpritesScratch = new(512);
    private int _weatherSpriteEnd;
    private FxLayer _weatherLayer = FxLayer.Foreground;
    private FxLayer _sightingLayer = FxLayer.Foreground;
    private float _fxPx = 2f;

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

     private Action<CanvasItem>? _afterFarRidge;
    private (Rect2 Viewport, float CameraShiftX, float RailY, TrainSimulation? Sim, float Scale) _ridgeCtx;

    private void DrawAfterFarRidge(CanvasItem c)
    {
        DrawSkyRareFx(c, FxLayer.SkyBackdrop);
        var (viewport, cameraShiftX, railY, sim, scale) = _ridgeCtx;
        if (sim is not null)
            DrawStationSilhouette(c, viewport, cameraShiftX, railY, sim, scale);
    }

     private void DrawSkyRareFx(CanvasItem canvas, FxLayer layer)
    {
        if (_weatherLayer == layer)
            DrawWeatherFx(canvas);
        if (_sightingLayer == layer)
            DrawFxSprites(canvas, _weatherSpriteEnd, _fxSpritesScratch.Count);
    }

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
