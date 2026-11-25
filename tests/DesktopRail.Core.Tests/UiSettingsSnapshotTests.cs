using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Story;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 오너 실기 피드백 1차 #3: UiSettingsSnapshot.NormalBarPassThrough 기본값·저장 왕복·구 세이브 하위 호환 검증.
/// </summary>
public sealed class UiSettingsSnapshotTests
{
    [Fact]
    public void UiSettingsSnapshot_DefaultsToOpaqueBlockingNormalBar()
    {
        var settings = new UiSettingsSnapshot();

        Assert.False(settings.NormalBarPassThrough);
        Assert.Equal(45, settings.ExteriorHeightPercent);
        Assert.True(settings.AlwaysOnTop);
    }

    [Fact]
    public void UiSettingsSnapshot_NormalBarPassThrough_RoundTripsThroughGameSessionAndJson()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>(), CodexCatalog.Empty);
        Assert.False(session.UiSettings.NormalBarPassThrough);

        session.UiSettings = session.UiSettings with
        {
            ExteriorHeightPercent = 55,
            AlwaysOnTop = false,
            NormalBarPassThrough = true,
        };

        var captured = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        string json = SnapshotJson.Serialize(captured);
        var loaded = SnapshotJson.Deserialize(json);
        Assert.NotNull(loaded);

        var restored = GameSession.FromSnapshot(loaded!, Array.Empty<StoryChapterData>(), CodexCatalog.Empty);
        Assert.True(restored.UiSettings.NormalBarPassThrough);
        Assert.Equal(55, restored.UiSettings.ExteriorHeightPercent);
        Assert.False(restored.UiSettings.AlwaysOnTop);
    }

    [Fact]
    public void UiSettingsSnapshot_LegacyJsonWithoutPassThroughField_DefaultsToFalse()
    {
        var session = GameSession.CreateNew(Array.Empty<StoryChapterData>(), CodexCatalog.Empty);
        var snapshot = session.CaptureSnapshot(DateTimeOffset.UtcNow);
        string json = SnapshotJson.Serialize(snapshot);

        // 구 버전 세이브처럼 normalBarPassThrough 필드가 없는 JSON으로 축소
        string legacyJson = json.Replace(",\n    \"normalBarPassThrough\": false", string.Empty)
                                .Replace(",\r\n    \"normalBarPassThrough\": false", string.Empty);
        Assert.DoesNotContain("normalBarPassThrough", legacyJson);

        var loaded = SnapshotJson.Deserialize(legacyJson);
        Assert.NotNull(loaded);
        Assert.NotNull(loaded!.Ui);
        Assert.False(loaded.Ui.NormalBarPassThrough);
    }
}
