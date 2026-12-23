using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core;

public sealed record ZoneSnapshot(ZoneType Zone, int Level, int Cabins);

public sealed record CrewMemberSnapshot(
    string Id,
    string Name,
    CrewKind Kind,
    bool IsPlacementSettled,
    ZoneType? AssignedZone);

public sealed record TrainStateSnapshot
{
    public int Section { get; init; }
    public int MaxUnlockedSection { get; init; }
    public int CurrentStationIndex { get; init; }
    public bool IsFirstStop { get; init; } = true;
    public int TotalStops { get; init; }
    public int SectionStops { get; init; }
    public int StallCount { get; init; }

    public double Coins { get; init; }
    public double Gears { get; init; }
    public double FuelTank { get; init; }
    public double SurplusFuel { get; init; }
    public double SurplusGears { get; init; }
    public double DistanceProgress { get; init; }

    public TrainMotionState MotionState { get; init; } = TrainMotionState.Running;
    public double DwellRemainingSeconds { get; init; }
    public bool StayOnNextStation { get; init; }
    public double ElapsedSeconds { get; init; }

     public double InnBuffWeightedSum { get; init; }
    public double InnBuffWeightedSeconds { get; init; }

     public double PendingOfflineFuel { get; init; }
    public double PendingOfflineGears { get; init; }
    public double PendingOfflineCoins { get; init; }
    public double PendingOfflineSeconds { get; init; }

    public List<ZoneSnapshot> Zones { get; init; } = new();
    public List<ZoneType> QueuedCabinZones { get; init; } = new();
    public List<CrewMemberSnapshot> Crew { get; init; } = new();
    public StationArrivalSummary? LastArrival { get; init; }

      public double TotalDistanceUnits { get; init; }
    public double StallElapsedSeconds { get; init; }
    [JsonConverter(typeof(LenientEnumConverter<StallReason>))]
    public StallReason CurrentStallReason { get; init; } = StallReason.None;
    public double OverloadRemainingSeconds { get; init; }
    [JsonConverter(typeof(LenientNullableEnumConverter<WeatherKind>))]
    public WeatherKind? PendingTunedWeather { get; init; }
}

public sealed record ActiveStoryProgress(string StoryId, int CurrentStep, bool IsCurrentStepConfirmed = false);

public sealed record ChapterProgressSnapshot
{
    public ActiveStoryProgress? ActiveStory { get; init; }
    public int AmbientCursor { get; init; }
     public Dictionary<string, int> StoryConfirmedAtStop { get; init; } = new();
     public Dictionary<string, int> EventConfirmedAtStop { get; init; } = new();
     public string? PendingCoreEntryId { get; init; }
}

public sealed record JournalEntry(
    string EntryId,
    string SourceId,
    NarrativeKind Kind,
    string Title,
    List<DialogueLine> Lines,
    double OccurredAtElapsedSeconds,
    bool IsRead);

public sealed record StoryStateSnapshot
{
    public const double DefaultLastAlertElapsedSeconds = -1e9;

    public string GirlMoodState { get; init; } = "emotionless";
    public int MemoryFragments { get; init; }
    public List<string> FiredEventIds { get; init; } = new();
    public List<string> CompletedStoryIds { get; init; } = new();
    public List<string> CollectedMaterials { get; init; } = new();
    public List<string> UnlockedEmotionIds { get; init; } = new();
    public List<string> Flags { get; init; } = new();
    public List<string> PendingCutsceneIds { get; init; } = new();
    public List<string> ViewedCodexIds { get; init; } = new();
     public List<string> PendingStoryDialogueIds { get; init; } = new();
    public List<JournalEntry> Journal { get; init; } = new();
    public double LastAlertElapsedSeconds { get; init; } = DefaultLastAlertElapsedSeconds;
    public Dictionary<string, ChapterProgressSnapshot> ChapterProgress { get; init; } = new();
}

public sealed record AudioSettingsSnapshot(
    float AsmrVolume = 0.7f,
    bool AsmrMuted = false,
    float BgmVolume = 0.5f,
    bool BgmMuted = false,
    float SfxVolume = 0.8f,
    bool SfxMuted = false,
    bool KeyClickSfx = false)
{
     public float AsmrRailVolume { get; init; } = 1.0f;
    public float AsmrRainVolume { get; init; } = 0.0f;
    public float AsmrFireboxVolume { get; init; } = 0.0f;
    public float AsmrClocktowerVolume { get; init; } = 0.0f;
    public float AsmrNightWindVolume { get; init; } = 0.0f;
    public bool AsmrRainWeatherLink { get; init; } = true;
}

public sealed record UiSettingsSnapshot(
    int ExteriorHeightPercent = 45,
    bool AlwaysOnTop = true,
    int? CollapsedTabX = null,
    int? CollapsedTabY = null,
    int? MediumViewX = null,
    int? MediumViewY = null);

public sealed record SaveGameSnapshot
{
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public DateTimeOffset SavedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? OfflineSinceUtc { get; init; }
    public TrainStateSnapshot Train { get; init; } = new();
    public StoryStateSnapshot Story { get; init; } = new();
    public AudioSettingsSnapshot Audio { get; init; } = new();
    public UiSettingsSnapshot Ui { get; init; } = new();
     public CompanionStateSnapshot? Companion { get; init; }
}

public static partial class SnapshotJson
{
    public static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var opt = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        opt.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return opt;
    }

    public static string Serialize(SaveGameSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sanitized = Sanitize(snapshot);
        return JsonSerializer.Serialize(sanitized, Options);
    }

    public static SaveGameSnapshot Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Save JSON must not be empty.");

                  int? declaredVersion = PeekSchemaVersion(json);
        if (declaredVersion > SaveGameSnapshot.CurrentSchemaVersion)
            throw new NotSupportedException(
                $"Save schema version {declaredVersion} is newer than supported version {SaveGameSnapshot.CurrentSchemaVersion}.");

        SaveGameSnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<SaveGameSnapshot>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Failed to parse save JSON: {ex.Message}", ex);
        }

        if (snapshot is null)
            throw new InvalidDataException("Save JSON deserialized to null.");

        if (snapshot.SchemaVersion > SaveGameSnapshot.CurrentSchemaVersion)
            throw new NotSupportedException(
                $"Save schema version {snapshot.SchemaVersion} is newer than supported version {SaveGameSnapshot.CurrentSchemaVersion}.");

        if (snapshot.SchemaVersion < 1)
            throw new InvalidDataException($"Invalid save schema version: {snapshot.SchemaVersion}.");

             return Sanitize(snapshot);
    }

    private static readonly JsonDocumentOptions PeekOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

     internal static int? PeekSchemaVersion(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, PeekOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!string.Equals(prop.Name, "schemaVersion", StringComparison.OrdinalIgnoreCase)) continue;
                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out int v)) return v;
                return null;
            }
            return null;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Failed to parse save JSON: {ex.Message}", ex);
        }
    }

        public static string SerializeUiSettings(UiSettingsSnapshot settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonSerializer.Serialize(SanitizeUi(settings), Options);
    }

    public static UiSettingsSnapshot? DeserializeUiSettings(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var s = JsonSerializer.Deserialize<UiSettingsSnapshot>(json, Options);
            return s is null ? null : SanitizeUi(s);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static UiSettingsSnapshot SanitizeUi(UiSettingsSnapshot u) => u with
    {
        ExteriorHeightPercent = SanitizeExteriorHeightPercent(u.ExteriorHeightPercent),
             CollapsedTabX = u.CollapsedTabX.HasValue && u.CollapsedTabY.HasValue ? u.CollapsedTabX : null,
        CollapsedTabY = u.CollapsedTabX.HasValue && u.CollapsedTabY.HasValue ? u.CollapsedTabY : null,
        MediumViewX = u.MediumViewX.HasValue && u.MediumViewY.HasValue ? u.MediumViewX : null,
        MediumViewY = u.MediumViewX.HasValue && u.MediumViewY.HasValue ? u.MediumViewY : null,
    };

    public static double SanitizeFinite(double value, double fallback = 0.0) =>
        double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;

    public static double SanitizeNonNegative(double value, double fallback = 0.0)
    {
        double finite = SanitizeFinite(value, fallback);
        return finite < 0.0 ? 0.0 : finite;
    }

    public static float SanitizeVolume(float value, float fallback = 0.5f)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return fallback;
        return Math.Clamp(value, 0f, 1f);
    }

    public static int SanitizeExteriorHeightPercent(int value)
    {
        int snapped = (int)Math.Round(value / 5.0, MidpointRounding.AwayFromZero) * 5;
        return Math.Clamp(snapped, 40, 60);
    }

    private static SaveGameSnapshot Sanitize(SaveGameSnapshot s)
    {
        var t = s.Train ?? new TrainStateSnapshot();
        var st = s.Story ?? new StoryStateSnapshot();
        var a = s.Audio ?? new AudioSettingsSnapshot();
        var u = s.Ui ?? new UiSettingsSnapshot();

        var cleanZones = (t.Zones ?? new())
            .Where(z => z is not null)
            .ToList();
        var cleanCrew = (t.Crew ?? new())
            .Where(c => c is not null)
            .ToList();

        var cleanTrain = t with
        {
            Coins = SanitizeNonNegative(t.Coins),
            Gears = SanitizeNonNegative(t.Gears),
            FuelTank = SanitizeNonNegative(t.FuelTank),
            SurplusFuel = SanitizeNonNegative(t.SurplusFuel),
            SurplusGears = SanitizeNonNegative(t.SurplusGears),
            DistanceProgress = SanitizeNonNegative(t.DistanceProgress),
            DwellRemainingSeconds = SanitizeNonNegative(t.DwellRemainingSeconds),
            ElapsedSeconds = SanitizeNonNegative(t.ElapsedSeconds),
            InnBuffWeightedSum = SanitizeNonNegative(t.InnBuffWeightedSum),
            InnBuffWeightedSeconds = SanitizeNonNegative(t.InnBuffWeightedSeconds),
            PendingOfflineFuel = SanitizeNonNegative(t.PendingOfflineFuel),
            PendingOfflineGears = SanitizeNonNegative(t.PendingOfflineGears),
            PendingOfflineCoins = SanitizeNonNegative(t.PendingOfflineCoins),
            PendingOfflineSeconds = SanitizeNonNegative(t.PendingOfflineSeconds),
            TotalDistanceUnits = SanitizeNonNegative(t.TotalDistanceUnits),
            StallElapsedSeconds = SanitizeNonNegative(t.StallElapsedSeconds),
            CurrentStallReason = Enum.IsDefined(t.CurrentStallReason) ? t.CurrentStallReason : StallReason.None,
            OverloadRemainingSeconds = SanitizeNonNegative(t.OverloadRemainingSeconds),
            PendingTunedWeather = t.PendingTunedWeather is { } ptw && Enum.IsDefined(ptw) && ptw != WeatherKind.Clear ? ptw : null,
            Zones = cleanZones,
            QueuedCabinZones = (t.QueuedCabinZones ?? new()).Where(z => Enum.IsDefined(z) && z != ZoneType.Engine).Distinct().ToList(),
            Crew = cleanCrew,
                     LastArrival = t.LastArrival is null
                ? null
                : t.LastArrival with
                {
                    StationName = t.LastArrival.StationName ?? "",
                    FareEarned = SanitizeNonNegative(t.LastArrival.FareEarned),
                    FuelSoldCoins = SanitizeNonNegative(t.LastArrival.FuelSoldCoins),
                    OccupancyRate = SanitizeNonNegative(t.LastArrival.OccupancyRate),
                    AverageInnBuff = SanitizeNonNegative(t.LastArrival.AverageInnBuff, 1.0),
                    GearSoldCoins = SanitizeNonNegative(t.LastArrival.GearSoldCoins),
                },
        };

        var cleanJournal = (st.Journal ?? new())
            .Where(j => j is not null && !string.IsNullOrWhiteSpace(j.EntryId))
            .Select(j => j with
            {
                SourceId = j.SourceId ?? "",
                Title = j.Title ?? "",
                Lines = (j.Lines ?? new())
                    .Where(l => l is not null)
                    .Select(l => l with
                    {
                        DurationSec = l.DurationSec is { } d ? SanitizeNonNegative(d, 6.0) : null,
                    })
                    .ToList(),
                OccurredAtElapsedSeconds = SanitizeNonNegative(j.OccurredAtElapsedSeconds),
            })
            .ToList();

        var cleanChapterProgress = new Dictionary<string, ChapterProgressSnapshot>(StringComparer.Ordinal);
        if (st.ChapterProgress is not null)
        {
            foreach (var (chId, prog) in st.ChapterProgress)
            {
                if (string.IsNullOrWhiteSpace(chId) || prog is null) continue;
                cleanChapterProgress[chId] = prog with
                {
                    AmbientCursor = Math.Max(0, prog.AmbientCursor),
                    StoryConfirmedAtStop = (prog.StoryConfirmedAtStop ?? new())
                        .Where(kv => !string.IsNullOrWhiteSpace(kv.Key))
                        .ToDictionary(kv => kv.Key, kv => Math.Max(0, kv.Value), StringComparer.Ordinal),
                    PendingCoreEntryId = string.IsNullOrWhiteSpace(prog.PendingCoreEntryId) ? null : prog.PendingCoreEntryId.Trim(),
                    EventConfirmedAtStop = (prog.EventConfirmedAtStop ?? new())
                        .Where(kv => !string.IsNullOrWhiteSpace(kv.Key))
                        .ToDictionary(kv => kv.Key, kv => Math.Max(0, kv.Value), StringComparer.Ordinal),
                };
            }
        }

        var cleanStory = st with
        {
            GirlMoodState = string.IsNullOrWhiteSpace(st.GirlMoodState) ? "emotionless" : st.GirlMoodState,
            MemoryFragments = Math.Max(0, st.MemoryFragments),
            FiredEventIds = (st.FiredEventIds ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
            CompletedStoryIds = (st.CompletedStoryIds ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
            CollectedMaterials = (st.CollectedMaterials ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
            UnlockedEmotionIds = (st.UnlockedEmotionIds ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
            Flags = (st.Flags ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
            PendingCutsceneIds = (st.PendingCutsceneIds ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
            ViewedCodexIds = (st.ViewedCodexIds ?? new())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList(),
            PendingStoryDialogueIds = (st.PendingStoryDialogueIds ?? new())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList(),
            Journal = cleanJournal,
            LastAlertElapsedSeconds = SanitizeFinite(st.LastAlertElapsedSeconds, StoryStateSnapshot.DefaultLastAlertElapsedSeconds),
            ChapterProgress = cleanChapterProgress,
        };

        var cleanAudio = a with
        {
            AsmrVolume = SanitizeVolume(a.AsmrVolume, 0.7f),
            BgmVolume = SanitizeVolume(a.BgmVolume, 0.5f),
            SfxVolume = SanitizeVolume(a.SfxVolume, 0.8f),
            AsmrRailVolume = SanitizeVolume(a.AsmrRailVolume, 1.0f),
            AsmrRainVolume = SanitizeVolume(a.AsmrRainVolume, 0.0f),
            AsmrFireboxVolume = SanitizeVolume(a.AsmrFireboxVolume, 0.0f),
            AsmrClocktowerVolume = SanitizeVolume(a.AsmrClocktowerVolume, 0.0f),
            AsmrNightWindVolume = SanitizeVolume(a.AsmrNightWindVolume, 0.0f),
        };

        var cleanUi = SanitizeUi(u);
        var cleanCompanion = SanitizeCompanion(s.Companion);
        if (s.SchemaVersion <= 2)
            cleanCompanion = MigrateCompanionFromV2(cleanCompanion);

        return s with
        {
            SchemaVersion = SaveGameSnapshot.CurrentSchemaVersion,
            Train = cleanTrain,
            Story = cleanStory,
            Audio = cleanAudio,
            Ui = cleanUi,
            Companion = cleanCompanion,
        };
    }
}
