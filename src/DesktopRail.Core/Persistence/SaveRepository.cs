namespace DesktopRail.Core.Persistence;

public enum SaveLoadKind
{
    Fresh,
    Loaded,
    RecoveredFromBackup,
    Corrupt,
    FutureSchema,
}

public sealed record SaveLoadResult(
    SaveLoadKind Kind,
    SaveGameSnapshot? Snapshot,
    string? Detail = null,
    string? QuarantinedAs = null);

/// <summary>
/// 세이브 로드·복구·격리·미래 스키마 보호·원자적 저장 정책(docs/PHASE3D_TECH.md 4.1절, L11).
/// </summary>
public sealed class SaveRepository
{
    public const string PrimaryFileName = "save.json";
    public const string BackupFileName = "save.json.bak";
    public const string LegacyUiSettingsFileName = "ui_settings.json";

    private readonly ISaveStore _store;

    public SaveRepository(ISaveStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>미래 스키마 파일을 감지하면 true. 이 상태에서는 기존 파일을 보호하기 위해 쓰기를 차단한다.</summary>
    public bool IsReadOnly { get; private set; }

    public SaveLoadResult Load(DateTimeOffset utcNow)
    {
        if (_store.Exists(PrimaryFileName))
        {
            var primaryAttempt = TryReadAndParse(PrimaryFileName);
            if (primaryAttempt.Kind == ParseKind.Ok)
                return new SaveLoadResult(SaveLoadKind.Loaded, primaryAttempt.Snapshot);

            if (primaryAttempt.Kind == ParseKind.FutureSchema)
            {
                IsReadOnly = true;
                return new SaveLoadResult(SaveLoadKind.FutureSchema, null, primaryAttempt.Error);
            }

            // 파싱 실패(0바이트·공백·손상 JSON·SchemaVersion < 1 등): 원본을 격리하고 .bak 복구 시도
            string corruptName = $"save.corrupt.{utcNow.ToUniversalTime():yyyyMMddHHmmss}.json";
            try
            {
                _store.Quarantine(PrimaryFileName, corruptName);
            }
            catch
            {
                // 격리 실패 시에도 .bak 복구 또는 새 게임으로 진행
            }

            if (_store.Exists(BackupFileName))
            {
                var bakAttempt = TryReadAndParse(BackupFileName);
                if (bakAttempt.Kind == ParseKind.Ok)
                    return new SaveLoadResult(SaveLoadKind.RecoveredFromBackup, bakAttempt.Snapshot, primaryAttempt.Error, corruptName);
                if (bakAttempt.Kind == ParseKind.FutureSchema)
                {
                    IsReadOnly = true;
                    return new SaveLoadResult(SaveLoadKind.FutureSchema, null, bakAttempt.Error, corruptName);
                }
            }

            return new SaveLoadResult(SaveLoadKind.Corrupt, null, primaryAttempt.Error, corruptName);
        }

        // save.json 없음 + .bak 있음 → .bak으로 복구 (.tmp만 남은 경우는 무시하고 Fresh)
        if (_store.Exists(BackupFileName))
        {
            var bakAttempt = TryReadAndParse(BackupFileName);
            if (bakAttempt.Kind == ParseKind.Ok)
                return new SaveLoadResult(SaveLoadKind.RecoveredFromBackup, bakAttempt.Snapshot);
            if (bakAttempt.Kind == ParseKind.FutureSchema)
            {
                IsReadOnly = true;
                return new SaveLoadResult(SaveLoadKind.FutureSchema, null, bakAttempt.Error);
            }
            return new SaveLoadResult(SaveLoadKind.Corrupt, null, bakAttempt.Error);
        }

        return new SaveLoadResult(SaveLoadKind.Fresh, null);
    }

    /// <summary>스냅샷을 직렬화해 원자적으로 저장한다. 읽기 전용(FutureSchema) 상태면 쓰지 않고 null을 반환한다.</summary>
    public string? Save(SaveGameSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (IsReadOnly) return null;

        string json = SnapshotJson.Serialize(snapshot);
        _store.WriteAtomic(PrimaryFileName, json);
        return json;
    }

    /// <summary>OS 종료 핸드셰이크 폴백용: 마지막으로 직렬화된 JSON을 그대로 원자적 저장한다.</summary>
    public bool WriteRawFallback(string? json)
    {
        if (IsReadOnly || string.IsNullOrWhiteSpace(json))
            return false;

        _store.WriteAtomic(PrimaryFileName, json);
        return true;
    }

    /// <summary>
    /// Fresh 시작 시 기존 user://ui_settings.json을 1회 읽기 위한 헬퍼(원본 파일은 지우지 않는다).
    /// 없거나 깨져 있으면 null을 반환한다.
    /// </summary>
    public UiSettingsSnapshot? TryReadLegacyUiSettings()
    {
        if (!_store.Exists(LegacyUiSettingsFileName))
            return null;

        try
        {
            string? text = _store.ReadText(LegacyUiSettingsFileName);
            return text is null ? null : SnapshotJson.DeserializeUiSettings(text);
        }
        catch
        {
            return null;
        }
    }

    private enum ParseKind { Ok, Corrupt, FutureSchema }

    private readonly record struct ParseAttempt(ParseKind Kind, SaveGameSnapshot? Snapshot, string? Error);

    private ParseAttempt TryReadAndParse(string fileName)
    {
        try
        {
            string? text = _store.ReadText(fileName);
            if (string.IsNullOrWhiteSpace(text))
                return new ParseAttempt(ParseKind.Corrupt, null, $"{fileName} is empty.");
            var snapshot = SnapshotJson.Deserialize(text);
            return new ParseAttempt(ParseKind.Ok, snapshot, null);
        }
        catch (NotSupportedException ex)
        {
            return new ParseAttempt(ParseKind.FutureSchema, null, ex.Message);
        }
        catch (Exception ex)
        {
            return new ParseAttempt(ParseKind.Corrupt, null, ex.Message);
        }
    }
}
