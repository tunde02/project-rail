using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

public sealed partial class ExteriorView
{
    public Rect2 RareSightingBounds { get; private set; }

    private Color NearModulate(float a = 1f) => new(_nearTint.R, _nearTint.G, _nearTint.B, a);

    private void CollectSightingFx(in FxViewport vp, PostcardDefinition? sighting, double progress)
    {
        SightingFxLayout.Collect(sighting, progress, vp, FxMetricsLookup, _fxSpritesScratch,
            out var bounds, out _sightingLayer, out var prewarm);
             if (!prewarm.IsDefaultOrEmpty)
            PixelFxSheet.Prewarm(prewarm);
             RareSightingBounds = new Rect2(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

     private void DrawForegroundSighting(CanvasItem canvas)
    {
        if (_sightingLayer == FxLayer.Foreground)
            DrawFxSprites(canvas, _weatherSpriteEnd, _fxSpritesScratch.Count);
    }
}
