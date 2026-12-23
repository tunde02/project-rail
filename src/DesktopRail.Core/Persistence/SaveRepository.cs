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

                     string corruptName = $"save.corrupt.{utcNow.ToUniversalTime():yyyyMMddHHmmss}.json";
            try
            {
                _store.Quarantine(PrimaryFileName, corruptName);
            }
            catch
            {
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

     public string? Save(SaveGameSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (IsReadOnly) return null;

        string json = SnapshotJson.Serialize(snapshot);
        _store.WriteAtomic(PrimaryFileName, json);
        return json;
    }

     public bool WriteRawFallback(string? json)
    {
        if (IsReadOnly || string.IsNullOrWhiteSpace(json))
            return false;

        _store.WriteAtomic(PrimaryFileName, json);
        return true;
    }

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
