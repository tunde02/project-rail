using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 희귀 풍경 4종(COMPANION_CONTENT_TECH.md 2.5절) 어댑터. 편대 배치·이동 경로·불꽃 일정표와 클릭 영역은
/// Core의 SightingFxLayout이 진행률 하나(elapsed = progress * DurationSeconds)로 계산하고,
/// 그리기는 ExteriorView.Weather.cs의 공용 스프라이트 그리기가 한다.
/// - 불꽃놀이는 하늘 층(일반·중간 뷰는 실루엣 앞, 확대 뷰는 뒤), 나머지는 실루엣 앞 전경 층이다.
/// </summary>
public sealed partial class ExteriorView
{
    public Rect2 RareSightingBounds { get; private set; }

    private Color NearModulate(float a = 1f) => new(_nearTint.R, _nearTint.G, _nearTint.B, a);

    private void CollectSightingFx(in FxViewport vp, PostcardDefinition? sighting, double progress)
    {
        SightingFxLayout.Collect(sighting, progress, vp, FxMetricsLookup, _fxSpritesScratch,
            out var bounds, out _sightingLayer, out var prewarm);
        // 셸 시트를 첫 발이 아니라 풍경 시작 직후 프레임마다 한 장씩 올려, 불꽃이 터지는 순간에 PNG 디코드 끊김이 없게 한다.
        if (!prewarm.IsDefaultOrEmpty)
            PixelFxSheet.Prewarm(prewarm);
        // 그림이 없는 엽서 ID·시트 누락이면 Empty(=Rect2())라 이전 풍경의 클릭 영역이 남지 않는다.
        RareSightingBounds = new Rect2(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    /// <summary>도시 실루엣 앞 희귀 풍경(비행선·철새·급행열차).</summary>
    private void DrawForegroundSighting(CanvasItem canvas)
    {
        if (_sightingLayer == FxLayer.Foreground)
            DrawFxSprites(canvas, _weatherSpriteEnd, _fxSpritesScratch.Count);
    }
}
