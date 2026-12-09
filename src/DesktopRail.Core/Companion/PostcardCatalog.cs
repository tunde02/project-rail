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
/// (COMPANION_V2_TECH 3.2절).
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
            Summary: "맞은편 복선 고가선으로 남색 차체에 황동 띠를 두른 특급열차가 증기를 뿜으며 스쳐 지나갔습니다.",
            UnlockHint: "반대편 선로를 스쳐 가는 급행열차를 목격하면 수집됩니다.",
            GirlComment: "어머, 방금 맞은편 선로로 특급열차가 스쳐 갔어요! 창문 너머로 누군가 손을 흔든 것 같아요.",
            GirlNote: "짧은 순간이었지만, 같은 고가선 위를 달리는 또 다른 여행자가 있다는 사실이 왠지 든든하게 느껴졌어요.",
            DurationSeconds: 70.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Day, DayPhase.Twilight, DayPhase.Night)),
        new PostcardDefinition(
            Id: AirshipFleetGoldId,
            Title: "황금 축전 비행선 편대",
            Summary: "황혼의 금빛 대기 속을 화려한 황금 도금 축전 비행선 세 척이 왈츠 선율과 함께 가로질렀습니다.",
            UnlockHint: "황혼에 여우비가 내리거나 황금 증기 안개가 감돌고, 「황혼의 왈츠」가 흐를 때 나타납니다.",
            GirlComment: "황금빛 축전 비행선이 「황혼의 왈츠」에 맞춰 지나가요! 정말 눈부신 저녁이에요.",
            GirlNote: "평소 보던 황동 비행선보다 훨씬 찬란한 금빛 편대였어요. 오르골 선율과 황혼빛이 한데 어우러져 차창 너머가 작은 무도회 같았답니다.",
            DurationSeconds: 150.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Twilight),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.SunshowerSparkle, WeatherKind.GoldenSteamMist),
            RequiredTrackId: MusicBoxCatalog.TwilightWaltzId),
        new PostcardDefinition(
            Id: SunsetBirdsFrostId,
            Title: "서리날개 백조 무리",
            Summary: "은빛 서리눈이 흩날리는 가운데 서리빛 깃털을 지닌 백조 무리가 V자 대열로 날아갔습니다.",
            UnlockHint: "아침이나 황혼에 은빛 서리눈이 내릴 때 차창 밖을 건너갑니다.",
            GirlComment: "서리눈 사이로 은빛 백조들이 지나가요! 깃털 끝이 얼음 결정처럼 반짝여요.",
            GirlNote: "차가운 눈발을 가르고 날아가는 백조 무리는 평소 철새보다 한결 고요하고 우아했어요. 창문에 성에가 맺힐 뻔했지만 끝까지 눈을 떼지 못했답니다.",
            DurationSeconds: 90.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Twilight),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.FrostSnow)),
        new PostcardDefinition(
            Id: ClocktowerFireworksEtherId,
            Title: "에테르 성운 불꽃놀이",
            Summary: "별똥별이 스치는 깊은 밤, 시계탑 너머로 보랏빛과 청록빛 에테르 성운 불꽃이 피어올랐습니다.",
            UnlockHint: "별똥별이 흐르는 밤에 「별밤의 선로」가 울릴 때 시계탑 너머로 피어납니다.",
            GirlComment: "별똥별 아래로 보랏빛 에테르 불꽃이 터졌어요! 밤하늘에 성운이 피어난 것 같아요.",
            GirlNote: "「별밤의 선로」가 잔잔히 흐르는 밤에 별똥별과 에테르 불꽃이 함께 빛났어요. 오르골 태엽이 다 풀릴 때까지 둘 다 말없이 창밖만 보았답니다.",
            DurationSeconds: 120.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Night),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.MeteorShower),
            RequiredTrackId: MusicBoxCatalog.NightRailId),
        new PostcardDefinition(
            Id: ExpressPassMidnightId,
            Title: "심야 유령 특급 교차",
            Summary: "깊은 밤 촉촉한 대기 너머로 창백한 푸른 전조등을 켠 심야 특급열차가 조용히 스쳐 지나갔습니다.",
            UnlockHint: "깊은 밤, 가랑비가 내리거나 황금 증기 안개가 낀 맞은편 선로를 스쳐 지나갑니다.",
            GirlComment: "푸른 등불을 켠 심야 특급이 소리 없이 지나갔어요! 창문 불빛까지 청록빛이었어요.",
            GirlNote: "맞은편 창마다 청록빛이 희미하게 번져서, 잠깐 꿈속 열차를 본 줄 알았어요. 밤공기에 남은 은은한 푸른 증기가 오래 기억에 남을 것 같아요.",
            DurationSeconds: 70.0,
            AllowedPhases: ImmutableArray.Create(DayPhase.Night),
            AllowedWeathers: ImmutableArray.Create(WeatherKind.GoldenSteamMist, WeatherKind.LightRain)),
        new PostcardDefinition(
            Id: EtherAuroraId,
            Title: "에테르 오로라 커튼",
            Summary: "차가운 밤하늘에 초록빛과 보랏빛 에테르 입자가 커다란 장막처럼 물결치며 펼쳐졌습니다.",
            UnlockHint: "은빛 서리눈이 내리거나 별똥별이 흐르는 깊은 밤하늘에 펼쳐집니다.",
            GirlComment: "밤하늘에 초록빛이랑 보랏빛 오로라 커튼이 열렸어요! 하늘이 숨 쉬는 것 같아요.",
            GirlNote: "태엽이 돌아가는 소리마저 조용히 묻힐 만큼 장엄한 빛의 장막이었어요. 이런 밤하늘을 선생님과 함께 올려다볼 수 있어서 정말 다행이에요.",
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
