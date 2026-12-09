using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

/// <summary>
/// 희귀 풍경 엽서 메타데이터(Core 비표현 계층 — res:// 경로·텍스처 없음, 교차 검토 #15).
/// 단위 ④ 복합 조건부 변종은 시간대에 더해 기상(AllowedWeathers 중 하나)과 오르골 곡(RequiredTrackId)까지 맞아야 나온다.
/// 비어 있으면(기본값) 그 조건은 따지지 않는다.
/// </summary>
public sealed record PostcardDefinition(
    string Id,
    string Title,
    string Summary,
    string UnlockHint,
    string GirlComment,
    string GirlNote,
    double DurationSeconds,
    ImmutableArray<DayPhase> AllowedPhases,
    ImmutableArray<WeatherKind> AllowedWeathers = default,
    string? RequiredTrackId = null)
{
    /// <summary>기상·오르골 조건이 하나라도 붙은 엽서(PickForContext가 미수집이면 85% 우선 고른다).</summary>
    public bool IsConditionalVariant => !AllowedWeathers.IsDefaultOrEmpty || !string.IsNullOrWhiteSpace(RequiredTrackId);

    /// <summary>시간대·기상·오르골 3조건이 지금 상황과 맞는지(COMPANION_V2_TECH 3.3절).</summary>
    public bool Matches(DayPhase phase, WeatherKind activeWeather, string? activeMusicTrackId) =>
        AllowedPhases.Contains(phase)
        && (AllowedWeathers.IsDefaultOrEmpty || AllowedWeathers.Contains(activeWeather))
        && (string.IsNullOrWhiteSpace(RequiredTrackId) || string.Equals(RequiredTrackId, activeMusicTrackId, StringComparison.Ordinal));
}

/// <summary>
/// 희귀 풍경 엽서 카탈로그(COMPANION_CONTENT_TECH.md 2.5절, 교차 검토 #13).
/// 기존 상시 비행선과 명확히 구분되는 4종 희귀 풍경과, 단위 ④의 복합 조건부 변종 4종 + 에테르 오로라(총 9종)를 정의한다
/// (COMPANION_V2_TECH 3.2절). 변종 5종의 문구는 정식 대사 확정 전까지 [초안]이다.
/// </summary>
public static class PostcardCatalog
{
    public const string AirshipFleetId = "postcard_airship_fleet";
    public const string SunsetBirdsId = "postcard_sunset_birds";
    public const string ClocktowerFireworksId = "postcard_clocktower_fireworks";
    public const string ExpressPassId = "postcard_express_pass";
    public const string AirshipFleetGoldId = "postcard_airship_fleet_gold";
    public const string SunsetBirdsFrostId = "postcard_sunset_birds_frost";
    public const string ClocktowerFireworksEtherId = "postcard_clocktower_fireworks_ether";
    public const string ExpressPassMidnightId = "postcard_express_pass_midnight";
    public const string EtherAuroraId = "postcard_ether_aurora";

    public static ImmutableArray<PostcardDefinition> All { get; } = ImmutableArray.Create(
        new PostcardDefinition(
            Id: AirshipFleetId,
            Title: "황동 비행선 3척 편대",
            Summary: "붉은 깃발을 매단 황동 비행선 세 척이 V자 대형으로 고가선 위 하늘을 가로질렀습니다.",
            UnlockHint: "고가선 하늘을 지나는 황동 비행선 3척 편대를 목격하면 수집됩니다.",
            GirlComment: "와, 깃발을 단 비행선 세 척이 나란히 지나가요! 오늘 무슨 큰 축제가 열리나 봐요.",
            GirlNote: "혼자 떠가는 비행선은 자주 봤지만, 세 척이 깃발을 펄럭이며 발맞춰 가는 모습은 처음이에요. 선생님도 찻잔을 내려놓고 한참 올려다보셨답니다.",
            DurationSeconds: 150.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Day, DayPhase.Twilight)),
        new PostcardDefinition(
            Id: SunsetBirdsId,
            Title: "노을빛 철새 떼",
            Summary: "구름 바다 너머로 수십 마리 철새가 V자 대형을 이루며 열차와 나란히 날아갔습니다.",
            UnlockHint: "아침이나 황혼 하늘을 건너는 철새 떼를 목격하면 수집됩니다.",
            GirlComment: "철새들이 우리 열차랑 경주하듯 날아가고 있어요! 날갯짓 소리가 들리는 것 같아요.",
            GirlNote: "따뜻한 남쪽 역으로 가는 길일까요? 선로 위를 달리는 우리랑 하늘을 건너는 새들이 잠시 같은 방향을 향해 달린 기분이었어요.",
            DurationSeconds: 90.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Twilight)),
        new PostcardDefinition(
            Id: ClocktowerFireworksId,
            Title: "시계탑 너머 불꽃놀이",
            Summary: "멀리 도시 시계탑 위로 황금빛과 코발트빛 불꽃이 밤하늘을 수놓았습니다.",
            UnlockHint: "황혼이나 별밤 하늘에 피어오르는 원경 불꽃놀이를 목격하면 수집됩니다.",
            GirlComment: "저기 시계탑 위로 불꽃이 터졌어요! 밤하늘에 작은 별들이 한꺼번에 피어난 것 같아요.",
            GirlNote: "차창에 불꽃 빛이 번질 때마다 객실 안도 환해졌어요. 소리까지는 안 들렸지만, 마음속에서 작은 종소리가 울린 것 같았답니다.",
            DurationSeconds: 120.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Twilight, DayPhase.Night)),
        new PostcardDefinition(
            Id: ExpressPassId,
            Title: "반대편 급행열차 교차",
            Summary: "맞은편 복선 고가선으로 황동빛 특급열차가 증기를 뿜으며 스쳐 지나갔습니다.",
            UnlockHint: "반대편 선로를 스쳐 가는 급행열차를 목격하면 수집됩니다.",
            GirlComment: "어머, 방금 맞은편 선로로 특급열차가 스쳐 갔어요! 창문 너머로 누군가 손을 흔든 것 같아요.",
            GirlNote: "짧은 순간이었지만, 같은 고가선 위를 달리는 또 다른 여행자가 있다는 사실이 왠지 든든하게 느껴졌어요.",
            DurationSeconds: 70.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Day, DayPhase.Twilight, DayPhase.Night)),
        new PostcardDefinition(
            Id: AirshipFleetGoldId,
            Title: "[초안] 황금 축전 비행선 편대",
            Summary: "[초안] 금빛 기낭에 자주색 띠를 두른 축전 비행선 세 척이 황혼 하늘을 천천히 건너갔습니다.",
            UnlockHint: "[초안] 황혼, 여우비나 황금 증기 속에서 「황혼의 왈츠」가 흐를 때 나타난다고 합니다.",
            GirlComment: "[초안] 비행선이 온통 금빛이에요! 왈츠에 맞춰 축제 행렬이 하늘을 건너가는 것 같아요.",
            GirlNote: "[초안] 오르골 왈츠가 흐르던 저녁, 금빛 비행선들이 노을 속을 지나갔어요. 축제는 하늘에서 먼저 시작되나 봐요.",
            DurationSeconds: 150.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Twilight),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.SunshowerSparkle, WeatherKind.GoldenSteamMist),
            RequiredTrackId: MusicBoxCatalog.TwilightWaltzId),
        new PostcardDefinition(
            Id: SunsetBirdsFrostId,
            Title: "[초안] 서리날개 백조 무리",
            Summary: "[초안] 서리눈이 흩날리는 하늘을 은빛 날개의 새 무리가 V자를 그리며 가로질렀습니다.",
            UnlockHint: "[초안] 아침이나 황혼, 은빛 서리눈이 내리는 하늘을 지켜보세요.",
            GirlComment: "[초안] 날개 끝이 서리처럼 반짝여요. 눈송이 사이로 새들이 길을 내며 날아가요.",
            GirlNote: "[초안] 차가운 눈 속에서도 새들은 대열을 흐트러뜨리지 않았어요. 날개마다 서리가 내려앉아 은빛으로 빛났답니다.",
            DurationSeconds: 90.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Twilight),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.FrostSnow)),
        new PostcardDefinition(
            Id: ClocktowerFireworksEtherId,
            Title: "[초안] 에테르 성운 불꽃놀이",
            Summary: "[초안] 별똥별이 쏟아지는 밤, 시계탑 너머로 자수정빛과 청록빛 불꽃이 성운처럼 번졌습니다.",
            UnlockHint: "[초안] 별똥별이 내리는 밤, 「별밤의 선로」를 틀어 두면 하늘이 답한다고 합니다.",
            GirlComment: "[초안] 불꽃 색이 달라요! 보랏빛이랑 청록빛이 별똥별 사이에서 피어나요.",
            GirlNote: "[초안] 오르골 자장가와 별똥별, 그리고 처음 보는 빛깔의 불꽃. 그날 밤하늘은 꼭 누군가의 꿈속 같았어요.",
            DurationSeconds: 120.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Night),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.MeteorShower),
            RequiredTrackId: MusicBoxCatalog.NightRailId),
        new PostcardDefinition(
            Id: ExpressPassMidnightId,
            Title: "[초안] 심야 유령 특급 교차",
            Summary: "[초안] 안개 낀 밤, 은빛 차체에 청록 불빛을 단 특급열차가 소리도 없이 맞은편 선로를 스쳐 갔습니다.",
            UnlockHint: "[초안] 밤, 가랑비나 황금 증기 안개가 깔린 선로를 지켜보세요.",
            GirlComment: "[초안] 방금 그 열차… 창문 불빛이 청록색이었어요. 안개 속으로 스르르 사라졌어요.",
            GirlNote: "[초안] 시간표에 없는 열차였어요. 무섭기보다는 이상하게 반가웠어요. 늦은 밤에도 누군가 달리고 있다는 뜻이니까요.",
            DurationSeconds: 70.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Night),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.GoldenSteamMist, WeatherKind.LightRain)),
        new PostcardDefinition(
            Id: EtherAuroraId,
            Title: "[초안] 에테르 오로라 커튼",
            Summary: "[초안] 밤하늘에 에메랄드빛 밑단과 자수정빛 빛살이 늘어진 커튼이 천천히 일렁였습니다.",
            UnlockHint: "[초안] 서리눈이나 별똥별이 내리는 밤하늘을 올려다보세요.",
            GirlComment: "[초안] 하늘에 빛의 커튼이 걸렸어요! 초록에서 보라로, 천천히 물결쳐요.",
            GirlNote: "[초안] 에테르가 짙은 밤에만 보인다는 빛일까요? 커튼 너머에 다른 하늘이 있을 것만 같았어요.",
            DurationSeconds: 150.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Night),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.FrostSnow, WeatherKind.MeteorShower)));

    public static PostcardDefinition? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Length; i++)
        {
            if (string.Equals(All[i].Id, id, StringComparison.Ordinal))
                return All[i];
        }
        return null;
    }
}
