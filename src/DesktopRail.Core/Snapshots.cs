using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopRail.Core.Companion;
using DesktopRail.Core.Story;

namespace DesktopRail.Core;

/// <summary>열차 구역 직렬화 스냅샷(PHASE3E_TECH 5.3절).</summary>
public sealed record ZoneSnapshot(ZoneType Zone, int Level, int Cabins);

/// <summary>승무원 직렬화 스냅샷(구역 단위 배치).</summary>
public sealed record CrewMemberSnapshot(
    string Id,
    string Name,
    CrewKind Kind,
    bool IsPlacementSettled,
    ZoneType? AssignedZone);

/// <summary>TrainSimulation 직렬화 스냅샷(버전은 최상위 SaveGameSnapshot에서 단일 관리, M5).</summary>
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

    // 구간 도중 저장·재실행 시 그룹 3 구간 평균 버프 보존
    public double InnBuffWeightedSum { get; init; }
    public double InnBuffWeightedSeconds { get; init; }

    // 밤사이 정산 미수령분 보존
    public double PendingOfflineFuel { get; init; }
    public double PendingOfflineGears { get; init; }
    public double PendingOfflineCoins { get; init; }
    public double PendingOfflineSeconds { get; init; }

    public List<ZoneSnapshot> Zones { get; init; } = new();
    public List<ZoneType> QueuedCabinZones { get; init; } = new();
    public List<CrewMemberSnapshot> Crew { get; init; } = new();
    public StationArrivalSummary? LastArrival { get; init; }

    // ── v3 (COMPANION_V2_TECH 8.1절). TotalDistanceUnits만 단위 ①부터 누적하고, 나머지는 단위 ②에서 동작을 붙인다 ──
    /// <summary>평생 누적 운행 거리(정차 사이 거리 단위). 누적 통계가 이 값을 그대로 파생해 쓴다(7.1절).</summary>
    public double TotalDistanceUnits { get; init; }
    public double StallElapsedSeconds { get; init; }
    [JsonConverter(typeof(LenientEnumConverter<StallReason>))]
    public StallReason CurrentStallReason { get; init; } = StallReason.None;
    public double OverloadRemainingSeconds { get; init; }
    [JsonConverter(typeof(LenientNullableEnumConverter<WeatherKind>))]
    public WeatherKind? PendingTunedWeather { get; init; }
}

/// <summary>
/// 진행 중인 핵심 사연 위치. IsCurrentStepConfirmed: 지금 단계를 사용자가 확인(읽음)했는지.
/// 도착으로 단계가 전달되면 false, 확인하면 true이고, true일 때만 다음 도착에서 다음 단계로 간다(PHASE3E_TECH 3.1a절).
/// </summary>
public sealed record ActiveStoryProgress(string StoryId, int CurrentStep, bool IsCurrentStepConfirmed = false);

/// <summary>장별 스토리 진행 상태(M8 다장 확장 대비).</summary>
public sealed record ChapterProgressSnapshot
{
    public ActiveStoryProgress? ActiveStory { get; init; }
    public int AmbientCursor { get; init; }
    /// <summary>사연 ID → 그 사연의 마지막 단계를 확인한 구간 정차 번호(SectionStops). 다음 사연 시작·사연에 묶인 이벤트가 쓴다(3.2·3.3절).</summary>
    public Dictionary<string, int> StoryConfirmedAtStop { get; init; } = new();
    /// <summary>이벤트 ID → 그 이벤트의 스토리 대화를 확인한 구간 정차 번호. afterEventConfirmed 트리거가 쓴다.</summary>
    public Dictionary<string, int> EventConfirmedAtStop { get; init; } = new();
    /// <summary>D7: 마지막으로 띄운 핵심 대화 항목 ID(아직 읽지 않았으면 다음 핵심 대화를 기다린다). 없으면 null.</summary>
    public string? PendingCoreEntryId { get; init; }
}

/// <summary>놓친 대사 일지 항목.</summary>
public sealed record JournalEntry(
    string EntryId,
    string SourceId,
    NarrativeKind Kind,
    string Title,
    List<DialogueLine> Lines,
    double OccurredAtElapsedSeconds,
    bool IsRead);

/// <summary>StoryEngine 직렬화 스냅샷(전역 상태와 장별 상태 분리, M8).</summary>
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
    /// <summary>확인 대기 중인 스토리 대화 ID(큐 순서 유지, 15.4절). 구 세이브는 빈 리스트로 하위 호환.</summary>
    public List<string> PendingStoryDialogueIds { get; init; } = new();
    public List<JournalEntry> Journal { get; init; } = new();
    public double LastAlertElapsedSeconds { get; init; } = DefaultLastAlertElapsedSeconds;
    public Dictionary<string, ChapterProgressSnapshot> ChapterProgress { get; init; } = new();
}

/// <summary>3채널 오디오 설정 스냅샷(GDD 6.2).</summary>
public sealed record AudioSettingsSnapshot(
    float AsmrVolume = 0.7f,
    bool AsmrMuted = false,
    float BgmVolume = 0.5f,
    bool BgmMuted = false,
    float SfxVolume = 0.8f,
    bool SfxMuted = false,
    bool KeyClickSfx = false)
{
    // ── v3 5채널 ASMR(COMPANION_V2_TECH 2.4·8.1절). 단위 ①에서는 저장·복원·정규화만 한다 ──
    public float AsmrRailVolume { get; init; } = 1.0f;
    public float AsmrRainVolume { get; init; } = 0.0f;
    public float AsmrFireboxVolume { get; init; } = 0.0f;
    public float AsmrClocktowerVolume { get; init; } = 0.0f;
    public float AsmrNightWindVolume { get; init; } = 0.0f;
    public bool AsmrRainWeatherLink { get; init; } = true;
}

/// <summary>
/// UI 설정 스냅샷.
/// - ExteriorHeightPercent: 패널 5탭·외부 주행 공용 확장 창 높이(40~60%, 기본 45%).
/// - CollapsedTabX/Y: 최소화 뷰(접힘 미니 탭)를 드래그로 옮긴 위치(Godot 화면 좌표, 창 왼쪽 위). 없으면 기본 위치(기본 모니터 오른쪽 아래).
/// 예전 세이브의 normalBarPassThrough(일반 뷰 반투명 토글, 2026-11-26 제거)는 읽어도 무시한다(알 수 없는 키는 건너뜀).
/// </summary>
public sealed record UiSettingsSnapshot(
    int ExteriorHeightPercent = 45,
    bool AlwaysOnTop = true,
    int? CollapsedTabX = null,
    int? CollapsedTabY = null,
    int? MediumViewX = null,
    int? MediumViewY = null);

/// <summary>
/// 통합 세이브 루트 스냅샷. SchemaVersion은 이 최상위 객체 한 곳에서만 관리한다(M5).
/// OfflineSinceUtc는 차고 진입·절전·종료 오프라인 기준 시각을 단일화한다(H2).
/// </summary>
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
    /// <summary>장기 동반자 콘텐츠 상태(v2 추가). 구 v1 세이브 로드 시 null이며 기본값으로 초기화된다.</summary>
    public CompanionStateSnapshot? Companion { get; init; }
}

/// <summary>
/// Core 전체의 단일 System.Text.Json 직렬화 규칙(M5).
/// 문자열 열거형, camelCase, 주석/후행 쉼표 허용, 비유한 숫자 정화를 통일한다.
/// </summary>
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

        // COMPANION_V2_TECH 1.4절 2항: 전체 역직렬화 전에 최상위 schemaVersion만 먼저 읽어
        // 미래 세이브는 모르는 필드·열거형 때문에 Corrupt로 격리되기 전에 FutureSchema로 보호한다.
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

        // M-1 & L-5: Deserialize 시 null 하위 객체·null 리스트 항목·비유한값·범위 이탈을 일괄 정규화
        return Sanitize(snapshot);
    }

    private static readonly JsonDocumentOptions PeekOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>최상위 schemaVersion 숫자만 읽는다(대소문자 무시). 없거나 숫자가 아니면 null, JSON이 깨졌으면 InvalidDataException.</summary>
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

    /// <summary>
    /// UI 설정만 따로 저장·읽기(Phase 3D 통합 세이브 전까지 user://ui_settings.json에 쓴다).
    /// 깨진 파일은 null을 돌려 기본값으로 시작하게 한다.
    /// </summary>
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
        // 한쪽 좌표만 있으면 위치 없음으로 본다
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
            // 8.2절 2항: 새 객체를 필드 나열로 만들지 않고 with 복사식으로 정규화해 필드가 늘어도 값이 버려지지 않게 한다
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
