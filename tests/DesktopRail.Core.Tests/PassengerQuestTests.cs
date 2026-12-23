using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>단편 승객 퀘스트(COMPANION_V2_TECH 6절, D-V2-1 A안): 데이터 검증·상태 머신·선두 누적·시계·보상·저장.</summary>
public class PassengerQuestTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);

    /// <summary>NextDouble·Next를 고정하는 난수(스폰 확률·선택을 결정적으로).</summary>
    private sealed class FixedRandom : Random
    {
        private readonly double _value;
        public FixedRandom(double value) => _value = value;
        public override double NextDouble() => _value;
        public override int Next(int maxValue) => 0;
    }

    private static PassengerQuestDef Def(
        string id,
        QuestKind kind,
        int target = 10,
        int minutes = 30,
        int minSection = 0,
        WeatherKind? weather = null,
        DeliverResourceKind deliver = DeliverResourceKind.None,
        double deliverAmount = 0.0,
        QuestRewardDef? reward = null) => new()
    {
        Id = id,
        Kind = kind,
        Title = id,
        PassengerName = "p",
        Description = "d",
        Target = target,
        MaxDurationMinutes = minutes,
        MinSection = minSection,
        WeatherKind = weather,
        DeliverResource = deliver,
        DeliverAmount = deliverAmount,
        Reward = reward ?? new QuestRewardDef { CoinsMinutes = 10, Gears = 10 },
        StoryLines = kind == QuestKind.ListenStory
            ? new() { new DialogueLine { Speaker = "passenger", Text = "a" }, new DialogueLine { Speaker = "passenger", Text = "b" }, new DialogueLine { Speaker = "girl", Text = "c" } }
            : null,
        StoryChoices = kind == QuestKind.ListenStory
            ? new()
            {
                new GirlChatChoice { Id = "x", Label = "x", ReplyLines = new() { new DialogueLine { Speaker = "girl", Text = "r" } } },
                new GirlChatChoice { Id = "y", Label = "y", ReplyLines = new() { new DialogueLine { Speaker = "girl", Text = "r" } } },
            }
            : null,
        CompletionNote = "n",
    };

    private static PassengerQuestCatalog TestCatalog() => new(new[]
    {
        Def("keys_a", QuestKind.Keystrokes, target: 100),
        Def("keys_b", QuestKind.Keystrokes, target: 50),
        Def("focus_a", QuestKind.FocusSession, target: 1),
        Def("focus_b", QuestKind.FocusSession, target: 1),
        Def("rain_a", QuestKind.WitnessWeather, target: 10, minutes: 20, weather: WeatherKind.LightRain),
        Def("rain_b", QuestKind.WitnessWeather, target: 10, minutes: 20, weather: WeatherKind.LightRain),
        Def("meteor_a", QuestKind.WitnessWeather, target: 10, minutes: 20, weather: WeatherKind.MeteorShower),
        Def("story_a", QuestKind.ListenStory, target: 1),
        Def("gears_a", QuestKind.DeliverResource, target: 1, deliver: DeliverResourceKind.Gears, deliverAmount: 20,
            reward: new QuestRewardDef { FixedCoins = 28 }),
        Def("fuel_a", QuestKind.DeliverResource, target: 1, deliver: DeliverResourceKind.Fuel, deliverAmount: 0.3,
            reward: new QuestRewardDef { FixedCoins = 10, Gears = 3 }),
        Def("late_a", QuestKind.Keystrokes, target: 10, minSection: 3),
    });

    private static PassengerQuestEngine NewEngine(PassengerQuestCatalog? catalog = null)
    {
        var e = new PassengerQuestEngine();
        e.Restore(null, null, 0.0, catalog ?? TestCatalog());
        return e;
    }

    private static string OfferAndAccept(PassengerQuestEngine e, string questId)
    {
        string id = e.ForceOffer(questId)!;
        Assert.True(e.TryAccept(id));
        return id;
    }

    private static GameSession NewSession(bool unlocked = true, double gears = 200.0, PassengerQuestCatalog? catalog = null, Random? rng = null)
    {
        var baseSession = new GameSession(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);
        var snap = baseSession.CaptureSnapshot(T0);
        if (unlocked)
            snap.Story!.UnlockedEmotionIds.Add(CompanionGate.FirstEmotionId);
        snap = snap with { Train = snap.Train with { Gears = gears } };
        var s = GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
        s.Simulation.SetFuelTank(s.Simulation.TankCapacity);
        s.AttachQuests(catalog ?? TestCatalog(), T0, rng ?? new FixedRandom(0.0));
        return s;
    }

    // ── ① 데이터 검증 ──

    private static PassengerQuestCatalog LoadReal()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "passenger_quests.json");
        Assert.True(File.Exists(path), $"passenger_quests.json이 출력 경로에 없습니다: {path}");
        return PassengerQuestCatalog.LoadFromFile(path);
    }

    [Trait("Category", "Data")]
    [Fact]
    public void PassengerQuestsJson_CoversFiveKindsAndThreeWeathers()
    {
        var catalog = LoadReal();
        Assert.True(catalog.Entries.Count >= 10, $"견본은 10종 이상이어야 합니다(현재 {catalog.Entries.Count}).");
        foreach (var kind in Enum.GetValues<QuestKind>())
            Assert.True(catalog.Entries.Count(q => q.Kind == kind) >= 2, $"{kind} 유형이 2종 미만입니다.");
        var weathers = catalog.Entries.Where(q => q.Kind == QuestKind.WitnessWeather).Select(q => q.WeatherKind!.Value).ToHashSet();
        Assert.Contains(WeatherKind.LightRain, weathers);
        Assert.Contains(WeatherKind.Fireflies, weathers);
        Assert.Contains(WeatherKind.MeteorShower, weathers);
        // 0구간(「기쁨」 해금 직후)부터 제안될 퀘스트가 있어야 한다.
        Assert.Contains(catalog.Entries, q => q.MinSection == 0);
    }

    [Trait("Category", "Data")]
    [Fact]
    public void PassengerQuestsJson_DeliverQuestsCannotBeArbitraged()
    {
        var catalog = LoadReal();
        var delivers = catalog.Entries.Where(q => q.Kind == QuestKind.DeliverResource).ToList();
        Assert.NotEmpty(delivers);
        double tankLv1 = EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours;
        Assert.Equal(12_000.0, tankLv1, 6);
        foreach (var q in delivers)
        {
            Assert.Equal(0.0, q.Reward.CoinsMinutes);
            Assert.Equal(0.0, q.Reward.FuelRatio);
            if (q.DeliverResource == DeliverResourceKind.Gears) Assert.Equal(0.0, q.Reward.Gears);
            double minDeliver = q.DeliverResource == DeliverResourceKind.Gears
                ? q.DeliverAmount * EconomyRules.GearSellBasePrice * 0.8
                : q.DeliverAmount * tankLv1 * EconomyRules.FuelSellPrice;
            double maxReward = q.Reward.FixedCoins
                + q.Reward.FuelRatio * tankLv1 * EconomyRules.FuelBuyBasePrice * 1.3
                + q.Reward.Gears * EconomyRules.GearSellBasePrice * 1.3;
            Assert.True(maxReward < minDeliver, $"{q.Id}: 보상 {maxReward} >= 납품 {minDeliver}");
        }
    }

    // ── 검증 규칙 ──

    private const string ValidDeliver = """
        { "id": "d", "kind": "deliverResource", "title": "t", "passengerName": "p", "portraitKey": null, "description": "d",
          "target": 1, "maxDurationMinutes": 30, "minSection": 0, "weatherKind": null, "deliverResource": "gears", "deliverAmount": 20,
          "reward": { "coinsMinutes": 0, "fixedCoins": 28, "fuelRatio": 0, "gears": 0 }, "storyLines": null, "storyChoices": null, "completionNote": "n" }
        """;

    private const string ValidStory = """
        { "id": "s", "kind": "listenStory", "title": "t", "passengerName": "p", "portraitKey": null, "description": "d",
          "target": 1, "maxDurationMinutes": 30, "minSection": 0, "weatherKind": null, "deliverResource": "none", "deliverAmount": 0,
          "reward": { "coinsMinutes": 8, "fixedCoins": 0, "fuelRatio": 0, "gears": 5 },
          "storyLines": [ { "speaker": "passenger", "text": "a" }, { "speaker": "passenger", "text": "b" }, { "speaker": "girl", "text": "c" } ],
          "storyChoices": [
            { "id": "x", "label": "x", "replyLines": [ { "speaker": "girl", "text": "r" } ], "suggestedAction": null },
            { "id": "y", "label": "y", "replyLines": [ { "speaker": "girl", "text": "r" } ], "suggestedAction": null } ],
          "completionNote": "n" }
        """;

    private const string ValidWitness = """
        { "id": "w", "kind": "witnessWeather", "title": "t", "passengerName": "p", "portraitKey": null, "description": "d",
          "target": 30, "maxDurationMinutes": 60, "minSection": 0, "weatherKind": "lightRain", "deliverResource": "none", "deliverAmount": 0,
          "reward": { "coinsMinutes": 10, "fixedCoins": 0, "fuelRatio": 0.5, "gears": 0 }, "storyLines": null, "storyChoices": null, "completionNote": "n" }
        """;

    private static string Wrap(string quest) => "{ \"schemaVersion\": 1, \"quests\": [" + quest + "] }";

    private static void AssertRejected(string quest) =>
        Assert.Throws<InvalidDataException>(() => PassengerQuestCatalog.LoadFromJson(Wrap(quest)));

    [Fact]
    public void Validate_AcceptsExactSchemaWithCamelCaseEnums()
    {
        var c = PassengerQuestCatalog.LoadFromJson(Wrap(ValidDeliver + "," + ValidStory + "," + ValidWitness));
        Assert.Equal(DeliverResourceKind.Gears, c.FindById("d")!.DeliverResource);
        Assert.Equal(QuestKind.ListenStory, c.FindById("s")!.Kind);
        Assert.Equal(WeatherKind.LightRain, c.FindById("w")!.WeatherKind);
        Assert.Null(c.FindById("s")!.StoryChoices![0].SuggestedAction);
    }

    [Fact]
    public void Validate_RejectsDeliverArbitrageAndSameKindRewards()
    {
        // 구간 배수 금화·연료 비율 보상 금지(18회차 #1), 동종 보상 금지, 보상 가치 >= 납품 가치 금지
        AssertRejected(ValidDeliver.Replace("\"coinsMinutes\": 0", "\"coinsMinutes\": 1"));
        AssertRejected(ValidDeliver.Replace("\"fuelRatio\": 0,", "\"fuelRatio\": 0.01,").Replace("\"fixedCoins\": 28", "\"fixedCoins\": 1"));
        AssertRejected(ValidDeliver.Replace("\"gears\": 0 }", "\"gears\": 1 }").Replace("\"fixedCoins\": 28", "\"fixedCoins\": 1"));
        AssertRejected(ValidDeliver.Replace("\"fixedCoins\": 28", "\"fixedCoins\": 320")); // 20 × 20 × 0.8 = 320
        string fuel = ValidDeliver.Replace("\"deliverResource\": \"gears\", \"deliverAmount\": 20", "\"deliverResource\": \"fuel\", \"deliverAmount\": 0.3");
        PassengerQuestCatalog.LoadFromJson(Wrap(fuel.Replace("\"fixedCoins\": 28", "\"fixedCoins\": 17999"))); // 0.3 × 12,000 × 5 = 18,000
        AssertRejected(fuel.Replace("\"fixedCoins\": 28", "\"fixedCoins\": 18000"));
        AssertRejected(fuel.Replace("\"fixedCoins\": 28", "\"fixedCoins\": 1").Replace("\"fuelRatio\": 0,", "\"fuelRatio\": 0.05,"));
        AssertRejected(fuel.Replace("\"deliverAmount\": 0.3", "\"deliverAmount\": 1.5"));
        AssertRejected(ValidDeliver.Replace("\"deliverResource\": \"gears\"", "\"deliverResource\": \"none\""));
        AssertRejected(ValidDeliver.Replace("\"deliverAmount\": 20", "\"deliverAmount\": 0"));
    }

    [Fact]
    public void Validate_RejectsBadDurationsWeatherStoryTextAndEnums()
    {
        AssertRejected(ValidWitness.Replace("\"maxDurationMinutes\": 60", "\"maxDurationMinutes\": 61"));
        AssertRejected(ValidWitness.Replace("\"maxDurationMinutes\": 60", "\"maxDurationMinutes\": 19"));
        AssertRejected(ValidWitness.Replace("\"weatherKind\": \"lightRain\"", "\"weatherKind\": null"));
        AssertRejected(ValidWitness.Replace("\"weatherKind\": \"lightRain\"", "\"weatherKind\": \"clear\""));
        AssertRejected(ValidWitness.Replace("\"weatherKind\": \"lightRain\"", "\"weatherKind\": \"solarEclipse\""));
        AssertRejected(ValidWitness.Replace("\"target\": 30", "\"target\": 0"));
        AssertRejected(ValidWitness.Replace("\"fuelRatio\": 0.5", "\"fuelRatio\": 0.51")); // 비납품 연료 상한 0.50
        AssertRejected(ValidWitness.Replace("\"kind\": \"witnessWeather\"", "\"kind\": \"WitnessWeather_\""));
        AssertRejected(ValidDeliver.Replace("\"weatherKind\": null", "\"weatherKind\": \"lightRain\""));

        // 이야기: 3~5줄, 선택지 2~3개, suggestedAction null, 58자, 이모지
        AssertRejected(ValidStory.Replace(", { \"speaker\": \"girl\", \"text\": \"c\" } ]", " ]"));
        AssertRejected(ValidStory.Replace("\"suggestedAction\": null }", "\"suggestedAction\": \"start_focus\" }"));
        AssertRejected(ValidStory.Replace("\"id\": \"y\"", "\"id\": \"x\""));
        AssertRejected(ValidStory.Replace("\"text\": \"a\"", "\"text\": \"" + new string('가', 59) + "\""));
        PassengerQuestCatalog.LoadFromJson(Wrap(ValidStory.Replace("\"text\": \"a\"", "\"text\": \"" + new string('가', 58) + "\"")));
        AssertRejected(ValidStory.Replace("\"text\": \"a\"", "\"text\": \"비 \\uD83C\\uDF27\""));
        AssertRejected(ValidStory.Replace("\"storyLines\": [", "\"storyLines\": null, \"_unused\": ["));
        AssertRejected(ValidWitness.Replace("\"storyLines\": null", "\"storyLines\": []"));
        AssertRejected(ValidWitness.Replace("\"description\": \"d\"", "\"description\": \"\""));
        Assert.Throws<InvalidDataException>(() => PassengerQuestCatalog.LoadFromJson(Wrap(ValidWitness + "," + ValidWitness)));
    }

    [Fact]
    public void Validate_StoryChoicesMustBeTwoToThree()
    {
        string one = System.Text.RegularExpressions.Regex.Replace(
            ValidStory, @",\s*\{ ""id"": ""y"".*?""suggestedAction"": null \}", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.NotEqual(ValidStory, one);
        AssertRejected(one);
    }

    // ── ② 상태 머신·스폰 ──

    [Fact]
    public void Spawn_RequiresUnlockCooldownChanceAndCapsAtThreeOffers()
    {
        var e = NewEngine();
        Assert.False(e.OnStationArrived(0, companionUnlocked: false, new FixedRandom(0.0)));
        Assert.False(e.OnStationArrived(0, companionUnlocked: true, new FixedRandom(0.30))); // 30% 미만만 스폰
        Assert.True(e.OnStationArrived(0, companionUnlocked: true, new FixedRandom(0.29)));
        Assert.Equal(PassengerQuestEngine.SpawnCooldownSeconds, e.CooldownRemainingSeconds);
        Assert.False(e.OnStationArrived(0, true, new FixedRandom(0.0))); // 15분 쿨다운
        e.Tick(899.0, false, WeatherKind.Clear, out _);
        Assert.False(e.OnStationArrived(0, true, new FixedRandom(0.0)));
        e.Tick(1.0, false, WeatherKind.Clear, out _);
        Assert.True(e.OnStationArrived(0, true, new FixedRandom(0.0)));
    }

    [Fact]
    public void Spawn_StopsAtThreeOffers()
    {
        var e = NewEngine();
        Assert.NotNull(e.ForceOffer("keys_a"));
        Assert.NotNull(e.ForceOffer("keys_b"));
        Assert.True(e.OnStationArrived(0, true, new FixedRandom(0.0)));
        Assert.Equal(3, e.OfferedCount);
        e.Tick(900.0, false, WeatherKind.Clear, out _);
        Assert.Equal(0.0, e.CooldownRemainingSeconds);
        Assert.False(e.OnStationArrived(0, true, new FixedRandom(0.0))); // 3건 상한
        e.Tick(300.0, false, WeatherKind.Clear, out _);                    // 모두 20분 만료
        Assert.Equal(0, e.OfferedCount);
        Assert.True(e.OnStationArrived(0, true, new FixedRandom(0.0)));
    }

    [Fact]
    public void Spawn_SkipsQuestsAboveSectionAndAlreadyTaken()
    {
        var single = new PassengerQuestCatalog(new[] { Def("k", QuestKind.Keystrokes), Def("late", QuestKind.Keystrokes, minSection: 2) });
        var e = NewEngine(single);
        Assert.True(e.OnStationArrived(0, true, new FixedRandom(0.0)));
        Assert.Equal("k", e.BuildOfferedView()[0].Def.Id);
        e.Tick(900.0, false, WeatherKind.Clear, out _);
        Assert.False(e.OnStationArrived(0, true, new FixedRandom(0.0))); // k는 이미 제안 중, late는 2구간부터
        Assert.True(e.OnStationArrived(2, true, new FixedRandom(0.0)));
        Assert.Equal("late", e.BuildOfferedView()[1].Def.Id);
    }

    [Fact]
    public void Offers_ExpireAfterTwentyMinutesAndCapAtThree()
    {
        var e = NewEngine();
        Assert.NotNull(e.ForceOffer("keys_a"));
        Assert.NotNull(e.ForceOffer("focus_a"));
        Assert.NotNull(e.ForceOffer("story_a"));
        Assert.Null(e.ForceOffer("rain_a"));
        Assert.Equal(3, e.AlertCount);
        Assert.False(e.Tick(1199.0, false, WeatherKind.Clear, out _));
        Assert.Equal(3, e.OfferedCount);
        Assert.True(e.Tick(1.0, false, WeatherKind.Clear, out _));
        Assert.Equal(0, e.OfferedCount);
    }

    [Fact]
    public void AcceptDeclineAbandon_AreFreeAndActiveIsUnlimited()
    {
        var e = NewEngine();
        string a = e.ForceOffer("keys_a")!;
        string b = e.ForceOffer("keys_b")!;
        Assert.True(e.TryDecline(b));
        Assert.True(e.TryAccept(a));
        Assert.False(e.TryAccept(a));
        for (int i = 0; i < 8; i++)
            OfferAndAccept(e, i % 2 == 0 ? "focus_a" : "story_a");
        Assert.Equal(9, e.ActiveCount);
        var active = e.BuildActiveView()[0];
        Assert.Equal(QuestState.Active, active.State);
        Assert.Equal(30 * 60.0, active.RemainingSec);
        Assert.True(e.TryAbandon(a));
        Assert.Equal(8, e.ActiveCount);
    }

    [Fact]
    public void Keystrokes_OnlyLeadAccumulatesThenNextContinues()
    {
        var e = NewEngine();
        string first = OfferAndAccept(e, "keys_a");   // 100
        string second = OfferAndAccept(e, "keys_b");  // 50
        var view = e.BuildActiveView();
        Assert.False(view[0].IsQueuedBehindSameKind);
        Assert.True(view[1].IsQueuedBehindSameKind);

        Assert.False(e.RecordKeystrokes(99));
        Assert.Equal(0, e.BuildActiveView()[1].Current);
        Assert.True(e.RecordKeystrokes(30)); // 선두만 100으로 채우고 넘는 30은 버린다(배수 보상 차단)
        view = e.BuildActiveView();
        Assert.Equal(QuestState.ReadyToComplete, view[0].State);
        Assert.Equal(100, view[0].Current);
        Assert.Equal(0, view[1].Current);
        Assert.False(view[1].IsQueuedBehindSameKind);
        Assert.Equal(new[] { first }, e.DrainJustReady());

        Assert.True(e.RecordKeystrokes(60));
        Assert.Equal(QuestState.ReadyToComplete, e.BuildActiveView()[1].State);
        Assert.Equal(new[] { second }, e.DrainJustReady());
        Assert.Equal(2, e.AlertCount);
    }

    [Fact]
    public void Focus_OnlyLeadCountsPerCompletion()
    {
        var e = NewEngine();
        OfferAndAccept(e, "focus_a");
        OfferAndAccept(e, "focus_b");
        Assert.True(e.RecordFocusCompleted());
        var view = e.BuildActiveView();
        Assert.Equal(QuestState.ReadyToComplete, view[0].State);
        Assert.Equal(QuestState.Active, view[1].State);
        Assert.True(e.RecordFocusCompleted());
        Assert.All(e.BuildActiveView(), q => Assert.Equal(QuestState.ReadyToComplete, q.State));
    }

    [Fact]
    public void ActiveQuests_ExpireAtDeadlineWithoutPenalty()
    {
        var e = NewEngine();
        OfferAndAccept(e, "keys_a");
        Assert.False(e.Tick(30 * 60.0 - 1.0, false, WeatherKind.Clear, out _));
        Assert.True(e.Tick(1.0, false, WeatherKind.Clear, out _));
        Assert.Equal(0, e.ActiveCount);
    }

    [Fact]
    public void Witness_AccumulatesFractionalSecondsOnlyForMatchingWeatherLead()
    {
        var e = NewEngine();
        OfferAndAccept(e, "rain_a");
        OfferAndAccept(e, "rain_b");
        OfferAndAccept(e, "meteor_a");

        for (int i = 0; i < 24; i++)
            e.Tick(0.4, false, WeatherKind.LightRain, out _); // 9.6초: 1초 미만 프레임도 버리지 않는다
        var view = e.BuildActiveView();
        Assert.Equal(9, view[0].Current);
        Assert.Equal(0, view[1].Current);
        Assert.True(view[1].IsQueuedBehindSameKind);
        Assert.Equal(0, view[2].Current); // 다른 기상은 별도 진행 키
        Assert.False(view[2].IsQueuedBehindSameKind);

        Assert.True(e.Tick(0.4, false, WeatherKind.LightRain, out int ready));
        Assert.Equal(1, ready);
        Assert.Equal(QuestState.ReadyToComplete, e.BuildActiveView()[0].State);

        e.Tick(3.0, false, WeatherKind.Fireflies, out _);
        Assert.Equal(0, e.BuildActiveView()[2].Current);
        e.Tick(4.0, false, WeatherKind.MeteorShower, out _);
        Assert.Equal(4, e.BuildActiveView()[2].Current);
    }

    [Fact]
    public void Witness_PausesDeadlineAndAccumulationWhenCompactOrMinimized()
    {
        var e = NewEngine();
        OfferAndAccept(e, "rain_a");    // 20분
        OfferAndAccept(e, "keys_a");    // 30분
        e.Tick(500.0, isCompactOrMinimized: true, WeatherKind.LightRain, out _);
        var view = e.BuildActiveView();
        Assert.Equal(20 * 60.0, view[0].RemainingSec);
        Assert.Equal(0, view[0].Current);
        Assert.Equal(30 * 60.0 - 500.0, view[1].RemainingSec); // 다른 유형은 계속 흐른다

        e.Tick(5.0, isCompactOrMinimized: false, WeatherKind.LightRain, out _);
        view = e.BuildActiveView();
        Assert.Equal(20 * 60.0 - 5.0, view[0].RemainingSec);
        Assert.Equal(5, view[0].Current);
    }

    [Fact]
    public void ListenStory_OnlyActiveStoryBecomesReady()
    {
        var e = NewEngine();
        string keys = OfferAndAccept(e, "keys_a");
        string story = OfferAndAccept(e, "story_a");
        Assert.False(e.TryCompleteListenStory(keys));
        Assert.False(e.TryComplete(story, (_, _) => true, out _, out var notYet));
        Assert.NotNull(notYet);
        Assert.True(e.TryCompleteListenStory(story));
        Assert.False(e.TryCompleteListenStory(story));
        Assert.True(e.TryComplete(story, (_, _) => true, out var done, out _));
        Assert.Equal(QuestState.Completed, done!.State);
        Assert.Equal(1, e.ActiveCount);
    }

    [Fact]
    public void Deliver_FailsWithoutResourcesAndKeepsQuest()
    {
        var e = NewEngine();
        string id = OfferAndAccept(e, "gears_a");
        Assert.False(e.TryComplete(id, (_, _) => false, out _, out var reason));
        Assert.Contains("톱니", reason);
        Assert.Equal(1, e.ActiveCount);
        Assert.True(e.TryComplete(id, (_, _) => true, out _, out _));
        Assert.Equal(0, e.ActiveCount);
    }

    // ── 세션 연동 ──

    [Fact]
    public void Session_LockedCompanionHidesAndBlocksQuests()
    {
        var s = NewSession(unlocked: false);
        Assert.NotNull(s.ForceOfferQuest("keys_a"));
        Assert.Equal(0, s.QuestAlertCount);
        Assert.False(s.AcceptQuest(s.OfferedQuests[0].InstanceId));
        s.UpdateQuests(5000.0, false, WeatherKind.Clear);
        Assert.Single(s.OfferedQuests); // 해금 전에는 시계도 흐르지 않는다
    }

    [Fact]
    public void Session_KeystrokesFeedLeadAndRewardGrantsMilestones()
    {
        var milestones = MilestoneCatalog.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "data", "milestones.json"));
        var s = NewSession();
        s.AttachMilestones(milestones, T0);
        var ready = new List<string>();
        s.QuestReady += q => ready.Add(q.Def.Id);
        var unlockedStamps = new List<string>();
        s.MilestoneUnlocked += m => unlockedStamps.Add(m.Id);

        for (int i = 0; i < 5; i++)
        {
            string id = s.ForceOfferQuest("keys_b")!;
            Assert.True(s.AcceptQuest(id));
            Assert.Equal(0, s.QuestAlertCount);
            s.RecordDailyKeystrokes(50, T0);
            Assert.Equal(QuestState.ReadyToComplete, s.ActiveQuests[0].State);
            Assert.Equal(1, s.QuestAlertCount);
            double coinsBefore = s.Simulation.Coins;
            var r = s.CompleteQuest(id, T0, out var fail);
            Assert.NotNull(r);
            Assert.Null(fail);
            Assert.Equal(10 * s.Simulation.BaseCoinIncomePerMin(), s.Simulation.Coins - coinsBefore, 6);
            Assert.Empty(s.ActiveQuests);
        }
        Assert.Equal(5, ready.Count);
        Assert.Equal(5, s.LifetimeSnapshot.TotalQuestsCompleted);
        Assert.Contains("quest_1", unlockedStamps);
        Assert.Contains("quest_5", unlockedStamps);
    }

    [Fact]
    public void Session_DeliverGearsAndFuelDeductActualAmounts()
    {
        var s = NewSession(gears: 25.0);
        string g = s.ForceOfferQuest("gears_a")!;
        Assert.True(s.AcceptQuest(g));
        double coins = s.Simulation.Coins;
        Assert.NotNull(s.CompleteQuest(g, T0, out _));
        Assert.Equal(5.0, s.Simulation.Gears, 6);
        Assert.Equal(coins + 28.0, s.Simulation.Coins, 6);

        string g2 = s.ForceOfferQuest("gears_a")!;
        Assert.True(s.AcceptQuest(g2));
        Assert.Null(s.CompleteQuest(g2, T0, out var fail));
        Assert.Contains("톱니", fail);
        Assert.Equal(5.0, s.Simulation.Gears, 6);

        string f = s.ForceOfferQuest("fuel_a")!;
        Assert.True(s.AcceptQuest(f));
        double tank = s.Simulation.FuelTank;
        Assert.NotNull(s.CompleteQuest(f, T0, out _));
        Assert.Equal(tank - 0.3 * s.Simulation.TankCapacity, s.Simulation.FuelTank, 6);
        Assert.Equal(8.0, s.Simulation.Gears, 6);
    }

    [Fact]
    public void Session_AwayAndGarageFreezeQuestClocks()
    {
        var s = NewSession();
        string id = s.ForceOfferQuest("keys_a")!;
        s.SetAway(true);
        s.UpdateQuests(600.0, false, WeatherKind.Clear);
        Assert.Equal(1200.0, s.OfferedQuests[0].OfferRemainingSec);
        s.SetAway(false);
        s.UpdateQuests(600.0, false, WeatherKind.Clear);
        Assert.Equal(600.0, s.OfferedQuests[0].OfferRemainingSec);
        s.EnterOffline(T0);
        s.UpdateQuests(600.0, false, WeatherKind.Clear);
        Assert.Equal(id, s.OfferedQuests[0].InstanceId);
        Assert.Equal(600.0, s.OfferedQuests[0].OfferRemainingSec);
        Assert.Null(s.CompleteQuest(id, T0, out _));
    }

    [Fact]
    public void Snapshot_RoundTripsQuestStateAndCooldown()
    {
        var s = NewSession();
        string offered = s.ForceOfferQuest("focus_a")!;
        string keys = s.ForceOfferQuest("keys_a")!;
        Assert.True(s.AcceptQuest(keys));
        s.RecordDailyKeystrokes(42, T0);
        s.UpdateQuests(100.0, false, WeatherKind.Clear);

        var snap = s.CaptureSnapshot(T0);
        Assert.Single(snap.Companion!.OfferedQuests);
        Assert.Equal("focusSession", snap.Companion.OfferedQuests[0].Kind);
        Assert.Equal("offered", snap.Companion.OfferedQuests[0].State);
        Assert.Equal("active", snap.Companion.ActiveQuests[0].State);

        string json = SnapshotJson.Serialize(snap);
        var restored = GameSession.FromSnapshot(SnapshotJson.Deserialize(json), Array.Empty<StoryChapterData>());
        restored.AttachQuests(TestCatalog(), T0);
        Assert.Equal(offered, restored.OfferedQuests[0].InstanceId);
        Assert.Equal(1100.0, restored.OfferedQuests[0].OfferRemainingSec, 6);
        var active = restored.ActiveQuests[0];
        Assert.Equal(keys, active.InstanceId);
        Assert.Equal(42, active.Current);
        Assert.Equal(30 * 60.0 - 100.0, active.RemainingSec, 6);
    }

    [Fact]
    public void Snapshot_WithoutAttachKeepsRawQuestListsAndStaleSettingsDoNotRevertRuntime()
    {
        var raw = new QuestInstanceSnapshot("x#1", "unknown_in_this_build", "keystrokes", "active", 3, 10, 500.0, 0.0);
        var baseSession = new GameSession(new TrainSimulation(), new StoryEngine(Array.Empty<StoryChapterData>()), initialUtcNow: T0);
        var snap = baseSession.CaptureSnapshot(T0);
        snap = snap with { Companion = snap.Companion! with { ActiveQuests = new() { raw }, QuestSpawnCooldownSec = 321.0 } };

        // AttachQuests 전: 원본을 그대로 다시 저장한다.
        var notAttached = GameSession.FromSnapshot(snap, Array.Empty<StoryChapterData>());
        var again = notAttached.CaptureSnapshot(T0).Companion!;
        Assert.Equal(raw, again.ActiveQuests.Single());
        Assert.Equal(321.0, again.QuestSpawnCooldownSec);

        // Attach 뒤: 카탈로그에 없는 퀘스트는 버리고, 오래된 설정 스냅샷으로 진행 중 상태를 되돌리지 않는다.
        var s = NewSession();
        string id = s.ForceOfferQuest("keys_a")!;
        var stale = s.CompanionSettings with { OfferedQuests = new(), ActiveQuests = new() { raw } };
        s.UpdateCompanionSettings(stale);
        Assert.Equal(id, s.OfferedQuests.Single().InstanceId);
        Assert.Empty(s.ActiveQuests);
        Assert.Equal(id, s.CaptureSnapshot(T0).Companion!.OfferedQuests.Single().InstanceId);
    }

    [Fact]
    public void Restore_DropsUnknownMismatchedAndExpiredEntries()
    {
        var e = new PassengerQuestEngine();
        e.Restore(
            new[]
            {
                new QuestInstanceSnapshot("o1", "keys_a", "keystrokes", "offered", 0, 100, 0.0, 600.0),
                new QuestInstanceSnapshot("o2", "keys_a", "keystrokes", "offered", 0, 100, 0.0, 0.0),   // 만료
                new QuestInstanceSnapshot("o3", "keys_a", "focusSession", "offered", 0, 1, 0.0, 600.0), // 유형 불일치
            },
            new[]
            {
                new QuestInstanceSnapshot("a1", "rain_a", "witnessWeather", "readyToComplete", 10, 10, 0.0, 0.0),
                new QuestInstanceSnapshot("a2", "gone", "keystrokes", "active", 0, 10, 100.0, 0.0),
                new QuestInstanceSnapshot("o1", "keys_a", "keystrokes", "active", 0, 100, 100.0, 0.0),     // 중복 id
                new QuestInstanceSnapshot("a3", "keys_a", "keystrokes", "active", 500, 100, 99999.0, 0.0), // 클램프
            },
            99999.0,
            TestCatalog());
        Assert.Equal(new[] { "o1" }, e.BuildOfferedView().Select(q => q.InstanceId));
        var active = e.BuildActiveView();
        Assert.Equal(new[] { "a1", "a3" }, active.Select(q => q.InstanceId));
        Assert.Equal(100, active[1].Current);
        Assert.Equal(30 * 60.0, active[1].RemainingSec);
        Assert.Equal(PassengerQuestEngine.SpawnCooldownSeconds, e.CooldownRemainingSeconds);
    }

    [Fact]
    public void TrainSimulation_AddGearsOverflowsToSurplusAndSpendFuelNeverNegative()
    {
        var sim = new TrainSimulation();
        double cap = sim.GearStorageCapacity;
        sim.GrantResources(0.0, cap - 5.0);
        sim.AddGears(12.0);
        Assert.Equal(cap, sim.Gears, 6);
        Assert.Equal(7.0, sim.SurplusGears, 6);

        sim.SetFuelTank(10.0);
        Assert.False(sim.TrySpendFuel(10.5));
        Assert.Equal(10.0, sim.FuelTank, 6);
        Assert.True(sim.TrySpendFuel(10.0));
        Assert.Equal(0.0, sim.FuelTank, 6);
        Assert.False(sim.TrySpendFuel(double.NaN));
        Assert.False(sim.TrySpendGears(cap + 1.0));
    }
}
