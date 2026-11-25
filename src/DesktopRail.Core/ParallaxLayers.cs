using System;

namespace DesktopRail.Core;

/// <summary>
/// 외부 주행 다층 하늘 패럴랙스 정의(docs/VIEW_RENDER_STUDY.md 3.4·12절). 하늘 그라데이션(0배) 위에 5층을 얹어 6층이다.
/// 높이 구간은 레일 위 거리(dp)이고, 일반 바에서도 보이는 아래 구간(약 0~155dp)에 중요한 층을 두며,
/// 가려지기 쉬운 윗부분(250dp 위)에는 별·엷은 구름처럼 잘려도 손해가 적은 장식 층만 둔다.
/// </summary>
public static class ParallaxLayers
{
    /// <param name="Factor">레일 스크롤 대비 이동 배수.</param>
    /// <param name="BottomDp">층의 아래 끝(레일 위 거리). 0이면 레일까지 내려와 고가선 뒤로 겹친다.</param>
    /// <param name="TopDp">층의 위 끝(레일 위 거리).</param>
    /// <param name="Decorative">잘려도 아트 손해가 적은 장식 층.</param>
    public readonly record struct Layer(string Name, double Factor, double BottomDp, double TopDp, bool Decorative);

    /// <summary>반복 타일 폭(dp). 도시 실루엣 반복(180dp)의 정수 배라 타일 이음새가 없다.</summary>
    public const double TileDp = 1080.0;

    /// <summary>도시 실루엣 한 묶음의 폭(dp).</summary>
    public const double SkylineRepeatDp = 180.0;

    /// <summary>일반 바(18%)에서 보이는 레일 위 높이의 기준(1080p 100%: 194px − 레일 아래 36dp ≈ 158dp).</summary>
    public const double NormalBarVisibleDp = 155.0;

    /// <summary>뒤 → 앞 순서. 0배 하늘 그라데이션(SkyLayout)은 이 목록 앞에 따로 그린다.</summary>
    public static readonly Layer[] All =
    {
        new("stars_wisps", 0.05, 250, 600, Decorative: true),
        new("cloud_sea", 0.14, 110, 300, Decorative: false),
        new("far_ridge", 0.22, 0, 150, Decorative: false),
        new("city", 0.30, 0, 80, Decorative: false),
        new("near_mist_birds", 0.60, 0, 112, Decorative: false),
    };

    /// <summary>
    /// 폭 widthPx를 덮는 데 필요한 타일 수(스크롤 이동량이 0~tileWidthPx-1 어느 값이어도 빈틈이 없다).
    /// </summary>
    public static int TilesNeeded(int widthPx, int tileWidthPx)
    {
        int t = Math.Max(1, tileWidthPx);
        return (Math.Max(0, widthPx) + t - 1) / t + 1;
    }
}
