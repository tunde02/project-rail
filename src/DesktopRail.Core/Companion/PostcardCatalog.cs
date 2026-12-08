using System.Collections.Immutable;

namespace DesktopRail.Core.Companion;

/// <summary>희귀 풍경 엽서 메타데이터(Core 비표현 계층 — res:// 경로·텍스처 없음, 교차 검토 #15).</summary>
public sealed record PostcardDefinition(
    string Id,
    string Title,
    string Summary,
    string UnlockHint,
    string GirlComment,
    string GirlNote,
    double DurationSeconds,
    ImmutableArray<DayPhase> AllowedPhases);

/// <summary>
/// 희귀 풍경 엽서 카탈로그(COMPANION_CONTENT_TECH.md 2.5절, 교차 검토 #13).
/// 기존 상시 비행선과 명확히 구분되는 4종 희귀 풍경을 정의한다.
/// </summary>
public static class PostcardCatalog
{
    public const string AirshipFleetId = "postcard_airship_fleet";
    public const string SunsetBirdsId = "postcard_sunset_birds";
    public const string ClocktowerFireworksId = "postcard_clocktower_fireworks";
    public const string ExpressPassId = "postcard_express_pass";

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
            AllowedPhases: ImmutableArray.Create(DayPhase.Morning, DayPhase.Day, DayPhase.Twilight, DayPhase.Night)));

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
