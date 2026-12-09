using System.Text.Json;
using System.Text.RegularExpressions;
using DesktopRail.Core.Companion;
using Xunit;

namespace DesktopRail.Core.Tests;

/// <summary>
/// 희귀 효과 시트 자산 무결성(① 데이터). 시트를 다시 굽거나(tools/pixelfx/fx.mjs sheets) 표를 고치면 깨진다.
/// </summary>
public class RareFxAssetDataTests
{
    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "game", "project.godot")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("저장소 루트(game/project.godot)를 찾을 수 없다.");
    }

    private static string FxDir => Path.Combine(FindRepoRoot(), "game", "assets", "fx");

    [Trait("Category", "Data")]
    [Fact]
    public void RareFxSheets_AllTwentyEightExistWithValidPixelfxMeta()
    {
        Assert.Equal(28, RareFxSheets.All.Length);
        Assert.Equal(RareFxSheets.All.Length, RareFxSheets.All.Distinct(StringComparer.Ordinal).Count());

        foreach (string name in RareFxSheets.All)
        {
            string png = Path.Combine(FxDir, name + ".png");
            string json = Path.Combine(FxDir, name + ".json");
            Assert.True(File.Exists(png), $"시트 PNG 없음: {png}");
            Assert.True(File.Exists(json), $"시트 JSON 없음: {json}");

            using var doc = JsonDocument.Parse(File.ReadAllText(json));
            var meta = doc.RootElement.GetProperty("meta");
            Assert.Equal(name + ".png", meta.GetProperty("image").GetString());
            var fx = meta.GetProperty("pixelfx");
            var size = fx.GetProperty("frameSize");
            var pivot = fx.GetProperty("pivot");
            Assert.Equal(2, size.GetArrayLength());
            Assert.Equal(2, pivot.GetArrayLength());
            int fw = size[0].GetInt32(), fh = size[1].GetInt32();
            int columns = fx.GetProperty("columns").GetInt32();
            int frames = fx.GetProperty("frames").GetInt32();
            float fps = fx.GetProperty("fps").GetSingle();
            Assert.True(fw > 0 && fh > 0, $"{name}: frameSize");
            Assert.True(columns > 0, $"{name}: columns");
            Assert.True(frames > 0, $"{name}: frames");
            Assert.True(fps > 0f, $"{name}: fps");
            Assert.True(fx.GetProperty("loop").ValueKind is JsonValueKind.True or JsonValueKind.False, $"{name}: loop");
            float px = pivot[0].GetSingle(), py = pivot[1].GetSingle();
            Assert.InRange(px, 0f, fw);
            Assert.InRange(py, 0f, fh);

            // PNG 크기(IHDR)가 프레임 격자를 담는다.
            var (w, h) = ReadPngSize(png);
            int rows = (frames + columns - 1) / columns;
            Assert.True(w >= columns * fw && h >= rows * fh, $"{name}: PNG {w}x{h} < 격자 {columns * fw}x{rows * fh}");
        }
    }

    [Trait("Category", "Data")]
    [Fact]
    public void FxMjsSheetsTable_MatchesRareFxSheetsOneToOne()
    {
        string src = File.ReadAllText(Path.Combine(FindRepoRoot(), "tools", "pixelfx", "fx.mjs"));
        int start = src.IndexOf("const SHEETS = [", StringComparison.Ordinal);
        Assert.True(start >= 0, "fx.mjs에 SHEETS 표가 없다");
        int end = src.IndexOf("];", start, StringComparison.Ordinal);
        string table = src[start..end];
        var files = Regex.Matches(table, "file:\\s*\"([a-z0-9_]+)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Equal(files.Count, files.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(RareFxSheets.All.OrderBy(x => x, StringComparer.Ordinal), files.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Trait("Category", "Data")]
    [Fact]
    public void SightingScriptsJson_CoversAllNinePostcardsWithoutDrafts()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "sighting_scripts.json");
        Assert.True(File.Exists(path), $"sighting_scripts.json이 출력 경로에 없습니다: {path}");
        var catalog = SightingScriptCatalog.LoadFromFile(path);

        Assert.Equal(9, catalog.Scripts.Count);
        foreach (var pc in PostcardCatalog.All)
        {
            var script = catalog.FindByPostcardId(pc.Id);
            Assert.NotNull(script);
            Assert.Same(script, catalog.FindById(script!.Id));
            Assert.InRange(script.Lines.Count, SightingScriptCatalog.MinLines, SightingScriptCatalog.MaxLines);
            Assert.All(script.Lines, l => Assert.DoesNotContain("[초안]", l.Text, StringComparison.Ordinal));
            Assert.DoesNotContain("[초안]", pc.Title, StringComparison.Ordinal);
            Assert.DoesNotContain("[초안]", pc.Summary, StringComparison.Ordinal);
            Assert.DoesNotContain("[초안]", pc.UnlockHint, StringComparison.Ordinal);
            Assert.DoesNotContain("[초안]", pc.GirlComment, StringComparison.Ordinal);
            Assert.DoesNotContain("[초안]", pc.GirlNote, StringComparison.Ordinal);
        }
    }

    private static (int Width, int Height) ReadPngSize(string path)
    {
        using var fs = File.OpenRead(path);
        Span<byte> head = stackalloc byte[24];
        Assert.Equal(24, fs.Read(head));
        Assert.True(head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G', $"PNG가 아니다: {path}");
        int w = (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
        int h = (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
        return (w, h);
    }
}
