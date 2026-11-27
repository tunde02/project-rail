using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// UI 설정 스냅샷: 기본값, 최소화 뷰 위치의 세이브·UI 설정 파일 왕복, 예전 반투명 키(normalBarPassThrough) 무시.
/// </summary>
public sealed class UiSettingsSnapshotTests
{
    [Fact]
    public void UiSettingsSnapshot_Defaults()
    {
        var settings = new UiSettingsSnapshot();

        Assert.Equal(45, settings.ExteriorHeightPercent);
        Assert.True(settings.AlwaysOnTop);
        Assert.Null(settings.CollapsedTabX);
        Assert.Null(settings.CollapsedTabY);
    }

    [Fact]
    public void CollapsedTabPosition_RoundTripsThroughGameSessionAndJson()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>(), CodexCatalog.Empty);
        session.UiSettings = session.UiSettings with
        {
            ExteriorHeightPercent = 55,
            AlwaysOnTop = false,
            CollapsedTabX = -1200,
            CollapsedTabY = 340,
        };

        var captured = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        string json = SnapshotJson.Serialize(captured);
        var restored = GameSession.FromSnapshot(SnapshotJson.Deserialize(json), Array.Empty<StoryChapterData>(), CodexCatalog.Empty);

        Assert.Equal(-1200, restored.UiSettings.CollapsedTabX);
        Assert.Equal(340, restored.UiSettings.CollapsedTabY);
        Assert.Equal(55, restored.UiSettings.ExteriorHeightPercent);
        Assert.False(restored.UiSettings.AlwaysOnTop);
    }

    [Theory]
    [InlineData(47, 45)]
    [InlineData(52, 50)]
    [InlineData(53, 55)]
    [InlineData(10, 40)]
    [InlineData(99, 60)]
    public void ExteriorHeightPercent_SnapsToFivePercentAndClampsTo40To60(int input, int expected)
    {
        Assert.Equal(expected, SnapshotJson.SanitizeExteriorHeightPercent(input));
        var back = SnapshotJson.DeserializeUiSettings(
            SnapshotJson.SerializeUiSettings(new UiSettingsSnapshot(ExteriorHeightPercent: input)));
        Assert.Equal(expected, back!.ExteriorHeightPercent);
    }

    [Fact]
    public void UiSettingsFile_RoundTrips_AndSanitizes()
    {
        var s = new UiSettingsSnapshot(ExteriorHeightPercent: 52, CollapsedTabX: 100, CollapsedTabY: 200);
        var back = SnapshotJson.DeserializeUiSettings(SnapshotJson.SerializeUiSettings(s));
        Assert.NotNull(back);
        Assert.Equal(100, back!.CollapsedTabX);
        Assert.Equal(200, back.CollapsedTabY);

        // 한쪽 좌표만 있으면 위치 없음
        var half = SnapshotJson.DeserializeUiSettings("{ \"collapsedTabX\": 10 }");
        Assert.Null(half!.CollapsedTabX);
        Assert.Null(half.CollapsedTabY);

        Assert.Null(SnapshotJson.DeserializeUiSettings("{ 깨진"));
        Assert.Null(SnapshotJson.DeserializeUiSettings(""));
    }

    [Fact]
    public void MediumViewPosition_RoundTrips_SanitizesHalfPair_AndDefaultsNullInLegacyJson()
    {
        var s = new UiSettingsSnapshot(CollapsedTabX: 100, CollapsedTabY: 200, MediumViewX: -900, MediumViewY: 420);
        var back = SnapshotJson.DeserializeUiSettings(SnapshotJson.SerializeUiSettings(s));
        Assert.NotNull(back);
        Assert.Equal(-900, back!.MediumViewX);
        Assert.Equal(420, back.MediumViewY);

        // 한쪽 좌표만 있으면 둘 다 null 정화
        var half = SnapshotJson.DeserializeUiSettings("{ \"mediumViewX\": 320 }");
        Assert.NotNull(half);
        Assert.Null(half!.MediumViewX);
        Assert.Null(half.MediumViewY);

        // 구 세이브(mediumView 키 없음) → null 하위 호환
        var legacy = SnapshotJson.DeserializeUiSettings("{ \"exteriorHeightPercent\": 45, \"collapsedTabX\": 10, \"collapsedTabY\": 20 }");
        Assert.NotNull(legacy);
        Assert.Null(legacy!.MediumViewX);
        Assert.Null(legacy.MediumViewY);
    }

    [Fact]
    public void LegacyPassThroughKey_IsIgnored()
    {
        const string legacyUi = "{ \"exteriorHeightPercent\": 50, \"alwaysOnTop\": true, \"normalBarPassThrough\": true }";
        var ui = SnapshotJson.DeserializeUiSettings(legacyUi);
        Assert.NotNull(ui);
        Assert.Equal(50, ui!.ExteriorHeightPercent);
        Assert.Null(ui.CollapsedTabX);

        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>(), CodexCatalog.Empty);
        string json = SnapshotJson.Serialize(session.CaptureSnapshot(DateTimeOffset.UtcNow));
        Assert.DoesNotContain("normalBarPassThrough", json);
        string legacySave = json.Replace("\"alwaysOnTop\": true", "\"alwaysOnTop\": true,\n    \"normalBarPassThrough\": true");
        Assert.Contains("normalBarPassThrough", legacySave);
        var loaded = SnapshotJson.Deserialize(legacySave);
        Assert.True(loaded.Ui.AlwaysOnTop);
    }
}
