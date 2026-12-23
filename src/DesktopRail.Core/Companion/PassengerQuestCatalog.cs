using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopRail.Core.Story;

namespace DesktopRail.Core.Companion;

public sealed class PassengerQuestCatalog
{
    public const int MinDurationMinutes = 20;
    public const int MaxDurationMinutes = 60;
    public const int MinStoryLines = 3;
    public const int MaxStoryLines = 5;
    public const int MinStoryChoices = 2;
    public const int MaxStoryChoices = 3;
     public const int MaxLineLength = 58;
    public const int MaxTitleLength = 16;
    public const int MaxPassengerNameLength = 12;
     public const double MinStationPriceFactor = 0.8;
    public const double MaxStationPriceFactor = 1.3;
     public const double MaxRewardFuelRatio = 0.50;

     public static double TankLv1 => EconomyRules.FuelPerMin * 60.0 * EconomyRules.TankHours;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly Dictionary<string, PassengerQuestDef> _byId;

    public PassengerQuestCatalog(IReadOnlyList<PassengerQuestDef> entries)
    {
        Entries = entries ?? Array.Empty<PassengerQuestDef>();
        _byId = Entries.ToDictionary(x => x.Id, StringComparer.Ordinal);
    }

    public static PassengerQuestCatalog Empty { get; } = new(Array.Empty<PassengerQuestDef>());

    public IReadOnlyList<PassengerQuestDef> Entries { get; }

    public PassengerQuestDef? FindById(string? id) =>
        id is not null && _byId.TryGetValue(id, out var d) ? d : null;

    public static PassengerQuestCatalog LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Passenger quest JSON is empty.");
        PassengerQuestData data;
        try
        {
            data = JsonSerializer.Deserialize<PassengerQuestData>(json, JsonOptions)
                ?? throw new InvalidDataException("Failed to deserialize passenger quest JSON.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"Invalid passenger quest JSON: {e.Message}", e);
        }
        Validate(data);
        return new PassengerQuestCatalog(data.Quests.AsReadOnly());
    }

    public static PassengerQuestCatalog LoadFromFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Passenger quest file not found: {path}", path);
        return LoadFromJson(File.ReadAllText(path));
    }

     public static double MinDeliverCoins(PassengerQuestDef q) => q.DeliverResource switch
    {
        DeliverResourceKind.Gears => q.DeliverAmount * EconomyRules.GearSellBasePrice * MinStationPriceFactor,
        DeliverResourceKind.Fuel => q.DeliverAmount * TankLv1 * EconomyRules.FuelSellPrice,
        _ => 0.0,
    };

     public static double MaxRewardCoins(PassengerQuestDef q) =>
        q.Reward.FixedCoins
        + q.Reward.FuelRatio * TankLv1 * EconomyRules.FuelBuyBasePrice * MaxStationPriceFactor
        + q.Reward.Gears * EconomyRules.GearSellBasePrice * MaxStationPriceFactor;

    public static void Validate(PassengerQuestData data)
    {
        if (data.SchemaVersion != 1)
            throw new InvalidDataException($"Unsupported passenger quest schemaVersion: {data.SchemaVersion}");
        if (data.Quests is null || data.Quests.Count == 0)
            throw new InvalidDataException("Passenger quest catalog must contain at least one quest.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var q in data.Quests)
        {
            if (q is null || string.IsNullOrWhiteSpace(q.Id))
                throw new InvalidDataException("Passenger quest id is required.");
            if (!ids.Add(q.Id))
                throw new InvalidDataException($"Duplicate passenger quest id: '{q.Id}'.");
            ValidateOne(q);
        }
    }

    private static void ValidateOne(PassengerQuestDef q)
    {
        string id = q.Id;
        if (!Enum.IsDefined(q.Kind))
            throw new InvalidDataException($"Quest '{id}' has unknown kind.");
        RequireText(id, "title", q.Title, MaxTitleLength);
        RequireText(id, "passengerName", q.PassengerName, MaxPassengerNameLength);
        RequireText(id, "description", q.Description, MaxLineLength);
        RequireText(id, "completionNote", q.CompletionNote, MaxLineLength);
        if (q.PortraitKey is not null && string.IsNullOrWhiteSpace(q.PortraitKey))
            throw new InvalidDataException($"Quest '{id}' portraitKey must be null or non-empty.");
        if (q.Target < 1)
            throw new InvalidDataException($"Quest '{id}' target must be >= 1.");
        if (q.MaxDurationMinutes < MinDurationMinutes || q.MaxDurationMinutes > MaxDurationMinutes)
            throw new InvalidDataException($"Quest '{id}' maxDurationMinutes must be {MinDurationMinutes}..{MaxDurationMinutes}.");
        if (q.MinSection < 0)
            throw new InvalidDataException($"Quest '{id}' minSection must be >= 0.");
        ValidateReward(q);

             bool isWitness = q.Kind == QuestKind.WitnessWeather;
        if (isWitness && (q.WeatherKind is null || q.WeatherKind == WeatherKind.Clear || !Enum.IsDefined(q.WeatherKind.Value)))
            throw new InvalidDataException($"Quest '{id}' (witnessWeather) needs a non-clear weatherKind.");
        if (!isWitness && q.WeatherKind is not null)
            throw new InvalidDataException($"Quest '{id}' weatherKind is only allowed for witnessWeather.");

        if (q.Kind == QuestKind.DeliverResource)
            ValidateDeliver(q);
        else if (q.DeliverResource != DeliverResourceKind.None || q.DeliverAmount != 0.0)
            throw new InvalidDataException($"Quest '{id}' deliverResource/deliverAmount are only allowed for deliverResource.");

        if (q.Kind == QuestKind.ListenStory)
            ValidateStory(q);
        else if (q.StoryLines is not null || q.StoryChoices is not null)
            throw new InvalidDataException($"Quest '{id}' storyLines/storyChoices are only allowed for listenStory.");
    }

    private static void ValidateReward(PassengerQuestDef q)
    {
        var r = q.Reward ?? throw new InvalidDataException($"Quest '{q.Id}' has no reward.");
        foreach (var (name, v) in new[] { ("coinsMinutes", r.CoinsMinutes), ("fixedCoins", r.FixedCoins), ("fuelRatio", r.FuelRatio), ("gears", r.Gears) })
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0.0)
                throw new InvalidDataException($"Quest '{q.Id}' reward.{name} must be a finite non-negative number.");
        }
        if (r.FuelRatio > MaxRewardFuelRatio)
            throw new InvalidDataException($"Quest '{q.Id}' reward.fuelRatio must be <= {MaxRewardFuelRatio}.");
        if (r.CoinsMinutes + r.FixedCoins + r.FuelRatio + r.Gears <= 0.0)
            throw new InvalidDataException($"Quest '{q.Id}' must give some reward.");
    }

    private static void ValidateDeliver(PassengerQuestDef q)
    {
        string id = q.Id;
        if (q.DeliverResource == DeliverResourceKind.None || !Enum.IsDefined(q.DeliverResource))
            throw new InvalidDataException($"Quest '{id}' (deliverResource) needs deliverResource gears or fuel.");
        if (double.IsNaN(q.DeliverAmount) || double.IsInfinity(q.DeliverAmount) || q.DeliverAmount <= 0.0)
            throw new InvalidDataException($"Quest '{id}' deliverAmount must be positive.");
        if (q.DeliverResource == DeliverResourceKind.Fuel && q.DeliverAmount > 1.0)
            throw new InvalidDataException($"Quest '{id}' fuel deliverAmount is a tank ratio and must be <= 1.");
             if (q.Reward.CoinsMinutes != 0.0)
            throw new InvalidDataException($"Quest '{id}' (deliverResource) must not use reward.coinsMinutes.");
             if (q.Reward.FuelRatio != 0.0)
            throw new InvalidDataException($"Quest '{id}' (deliverResource) must not use reward.fuelRatio.");
        if (q.DeliverResource == DeliverResourceKind.Gears && q.Reward.Gears != 0.0)
            throw new InvalidDataException($"Quest '{id}' delivers gears and must not reward gears.");
        if (q.DeliverResource == DeliverResourceKind.Fuel && q.Reward.FuelRatio != 0.0)
            throw new InvalidDataException($"Quest '{id}' delivers fuel and must not reward fuel.");
        double minDeliver = MinDeliverCoins(q);
        double maxReward = MaxRewardCoins(q);
        if (!(maxReward < minDeliver))
            throw new InvalidDataException(
                $"Quest '{id}' reward value {maxReward:0.##} must be less than delivered value {minDeliver:0.##} (arbitrage).");
    }

    private static void ValidateStory(PassengerQuestDef q)
    {
        string id = q.Id;
        var lines = q.StoryLines;
        if (lines is null || lines.Count < MinStoryLines || lines.Count > MaxStoryLines)
            throw new InvalidDataException($"Quest '{id}' (listenStory) needs {MinStoryLines}~{MaxStoryLines} storyLines.");
        foreach (var line in lines)
            ValidateLine(id, line);

        var choices = q.StoryChoices;
        if (choices is null || choices.Count < MinStoryChoices || choices.Count > MaxStoryChoices)
            throw new InvalidDataException($"Quest '{id}' (listenStory) needs {MinStoryChoices}~{MaxStoryChoices} storyChoices.");
        var choiceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in choices)
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Id) || !choiceIds.Add(c.Id))
                throw new InvalidDataException($"Quest '{id}' has an empty or duplicate choice id.");
            RequireText(id, $"choice '{c.Id}' label", c.Label, GirlChatCatalog.MaxChoiceLabelLength);
            if (c.SuggestedAction is not null)
                throw new InvalidDataException($"Quest '{id}' choice '{c.Id}' suggestedAction must be null.");
            if (c.ReplyLines is null || c.ReplyLines.Count == 0)
                throw new InvalidDataException($"Quest '{id}' choice '{c.Id}' has no reply lines.");
            foreach (var line in c.ReplyLines)
                ValidateLine(id, line);
        }
    }

    private static void ValidateLine(string id, DialogueLine? line)
    {
        if (line is null || string.IsNullOrWhiteSpace(line.Speaker))
            throw new InvalidDataException($"Quest '{id}' has a story line without speaker.");
        RequireText(id, "story line", line.Text, MaxLineLength);
    }

    private static void RequireText(string id, string field, string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidDataException($"Quest '{id}' {field} is required.");
        if (text.Length > maxLength)
            throw new InvalidDataException($"Quest '{id}' {field} exceeds {maxLength} chars ({text.Length}).");
        if (ContainsEmoji(text))
            throw new InvalidDataException($"Quest '{id}' {field} must not contain color emoji.");
    }

        public static bool ContainsEmoji(string text)
    {
        foreach (char ch in text)
        {
            if (char.IsSurrogate(ch)) return true;
            if (ch is >= '☀' and <= '➿') return true;
            if (ch is '️' or '‍') return true;
        }
        return false;
    }
}
