using System.Text;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Persistence;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public sealed class PersistenceTests
{
    private static readonly DateTimeOffset BaseUtc = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private sealed class InMemorySaveStore : ISaveStore
    {
        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
        public bool FailNextWrite { get; set; }
        public int WriteCount { get; private set; }

        public bool Exists(string name) => Files.ContainsKey(name);

        public string? ReadText(string name) => Files.TryGetValue(name, out var text) ? text : null;

        public void WriteAtomic(string name, string text)
        {
            if (FailNextWrite)
            {
                FailNextWrite = false;
                throw new IOException("Simulated write failure.");
            }
            if (Files.TryGetValue(name, out var existing))
                Files[name + ".bak"] = existing;
            Files[name] = text;
            WriteCount++;
        }

        public void Quarantine(string name, string newName)
        {
            if (Files.Remove(name, out var content))
                Files[newName] = content;
        }
    }

    private static SaveGameSnapshot MakeSnapshot(double coins = 1234.0, DateTimeOffset? savedAt = null)
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        session.Simulation.GrantResources(coins, 50);
        return session.CaptureSnapshot(savedAt ?? BaseUtc);
    }

    [Fact]
    public void SaveRepository_Fresh_WhenNoFilesOrOnlyTmpExists()
    {
        var store = new InMemorySaveStore();
        store.Files["save.json.tmp"] = "{ partial";
        var repo = new SaveRepository(store);

        var result = repo.Load(BaseUtc);

        Assert.Equal(SaveLoadKind.Fresh, result.Kind);
        Assert.Null(result.Snapshot);
        Assert.False(repo.IsReadOnly);
    }

    [Fact]
    public void SaveRepository_SaveAndLoad_NormalRoundTrip()
    {
        var store = new InMemorySaveStore();
        var repo = new SaveRepository(store);
        var snap = MakeSnapshot(777);

        string? json = repo.Save(snap);
        Assert.NotNull(json);

        var loaded = repo.Load(BaseUtc);
        Assert.Equal(SaveLoadKind.Loaded, loaded.Kind);
        Assert.NotNull(loaded.Snapshot);
        Assert.Equal(777.0, loaded.Snapshot!.Train.Coins, 1e-6);
    }

    [Fact]
    public void SaveRepository_OnlyBackupExists_RecoversFromBackup()
    {
        var store = new InMemorySaveStore();
        store.Files[SaveRepository.BackupFileName] = SnapshotJson.Serialize(MakeSnapshot(555));
        var repo = new SaveRepository(store);

        var result = repo.Load(BaseUtc);

        Assert.Equal(SaveLoadKind.RecoveredFromBackup, result.Kind);
        Assert.NotNull(result.Snapshot);
        Assert.Equal(555.0, result.Snapshot!.Train.Coins, 1e-6);
    }

    [Fact]
    public void SaveRepository_CorruptPrimaryWithValidBackup_QuarantinesAndRecovers()
    {
        var store = new InMemorySaveStore();
        store.Files[SaveRepository.PrimaryFileName] = "{ broken json";
        store.Files[SaveRepository.BackupFileName] = SnapshotJson.Serialize(MakeSnapshot(888));
        var repo = new SaveRepository(store);

        var result = repo.Load(BaseUtc);

        Assert.Equal(SaveLoadKind.RecoveredFromBackup, result.Kind);
        Assert.Equal("save.corrupt.20261127120000.json", result.QuarantinedAs);
        Assert.True(store.Exists("save.corrupt.20261127120000.json"));
        Assert.False(store.Exists(SaveRepository.PrimaryFileName));
        Assert.Equal(888.0, result.Snapshot!.Train.Coins, 1e-6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    [InlineData("{\"schemaVersion\": 0}")]
    [InlineData("{ corrupt")]
    public void SaveRepository_CorruptPrimaryWithoutValidBackup_ReturnsCorrupt(string badContent)
    {
        var store = new InMemorySaveStore();
        store.Files[SaveRepository.PrimaryFileName] = badContent;
        store.Files[SaveRepository.BackupFileName] = "also broken";
        var repo = new SaveRepository(store);

        var result = repo.Load(BaseUtc);

        Assert.Equal(SaveLoadKind.Corrupt, result.Kind);
        Assert.Null(result.Snapshot);
        Assert.NotNull(result.QuarantinedAs);
        Assert.True(store.Exists(result.QuarantinedAs!));
    }

    [Fact]
    public void SaveRepository_FutureSchema_LeavesFileUntouchedAndBlocksWrites()
    {
        var store = new InMemorySaveStore();
        string futureJson = "{\"schemaVersion\": 99, \"savedAtUtc\": \"2026-11-27T12:00:00Z\"}";
        store.Files[SaveRepository.PrimaryFileName] = futureJson;
        var repo = new SaveRepository(store);

        var result = repo.Load(BaseUtc);

        Assert.Equal(SaveLoadKind.FutureSchema, result.Kind);
        Assert.True(repo.IsReadOnly);
        Assert.Equal(futureJson, store.Files[SaveRepository.PrimaryFileName]);

        // 읽기 전용 상태에서는 Save·WriteRawFallback 모두 무시된다
        Assert.Null(repo.Save(MakeSnapshot(999)));
        Assert.False(repo.WriteRawFallback(SnapshotJson.Serialize(MakeSnapshot(999))));
        Assert.Equal(0, store.WriteCount);
        Assert.Equal(futureJson, store.Files[SaveRepository.PrimaryFileName]);
    }

    [Fact]
    public void SaveRepository_WriteFailure_PreservesPreviousFile()
    {
        var store = new InMemorySaveStore();
        var repo = new SaveRepository(store);
        repo.Save(MakeSnapshot(100));

        store.FailNextWrite = true;
        Assert.Throws<IOException>(() => repo.Save(MakeSnapshot(999)));

        var loaded = repo.Load(BaseUtc);
        Assert.Equal(SaveLoadKind.Loaded, loaded.Kind);
        Assert.Equal(100.0, loaded.Snapshot!.Train.Coins, 1e-6);
    }

    [Fact]
    public void SaveRepository_LegacyUiSettings_ReadsValidAndKeepsOriginalFile()
    {
        var store = new InMemorySaveStore();
        var ui = new UiSettingsSnapshot(ExteriorHeightPercent: 55, AlwaysOnTop: false, CollapsedTabX: 120, CollapsedTabY: 340);
        store.Files[SaveRepository.LegacyUiSettingsFileName] = SnapshotJson.SerializeUiSettings(ui);
        var repo = new SaveRepository(store);

        var migrated = repo.TryReadLegacyUiSettings();
        Assert.NotNull(migrated);
        Assert.Equal(55, migrated!.ExteriorHeightPercent);
        Assert.False(migrated.AlwaysOnTop);
        Assert.Equal(120, migrated.CollapsedTabX);
        Assert.Equal(340, migrated.CollapsedTabY);
        Assert.True(store.Exists(SaveRepository.LegacyUiSettingsFileName));

        // 손상된 ui_settings.json은 null 반환
        store.Files[SaveRepository.LegacyUiSettingsFileName] = "{ broken";
        Assert.Null(repo.TryReadLegacyUiSettings());
    }

    [Fact]
    public void RealFileSystem_AtomicReplace_CreatesBackupAndReplacesSafely()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "DesktopRail_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string primary = Path.Combine(tempDir, "save.json");
            string tmp = Path.Combine(tempDir, "save.json.tmp");
            string bak = Path.Combine(tempDir, "save.json.bak");

            // 첫 쓰기(대상 없음 → File.Move)
            File.WriteAllText(tmp, "first-save", Encoding.UTF8);
            File.Move(tmp, primary);
            Assert.Equal("first-save", File.ReadAllText(primary, Encoding.UTF8));

            // 두 번째 쓰기(대상 있음 → File.Replace + .bak 생성)
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sw = new StreamWriter(fs, Encoding.UTF8))
            {
                sw.Write("second-save");
                sw.Flush();
                fs.Flush(true);
            }
            File.Replace(tmp, primary, bak);

            Assert.Equal("second-save", File.ReadAllText(primary, Encoding.UTF8));
            Assert.Equal("first-save", File.ReadAllText(bak, Encoding.UTF8));
            Assert.False(File.Exists(tmp));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AutosavePolicy_RespectsDebouncePeriodicImmediateAndDisabled()
    {
        var policy = new AutosavePolicy(BaseUtc);

        // canAutoSave=false면 어떤 조건에서도 false
        Assert.False(policy.ShouldSave(false, isDirty: true, forceImmediate: true, BaseUtc.AddMinutes(5)));

        // dirty 5초 미만 → false, 5초 이상 → true
        Assert.False(policy.ShouldSave(true, isDirty: true, forceImmediate: false, BaseUtc.AddSeconds(4.9)));
        Assert.True(policy.ShouldSave(true, isDirty: true, forceImmediate: false, BaseUtc.AddSeconds(5.0)));

        // MarkSaved 직후에는 재저장 안 함(프레임당 1회)
        policy.MarkSaved(BaseUtc.AddSeconds(5.0));
        Assert.False(policy.ShouldSave(true, isDirty: true, forceImmediate: false, BaseUtc.AddSeconds(5.0)));

        // clean 상태에서 60초 미만 → false, 60초 이상 → true
        Assert.False(policy.ShouldSave(true, isDirty: false, forceImmediate: false, BaseUtc.AddSeconds(64.9)));
        Assert.True(policy.ShouldSave(true, isDirty: false, forceImmediate: false, BaseUtc.AddSeconds(65.0)));

        // forceImmediate는 시간과 무관하게 즉시 true
        policy.MarkSaved(BaseUtc.AddSeconds(65.0));
        Assert.True(policy.ShouldSave(true, isDirty: false, forceImmediate: true, BaseUtc.AddSeconds(65.0)));
    }

    [Fact]
    public void SessionEndCoordinator_QueryThenEnd_SavesOnceAndHandlesCancelAndFallback()
    {
        var coord = new SessionEndCoordinator();
        int fallbackWrites = 0;

        // 1. QUERY → 메인 스레드 저장 성공 → END는 즉시 AlreadySavedInRound
        var r1 = coord.HandleSessionEndingSync(
            isFinal: false,
            resetMainSaveSignal: () => { },
            waitForMainThreadSave: _ => { coord.NotifyMainThreadSaved("{\"v\":1}"); return true; },
            writeFallback: _ => fallbackWrites++);
        Assert.Equal(SessionEndOutcome.SavedByMainThread, r1);
        Assert.Equal(0, fallbackWrites);

        var r2 = coord.HandleSessionEndingSync(
            isFinal: true,
            resetMainSaveSignal: () => throw new Exception("Should not reset on already-saved round"),
            waitForMainThreadSave: _ => throw new Exception("Should not wait on already-saved round"),
            writeFallback: _ => fallbackWrites++);
        Assert.Equal(SessionEndOutcome.AlreadySavedInRound, r2);

        // 2. 종료 취소 후 재종료 → 새 회차로 정상 저장
        coord.NotifyCancelled();
        string? writtenFallback = null;
        var r3 = coord.HandleSessionEndingSync(
            isFinal: false,
            resetMainSaveSignal: () => { },
            waitForMainThreadSave: _ => false, // 타임아웃 → 폴백 사용
            writeFallback: json => { fallbackWrites++; writtenFallback = json; },
            timeout: TimeSpan.FromMilliseconds(1));
        Assert.Equal(SessionEndOutcome.SavedByFallback, r3);
        Assert.Equal(1, fallbackWrites);
        Assert.Equal("{\"v\":1}", writtenFallback);

        // 3. _lastSavedJson == null일 때 타임아웃 → SkippedNoFallback
        var freshCoord = new SessionEndCoordinator();
        int freshFallback = 0;
        var r4 = freshCoord.HandleSessionEndingSync(
            isFinal: true,
            resetMainSaveSignal: () => { },
            waitForMainThreadSave: _ => false,
            writeFallback: _ => freshFallback++,
            timeout: TimeSpan.FromMilliseconds(1));
        Assert.Equal(SessionEndOutcome.SkippedNoFallback, r4);
        Assert.Equal(0, freshFallback);
    }

    [Fact]
    public void GameSession_SettingsUpdateSetsDirty_AndOfflineSettledFiresOnlyAtRuntime()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        Assert.False(session.IsDirty);

        session.UpdateUiSettings(session.UiSettings with { ExteriorHeightPercent = 50 });
        Assert.True(session.IsDirty);
        session.ClearDirty();

        session.UpdateAudioSettings(session.AudioSettings with { SfxMuted = true });
        Assert.True(session.IsDirty);
        session.ClearDirty();

        // 런타임 SettleOffline에서만 OfflineSettled 1회 발행
        int fired = 0;
        session.OfflineSettled += _ => fired++;
        session.EnterOffline(BaseUtc);
        session.SettleOffline(BaseUtc.AddMinutes(10));
        Assert.Equal(1, fired);

        // 정산 직후 저장한 스냅샷으로 재실행해도 중복 정산 없음(경과 0초)
        var snap = session.CaptureSnapshot(BaseUtc.AddMinutes(10));
        var (reloaded, reloadedSettlement) = GameSession.LoadAndSettle(
            snap, Array.Empty<StoryChapterData>(), BaseUtc.AddMinutes(10), codex: CodexCatalog.Empty);
        Assert.Equal(0.0, reloadedSettlement.AppliedSeconds, 1e-6);
        Assert.False(reloaded.IsDirty);
    }

    [Fact]
    public void SessionFrameGuard_EnteredGarageFlag_AndOfflineBadgeThreshold()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        var guard = new SessionFrameGuard(BaseUtc);

        // PowerSuspend 시 EnteredGarage == true
        var suspend = guard.ProcessFrame(
            session, 0.03, 1.0, NoBuff, BaseUtc.AddSeconds(1),
            new[] { DesktopSystemEvent.PowerSuspend });
        Assert.True(suspend.EnteredGarage);
        Assert.True(session.IsInGarage);

        // 299.9초 복귀 → 자동 수령(배지 안 뜸)
        var under = guard.ProcessFrame(
            session, 0.03, 1.0, NoBuff, BaseUtc.AddSeconds(1 + 299.9),
            new[] { DesktopSystemEvent.PowerResume });
        Assert.True(under.SettledOffline);
        Assert.True(under.AutoClaimedOffline);
        Assert.False(session.Simulation.HasPendingOfflineRewards);

        // 다시 절전(30초 공백 이내) → 300.0초 복귀 → 미수령 유지(배지 표시 대상)
        var suspend2 = guard.ProcessFrame(
            session, 0.03, 1.0, NoBuff, BaseUtc.AddSeconds(310.0),
            new[] { DesktopSystemEvent.PowerSuspend });
        Assert.True(suspend2.EnteredGarage);

        var exact = guard.ProcessFrame(
            session, 0.03, 1.0, NoBuff, BaseUtc.AddSeconds(610.0),
            new[] { DesktopSystemEvent.PowerResume });
        Assert.True(exact.SettledOffline);
        Assert.False(exact.AutoClaimedOffline);
        Assert.True(session.Simulation.HasPendingOfflineRewards);
        Assert.Equal(300.0, exact.Settlement.AppliedSeconds, 1e-6);
        // B안: 오프라인 50% 금화 정산 포함 및 수령 검증
        double expectedCoins = session.Simulation.BaseCoinIncomePerMin() * 5.0 * EconomyRules.OfflineProductionRate;
        Assert.Equal(expectedCoins, exact.Settlement.CoinsProduced, 1e-6);
        double coinsBefore = session.Simulation.Coins;
        var claim = session.ClaimOfflineRewards();
        Assert.Equal(expectedCoins, claim.CoinsClaimed, 1e-6);
        Assert.Equal(coinsBefore + expectedCoins, session.Simulation.Coins, 1e-6);
    }

    [Fact]
    public void AutosavePolicy_BacksOffOnFailure_AndResetsOnSuccess()
    {
        var policy = new AutosavePolicy(BaseUtc);

        // 1차 실패 → 5초 백오프
        policy.MarkFailed(BaseUtc);
        Assert.Equal(1, policy.ConsecutiveFailures);
        Assert.False(policy.ShouldSave(true, isDirty: true, forceImmediate: true, BaseUtc.AddSeconds(4.9)));
        Assert.True(policy.ShouldSave(true, isDirty: true, forceImmediate: false, BaseUtc.AddSeconds(5.0)));

        // 2차 실패 → 10초 백오프
        policy.MarkFailed(BaseUtc.AddSeconds(5.0));
        Assert.Equal(2, policy.ConsecutiveFailures);
        Assert.False(policy.ShouldSave(true, isDirty: true, forceImmediate: true, BaseUtc.AddSeconds(14.9)));
        Assert.True(policy.ShouldSave(true, isDirty: true, forceImmediate: false, BaseUtc.AddSeconds(15.0)));

        // 성공 시 백오프 초기화
        policy.MarkSaved(BaseUtc.AddSeconds(15.0));
        Assert.Equal(0, policy.ConsecutiveFailures);
    }

    [Fact]
    public void SessionEndCoordinator_StaleCancelDoesNotCloseNewRound()
    {
        var coord = new SessionEndCoordinator();
        coord.RecordLastSavedJson("{\"v\":1}");

        // 1회차 시작·성공
        coord.HandleSessionEndingSync(false, () => { }, _ => true, _ => { });
        int gen1 = coord.CurrentGeneration;
        coord.NotifyCancelled(gen1);

        // 2회차 시작·성공
        coord.HandleSessionEndingSync(false, () => { }, _ => true, _ => { });
        Assert.True(coord.CurrentGeneration > gen1);

        // 1회차의 늦은 취소는 2회차에 영향을 주지 않는다
        coord.NotifyCancelled(gen1);
        var rFinal = coord.HandleSessionEndingSync(true, () => { }, _ => false, _ => { });
        Assert.Equal(SessionEndOutcome.AlreadySavedInRound, rFinal);
    }

    [Fact]
    public void SnapshotJson_RoundTrip_PreservesSurplusGearsQueuedCabinsOfflineCoinsAndGearSoldCoins()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>());
        var sim = session.Simulation;
        sim.GrantResources(100_000, sim.GearStorageCapacity);
        sim.ToggleCabinQueue(ZoneType.Workshop);
        sim.Tick(483.0, NoBuff); // 첫 역 도착(초과 톱니 자동 판매 → LastArrival.GearSoldCoins > 0)
        sim.GrantResources(0, sim.GearStorageCapacity); // 창고를 다시 채운 뒤 초과 톱니 발생 유도
        sim.Tick(70.0, NoBuff);  // 정차 중 추가 초과 톱니 + 출발(Running) → SurplusGears > 0
        sim.ToggleCabinQueue(ZoneType.Inn); // 주행 중 예약 유지 상태 확인
        sim.ApplyOffline(600.0); // 오프라인 10분 → PendingOfflineCoins > 0

        var snap = session.CaptureSnapshot(BaseUtc);
        string json = SnapshotJson.Serialize(snap);
        var restoredSnap = SnapshotJson.Deserialize(json);
        var restored = GameSession.FromSnapshot(restoredSnap, Array.Empty<StoryChapterData>());

        Assert.True(restored.Simulation.SurplusGears > 0.0);
        Assert.Equal(sim.SurplusGears, restored.Simulation.SurplusGears, 1e-6);
        Assert.Equal(sim.PendingOfflineCoins, restored.Simulation.PendingOfflineCoins, 1e-6);
        Assert.True(restored.Simulation.PendingOfflineCoins > 0.0);
        Assert.NotNull(restored.Simulation.LastArrival);
        Assert.Equal(sim.LastArrival!.GearSoldCoins, restored.Simulation.LastArrival!.GearSoldCoins, 1e-6);
        Assert.True(restored.Simulation.LastArrival.GearSoldCoins > 0.0);
        Assert.True(restored.Simulation.IsCabinQueued(ZoneType.Inn));
    }
}
