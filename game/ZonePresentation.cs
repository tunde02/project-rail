using DesktopRail.Core;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 구역 1개의 표시 정보(이름·용어집 키·강조색·외부 차체·실내 단면 팔레트).
/// docs/PHASE3D_TECH.md 3절(C3) — 실내 소품 그리기 switch는 옮기지 않는다.
/// </summary>
public sealed record ZoneLook(
    string Name,
    string ShortName,
    string GlossaryKey,
    Color Accent,
    Color Body,
    Color Roof,
    Color WindowLit,
    Color InteriorWall,
    Color InteriorLight,
    float InteriorLightBaseAlpha,
    float InteriorLightBuffAlpha,
    Color Shell)
{
    public Color InteriorLightWithBuff(float buffLevel) =>
        new(InteriorLight.R, InteriorLight.G, InteriorLight.B,
            InteriorLightBaseAlpha + buffLevel * InteriorLightBuffAlpha);
}

/// <summary>
/// 열차 구역 표시 표(GDD 6.1 스킨 교체 대비).
/// 인덱스는 (int)ZoneType(Fuel=0, Engine=1, Inn=2, Workshop=3)과 일치한다.
/// </summary>
public sealed class TrainSkin
{
    private readonly ZoneLook[] _looks;

    public TrainSkin(ZoneLook fuel, ZoneLook engine, ZoneLook inn, ZoneLook workshop)
    {
        _looks = new[] { fuel, engine, inn, workshop };
    }

    public ZoneLook this[ZoneType zone] => _looks[(int)zone];

    public ZoneLook this[int index] => _looks[index];

    public static readonly TrainSkin TwilightDefault = new(
        fuel: new ZoneLook(
            Name: "연료실",
            ShortName: "연료실",
            GlossaryKey: "zone_fuel",
            Accent: new Color(0.85f, 0.45f, 0.20f),
            Body: new Color(0.35f, 0.20f, 0.17f),
            Roof: new Color(0.20f, 0.14f, 0.15f),
            WindowLit: new Color(0.96f, 0.44f, 0.20f),
            InteriorWall: new Color(0.22f, 0.11f, 0.10f, 0.96f),
            InteriorLight: new Color(0.98f, 0.42f, 0.18f),
            InteriorLightBaseAlpha: 0.22f,
            InteriorLightBuffAlpha: 0.18f,
            Shell: new Color(0.38f, 0.22f, 0.18f)),
        engine: new ZoneLook(
            Name: "기관실",
            ShortName: "기관실",
            GlossaryKey: "zone_engine",
            Accent: new Color(0.85f, 0.70f, 0.30f),
            Body: new Color(0.25f, 0.27f, 0.33f),
            Roof: new Color(0.15f, 0.14f, 0.18f),
            WindowLit: new Color(0.88f, 0.62f, 0.30f),
            InteriorWall: new Color(0.15f, 0.14f, 0.18f, 0.96f),
            InteriorLight: new Color(0.88f, 0.62f, 0.30f),
            InteriorLightBaseAlpha: 0.20f,
            InteriorLightBuffAlpha: 0.15f,
            Shell: new Color(0.25f, 0.27f, 0.33f)),
        inn: new ZoneLook(
            Name: "여관/객차",
            ShortName: "여관",
            GlossaryKey: "zone_inn",
            Accent: new Color(0.55f, 0.75f, 0.85f),
            Body: new Color(0.49f, 0.27f, 0.20f),
            Roof: new Color(0.28f, 0.17f, 0.16f),
            WindowLit: new Color(0.98f, 0.78f, 0.40f),
            InteriorWall: new Color(0.24f, 0.15f, 0.12f, 0.96f),
            InteriorLight: new Color(0.98f, 0.76f, 0.36f),
            InteriorLightBaseAlpha: 0.20f,
            InteriorLightBuffAlpha: 0.15f,
            Shell: new Color(0.52f, 0.29f, 0.21f)),
        workshop: new ZoneLook(
            Name: "공방",
            ShortName: "공방",
            GlossaryKey: "zone_workshop",
            Accent: new Color(0.70f, 0.55f, 0.85f),
            Body: new Color(0.18f, 0.42f, 0.42f),
            Roof: new Color(0.13f, 0.25f, 0.28f),
            WindowLit: new Color(0.45f, 0.90f, 0.88f),
            InteriorWall: new Color(0.10f, 0.22f, 0.24f, 0.96f),
            InteriorLight: new Color(0.35f, 0.90f, 0.88f),
            InteriorLightBaseAlpha: 0.20f,
            InteriorLightBuffAlpha: 0.15f,
            Shell: new Color(0.20f, 0.45f, 0.45f)));

    /// <summary>현재 활성 스킨. 추후 바이옴 스킨 교체 시 이 참조만 바꾼다.</summary>
    public static TrainSkin Active { get; set; } = TwilightDefault;
}
