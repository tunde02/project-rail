using System;
using System.Collections.Generic;

namespace DesktopRail.Core;

/// <summary>
/// 최소화 뷰(접힘 미니 탭) 위치 계산(docs/VIEW_RENDER_STUDY.md 18절). 순수 좌표 계산이라 화면 구성과 무관하게 테스트한다.
/// 좌표는 Godot 화면 좌표(모든 모니터를 합친 공간)이고, 사각형은 각 모니터의 사용 영역(작업 표시줄 제외)이다.
/// </summary>
public static class MiniTabPlacement
{
    public readonly record struct IntRect(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;
        public int Bottom => Y + Height;

        public long OverlapArea(IntRect o)
        {
            long w = Math.Min(Right, o.Right) - Math.Max(X, o.X);
            long h = Math.Min(Bottom, o.Bottom) - Math.Max(Y, o.Y);
            return w > 0 && h > 0 ? w * h : 0;
        }
    }

    /// <summary>드래그로 볼 최소 이동 거리(dp). 이보다 덜 움직이고 떼면 클릭(일반 뷰로 펼치기).</summary>
    public const double DragThresholdDp = 4.0;

    /// <summary>기본 위치: 기본 모니터 사용 영역의 오른쪽 아래 모서리(직사각형).</summary>
    public static IntRect DefaultRect(IntRect primaryUsable, int width, int height)
    {
        int w = Math.Max(1, width);
        int h = Math.Max(1, height);
        return new(primaryUsable.Right - w, primaryUsable.Bottom - h, w, h);
    }

    /// <summary>기본 위치(정사각형 호환 오버로드).</summary>
    public static IntRect DefaultRect(IntRect primaryUsable, int size) =>
        DefaultRect(primaryUsable, size, size);

    /// <summary>
    /// 저장된 위치를 실제로 쓸 직사각형 위치로 바꾼다. 위치가 없으면 기본 위치.
    /// monitorSelectWidth/Height를 지정하면(예: 64×64 저장 좌표를 208×64로 확장할 때)
    /// 모니터 선택은 기준 사각형으로 수행하고 클램핑만 새 (width, height)로 적용해 인접 모니터 튐을 막는다(V1_V2_TECH 2.1절, 검토 #7).
    /// </summary>
    public static IntRect Resolve(
        int? savedX, int? savedY, int width, int height,
        IReadOnlyList<IntRect> usableRects, IntRect primaryUsable,
        int? monitorSelectWidth = null, int? monitorSelectHeight = null)
    {
        int w = Math.Max(1, width);
        int h = Math.Max(1, height);
        if (savedX is not { } x || savedY is not { } y || usableRects.Count == 0)
            return DefaultRect(primaryUsable, w, h);

        var tab = new IntRect(x, y, w, h);
        var probe = new IntRect(x, y, Math.Max(1, monitorSelectWidth ?? w), Math.Max(1, monitorSelectHeight ?? h));

        IntRect best = usableRects[0];
        long bestOverlap = -1;
        double bestDist = double.MaxValue;
        foreach (var r in usableRects)
        {
            long overlap = probe.OverlapArea(r);
            double dist = DistanceSquared(probe, r);
            if (overlap > bestOverlap || (overlap == bestOverlap && dist < bestDist))
            {
                best = r;
                bestOverlap = overlap;
                bestDist = dist;
            }
        }
        return ClampInside(tab, best);
    }

    /// <summary>저장된 위치 해석(정사각형 호환 오버로드).</summary>
    public static IntRect Resolve(int? savedX, int? savedY, int size, IReadOnlyList<IntRect> usableRects, IntRect primaryUsable) =>
        Resolve(savedX, savedY, size, size, usableRects, primaryUsable);

    /// <summary>탭이 사각형 안에 완전히 들어오게 민다(사각형이 탭보다 작으면 왼쪽 위 기준).</summary>
    public static IntRect ClampInside(IntRect tab, IntRect area)
    {
        int nx = Math.Max(area.X, Math.Min(tab.X, area.Right - tab.Width));
        int ny = Math.Max(area.Y, Math.Min(tab.Y, area.Bottom - tab.Height));
        return tab with { X = nx, Y = ny };
    }

    /// <summary>눌렀다 뗀 사이 이동 거리가 드래그 문턱을 넘었는지.</summary>
    public static bool IsDrag(double dx, double dy, double scale) =>
        dx * dx + dy * dy >= Math.Pow(DragThresholdDp * Math.Max(0.01, scale), 2);

    private static double DistanceSquared(IntRect tab, IntRect r)
    {
        double cx = tab.X + tab.Width * 0.5, cy = tab.Y + tab.Height * 0.5;
        double dx = cx < r.X ? r.X - cx : cx > r.Right ? cx - r.Right : 0;
        double dy = cy < r.Y ? r.Y - cy : cy > r.Bottom ? cy - r.Bottom : 0;
        return dx * dx + dy * dy;
    }
}
