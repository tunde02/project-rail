using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

public sealed class CodexTests
{
    private static readonly double[] NoBuff = { 1.0, 1.0, 1.0, 1.0 };

    private static string StoryCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "story_ch0.json");
    private static string CodexCh0Path => Path.Combine(AppContext.BaseDirectory, "data", "codex_ch0.json");

    private static StoryChapterData LoadStoryCh0() =>
        StoryScriptLoader.LoadFromJson(File.ReadAllText(StoryCh0Path));

    private static CodexChapterData LoadCodexCh0() =>
        CodexLoader.LoadFromJson(File.ReadAllText(CodexCh0Path));

    private static void AdvanceToSectionStop(GameSession session, int targetSectionStops)
    {
        int guard = 0;
        while (session.Simulation.SectionStops < targetSectionStops && guard++ < 5000)
        {
            if (session.Simulation.MotionState is TrainMotionState.DockedAtStation or TrainMotionState.StayingAtStation)
                session.Simulation.DepartNow();
            session.Advance(60.0, NoBuff);
        }
        Assert.Equal(targetSectionStops, session.Simulation.SectionStops);
    }

    [Trait("Category", "Data")]
    [Fact]
    public void CodexCh0Json_LoadsAndPassesCrossValidationWithStoryCh0()
    {
        Assert.True(File.Exists(CodexCh0Path), $"Expected copied codex at {CodexCh0Path}");
        var story = LoadStoryCh0();
        var codex = LoadCodexCh0();

        var errors = CodexLoader.Validate(new[] { codex }, new[] { story });
        Assert.Empty(errors);

        Assert.Equal("ch0", codex.ChapterId);
        Assert.Equal(0, codex.Section);
        Assert.Equal(9, codex.Entries.Count);

        var catalog = new CodexCatalog(codex);
        Assert.Equal(4, catalog.GetFiltered(CodexCategory.Material).Count);
        Assert.Equal(5, catalog.GetFiltered(CodexCategory.Artifact).Count);
        Assert.Equal("codex_art_girl_clockwork", catalog.Entries[0].Id);
        Assert.All(catalog.Entries, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Summary));
            Assert.False(string.IsNullOrWhiteSpace(e.GirlNote));
            Assert.DoesNotContain("TODO", e.Summary, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("TODO", e.GirlNote, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Trait("Category", "Data")]
    [Fact]
    public void CodexLoader_UnknownTargetIdOrInvalidStepOrDuplicateId_FailsValidation()
    {
        var story = LoadStoryCh0();
        var valid = LoadCodexCh0();

        // 1. 존재하지 않는 targetId
        var unknownTarget = valid with
        {
            Entries = new List<CodexEntryDef>
            {
                valid.Entries[0] with
                {
                    UnlockCondition = new CodexUnlockCondition
                    {
                        Type = CodexUnlockConditionType.HasFlag,
                        TargetId = "non_existent_flag",
                    },
                },
            },
        };
        Assert.NotEmpty(CodexLoader.Validate(new[] { unknownTarget }, new[] { story }));

        // 2. 유효 범위 밖 stepIndex
        var invalidStep = valid with
        {
            Entries = new List<CodexEntryDef>
            {
                valid.Entries[1] with
                {
                    UnlockCondition = new CodexUnlockCondition
                    {
                        Type = CodexUnlockConditionType.StoryStepReached,
                        TargetId = "ch0_story_1",
                        StepIndex = 99,
                    },
                },
            },
        };
        Assert.NotEmpty(CodexLoader.Validate(new[] { invalidStep }, new[] { story }));

        // 3. 중복 entry.id
        var dupId = valid with
        {
            Entries = new List<CodexEntryDef>
            {
                valid.Entries[0],
                valid.Entries[0] with { Order = 2 },
            },
        };
        Assert.NotEmpty(CodexLoader.Validate(new[] { dupId }, new[] { story }));

        // 4. 잘못된 category (enum 범위 밖)
        var badCategory = valid with
        {
            Entries = new List<CodexEntryDef>
            {
                valid.Entries[0] with { Category = (CodexCategory)999 },
            },
        };
        Assert.NotEmpty(CodexLoader.Validate(new[] { badCategory }, new[] { story }));

        // 5. JSON 문자열에서 잘못된 category 파싱 실패
        string badCategoryJson = """
        {
          "schemaVersion": 1,
          "chapterId": "ch0",
          "section": 0,
          "entries": [
            {
              "id": "bad_cat",
              "category": "not_a_category",
              "name": "잘못된 분류",
              "iconKey": "x",
              "order": 1,
              "unlockCondition": { "type": "hasFlag", "targetId": "opening_done" }
            }
          ]
        }
        """;
        Assert.Throws<InvalidDataException>(() => CodexLoader.LoadFromJson(badCategoryJson));
    }

    [Fact]
    public void CodexCatalog_StoryStepReached_UnlocksArtifactsBeforeStoryCompletion()
    {
        var storyCh = LoadStoryCh0();
        var catalog = new CodexCatalog(LoadCodexCh0());
        var session = GameSession.CreateNew(storyCh, catalog);
        session.Start();

        // 오프닝 완료: 1번 물건만 해금
        Assert.True(catalog.IsUnlocked("codex_art_girl_clockwork", session.Story));
        Assert.False(catalog.IsUnlocked("codex_art_pocket_watch", session.Story));
        Assert.False(catalog.IsUnlocked("codex_mat_joy_spark", session.Story));

        // 1정차(사연 1 step 1): 아직 회중시계(step 2) 미해금
        AdvanceToSectionStop(session, 1);
        Assert.True(session.Story.HasReachedStoryStep("ch0_story_1", 1));
        Assert.False(session.Story.HasReachedStoryStep("ch0_story_1", 2));
        Assert.False(catalog.IsUnlocked("codex_art_pocket_watch", session.Story));
        Assert.False(catalog.IsUnlocked("codex_mat_joy_spark", session.Story));

        // 2정차(사연 1 step 2): 회중시계 먼저 해금, 감정 재료는 아직 잠금 (2박자 해금)
        AdvanceToSectionStop(session, 2);
        Assert.True(session.Story.HasReachedStoryStep("ch0_story_1", 2));
        Assert.True(catalog.IsUnlocked("codex_art_pocket_watch", session.Story));
        Assert.False(catalog.IsUnlocked("codex_mat_joy_spark", session.Story));

        // 4정차(사연 1 step 4 배웅): 감정 재료 해금, 회중시계도 완료 사연으로 계속 해금 유지
        AdvanceToSectionStop(session, 4);
        Assert.True(session.Story.HasReachedStoryStep("ch0_story_1", 2));
        Assert.True(catalog.IsUnlocked("codex_art_pocket_watch", session.Story));
        Assert.True(catalog.IsUnlocked("codex_mat_joy_spark", session.Story));
    }

    [Fact]
    public void CodexCatalog_DerivedUnlock_TracksOpeningAndAllFourStories()
    {
        var storyCh = LoadStoryCh0();
        var catalog = new CodexCatalog(LoadCodexCh0());
        var session = GameSession.CreateNew(storyCh, catalog);

        Assert.Equal(0, catalog.CountUnlocked(session.Story));

        session.Start();
        Assert.Equal(1, catalog.CountUnlocked(session.Story));

        // 사연 1 완료 (4정차): +2 = 3
        AdvanceToSectionStop(session, 4);
        Assert.Equal(3, catalog.CountUnlocked(session.Story));

        // 사연 2 시작 (9정차): 우편 꾸러미 해금 (+1 = 4)
        AdvanceToSectionStop(session, 9);
        Assert.Equal(4, catalog.CountUnlocked(session.Story));
        Assert.True(catalog.IsUnlocked("codex_art_mail_bundle", session.Story));

        // 사연 2 완료 (12정차): 봉인 왁스 조각 해금 (+1 = 5)
        AdvanceToSectionStop(session, 12);
        Assert.Equal(5, catalog.CountUnlocked(session.Story));

        // 사연 3 완료 (20정차): 오르골 + 빗살 (+2 = 7)
        AdvanceToSectionStop(session, 20);
        Assert.Equal(7, catalog.CountUnlocked(session.Story));

        // 사연 4 완료 (28정차): 케이크 + 밀랍 초 (+2 = 9)
        AdvanceToSectionStop(session, 28);
        Assert.Equal(9, catalog.CountUnlocked(session.Story));
        Assert.All(catalog.Entries, e => Assert.True(catalog.IsUnlocked(e, session.Story)));
    }

    [Fact]
    public void CodexCatalog_MarkViewed_UpdatesUnreadCountAndSetsSessionDirty()
    {
        var storyCh = LoadStoryCh0();
        var catalog = new CodexCatalog(LoadCodexCh0());
        var session = GameSession.CreateNew(storyCh, catalog);
        session.Start();
        session.ClearDirty();

        Assert.Equal(1, catalog.CountUnlocked(session.Story));
        Assert.Equal(1, catalog.CountUnread(session.Story));
        Assert.True(catalog.IsUnread("codex_art_girl_clockwork", session.Story));

        Assert.True(session.Story.MarkCodexViewed("codex_art_girl_clockwork"));
        Assert.True(session.IsDirty);
        Assert.Equal(0, catalog.CountUnread(session.Story));
        Assert.False(catalog.IsUnread("codex_art_girl_clockwork", session.Story));

        // 중복 호출 시 false 반환 및 dirty 미변경
        session.ClearDirty();
        Assert.False(session.Story.MarkCodexViewed("codex_art_girl_clockwork"));
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void SnapshotJson_ViewedCodexIds_RoundTripsAndBackwardsCompatible()
    {
        var storyCh = LoadStoryCh0();
        var catalog = new CodexCatalog(LoadCodexCh0());
        var session = GameSession.CreateNew(storyCh, catalog);
        session.Start();
        Assert.True(session.Story.MarkCodexViewed("codex_art_girl_clockwork"));

        var now = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var snap = session.CaptureSnapshot(now);
        string json = SnapshotJson.Serialize(snap);
        var restoredSnap = SnapshotJson.Deserialize(json);
        var restoredSession = GameSession.FromSnapshot(restoredSnap, new[] { storyCh }, catalog);

        Assert.Contains("codex_art_girl_clockwork", restoredSession.Story.ViewedCodexIds);
        Assert.Equal(0, restoredSession.Codex.CountUnread(restoredSession.Story));

        // 구 SchemaVersion=1 JSON(viewedCodexIds 키 없음) 하위 호환 검증
        string legacyJson = """
        {
          "schemaVersion": 1,
          "savedAtUtc": "2026-11-25T10:00:00Z",
          "train": { "section": 0, "coins": 100 },
          "story": {
            "girlMoodState": "emotionless",
            "flags": ["opening_done"]
          }
        }
        """;
        var legacySnap = SnapshotJson.Deserialize(legacyJson);
        var legacySession = GameSession.FromSnapshot(legacySnap, new[] { storyCh }, catalog);
        Assert.Empty(legacySession.Story.ViewedCodexIds);
        Assert.Equal(1, legacySession.Codex.CountUnlocked(legacySession.Story));
        Assert.Equal(1, legacySession.Codex.CountUnread(legacySession.Story));
    }
}
