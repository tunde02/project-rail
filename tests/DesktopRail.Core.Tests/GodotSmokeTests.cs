using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DesktopRail.Core.Tests;

[CollectionDefinition("GodotSmoke", DisableParallelization = true)]
public sealed class GodotSmokeCollectionDefinition;

/// <summary>
/// Phase 3D-1b Godot 실제 실행 스모크·시나리오 러너 xUnit 래퍼(docs/PHASE3D_TECH.md 5절).
/// 실제 창이 뜨므로 [Trait("Category", "Godot")]로 분리해 기본 테스트에서 제외하고
/// `.\tools\run_checks.ps1 -Tier godot`으로만 실행한다.
/// </summary>
[Collection("GodotSmoke")]
[Trait("Category", "Godot")]
public sealed class GodotSmokeTests
{
    private readonly record struct SmokeRunResult(int ExitCode, string StdOut, string StdErr)
    {
        public string CombinedOutput => $"--- STDOUT ---\n{StdOut}\n--- STDERR ---\n{StdErr}";
    }

    private readonly record struct SmokeStateSnapshot(int Stops, double Coins, double Gears, double AppliedSeconds);

    [Fact]
    public void Boot_RunsThreeSecondsWithoutErrorsAndOwnsRawInput()
    {
        var result = RunGodotSmoke("--dev-smoke=boot", "--no-save");
        AssertCleanSmokePass(result, "boot");
        Assert.Contains("keyboard target=ours", result.StdOut, StringComparison.Ordinal);
    }

    [Fact]
    public void Window_CyclesStatesWithValidOverlayStylesRectsAndClickThrough()
    {
        var result = RunGodotSmoke("--dev-smoke=window", "--no-save");
        AssertCleanSmokePass(result, "window");
        Assert.Contains("clickThroughRoundtrip=ok", result.StdOut, StringComparison.Ordinal);
    }

    [Fact]
    public void MediumStart_LaunchesDirectlyInMediumViewAndAdvancesForcedSighting()
    {
        var result = RunGodotSmoke("--dev-smoke=medium-start", "--dev-start-view=medium", "--dev-sighting=birds", "--no-save");
        AssertCleanSmokePass(result, "medium-start");
        Assert.Contains("state=Medium", result.StdOut, StringComparison.Ordinal);
        Assert.Contains("sightingProgress=", result.StdOut, StringComparison.Ordinal);
    }

    [Fact]
    public void Party_TransitionsEmotionTunerReadyToAwaitingSceneToCompleted()
    {
        var result = RunGodotSmoke("--dev-smoke=party", "--no-save");
        AssertCleanSmokePass(result, "party");
        Assert.Contains("phases=Ready->AwaitingScene->Completed", result.StdOut, StringComparison.Ordinal);
    }

    [Fact]
    public void TodoInput_SwitchesAndRestoresForegroundWithoutChangingOverlayStyles()
    {
        // 메모 입력 모드 진입/종료를 코드로만 호출한다(사용자 마우스·키보드 입력 없음, COMPANION_V2_TECH 5.2·10절).
        var result = RunGodotSmoke("--dev-smoke=todo-input", "--no-save");
        AssertCleanSmokePass(result, "todo-input");
        Assert.Contains("styles=ok clickThrough=unchanged exclusivity=ok", result.StdOut, StringComparison.Ordinal);
        Assert.Contains("exits=submit-kept,view-change,escape", result.StdOut, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveRoundtrip_RestoresStateAndSettlesOfflineOnceWithBadge()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"desktoprail-smoke-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            // 1회차: 새 게임 → 클라이맥스 직전 점프 → 저장 후 종료
            var run1 = RunGodotSmoke("--dev-smoke=save-roundtrip", $"--save-dir={tempDir}");
            AssertCleanSmokePass(run1, "save-roundtrip");
            Assert.Contains("phase=write", run1.StdOut, StringComparison.Ordinal);
            var written = ParseSmokeState(run1.StdOut, "SMOKE_STATE", expectApplied: false);
            Assert.True(written.Stops > 0, $"1회차 정차 수가 0보다 커야 한다.\n{run1.CombinedOutput}");

            string savePath = Path.Combine(tempDir, "save.json");
            Assert.True(File.Exists(savePath), $"1회차 종료 후 save.json이 생성되지 않았다: {savePath}\n{run1.CombinedOutput}");

            // savedAtUtc를 10분(600초) 전으로 되돌려 오프라인 정산 조건을 만든다(검토 M6)
            string rawJson = File.ReadAllText(savePath, Encoding.UTF8);
            JsonNode root = JsonNode.Parse(rawJson)
                ?? throw new InvalidOperationException("save.json 파싱 실패");
            DateTimeOffset tenMinutesAgo = DateTimeOffset.UtcNow.AddMinutes(-10);
            root["savedAtUtc"] = tenMinutesAgo.ToString("O", CultureInfo.InvariantCulture);
            File.WriteAllText(
                savePath,
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            // 2회차: 복원 → 정차·자원 일치 + 약 600초 1회 오프라인 정산 + 배지 표시 단언
            var run2 = RunGodotSmoke("--dev-smoke=save-roundtrip", $"--save-dir={tempDir}");
            AssertCleanSmokePass(run2, "save-roundtrip");
            Assert.Contains("phase=verify", run2.StdOut, StringComparison.Ordinal);
            var restored = ParseSmokeState(run2.StdOut, "SMOKE_RESTORED", expectApplied: true);

            Assert.Equal(written.Stops, restored.Stops);
            Assert.InRange(Math.Abs(restored.Coins - written.Coins), 0.0, 1e-2);
            Assert.InRange(Math.Abs(restored.Gears - written.Gears), 0.0, 1e-2);
            Assert.InRange(restored.AppliedSeconds, 540.0, 660.0);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // 임시 폴더 정리는 best-effort
            }
        }
    }

    private static SmokeRunResult RunGodotSmoke(params string[] userArgs)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Godot 스모크 러너는 Windows 전용이다.");

        string godotExe = FindGodotConsoleExecutable();
        string gameDir = Path.Combine(FindRepoRoot(), "game");

        var psi = new ProcessStartInfo
        {
            FileName = godotExe,
            WorkingDirectory = gameDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("--path");
        psi.ArgumentList.Add(gameDir);
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add("--dev-multi");
        foreach (string arg in userArgs)
            psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Godot 프로세스 시작 실패: {godotExe}");

        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();

        const int timeoutMs = 45_000;
        if (!proc.WaitForExit(timeoutMs))
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            string partialOut = stdoutTask.IsCompleted ? stdoutTask.Result : "";
            string partialErr = stderrTask.IsCompleted ? stderrTask.Result : "";
            Assert.Fail($"Godot 스모크 타임아웃({timeoutMs}ms 초과): {string.Join(' ', userArgs)}\nSTDOUT:\n{partialOut}\nSTDERR:\n{partialErr}");
        }

        Task.WaitAll(stdoutTask, stderrTask);
        return new SmokeRunResult(proc.ExitCode, stdoutTask.Result, stderrTask.Result);
    }

    private static void AssertCleanSmokePass(SmokeRunResult result, string scenarioName)
    {
        Assert.True(
            result.ExitCode == 0,
            $"스모크 [{scenarioName}] 종료 코드={result.ExitCode}\n{result.CombinedOutput}");
        Assert.Contains($"SMOKE_PASS[{scenarioName}]", result.StdOut, StringComparison.Ordinal);
        Assert.DoesNotContain("SMOKE_FAIL[", result.StdOut, StringComparison.Ordinal);
        Assert.DoesNotContain("SMOKE_FAIL[", result.StdErr, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR:", result.StdErr, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR:", result.StdOut, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", result.StdErr, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Unhandled exception", result.StdOut, StringComparison.OrdinalIgnoreCase);
    }

    private static SmokeStateSnapshot ParseSmokeState(string stdout, string tag, bool expectApplied)
    {
        string pattern = expectApplied
            ? $@"{tag}\s+stops=(?<stops>\d+)\s+coins=(?<coins>[-+0-9.eE]+)\s+gears=(?<gears>[-+0-9.eE]+)\s+applied=(?<applied>[-+0-9.eE]+)"
            : $@"{tag}\s+stops=(?<stops>\d+)\s+coins=(?<coins>[-+0-9.eE]+)\s+gears=(?<gears>[-+0-9.eE]+)";

        Match match = Regex.Match(stdout, pattern, RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"{tag} 로그 라인을 찾을 수 없다.\nSTDOUT:\n{stdout}");

        int stops = int.Parse(match.Groups["stops"].Value, CultureInfo.InvariantCulture);
        double coins = double.Parse(match.Groups["coins"].Value, CultureInfo.InvariantCulture);
        double gears = double.Parse(match.Groups["gears"].Value, CultureInfo.InvariantCulture);
        double applied = expectApplied
            ? double.Parse(match.Groups["applied"].Value, CultureInfo.InvariantCulture)
            : 0.0;
        return new SmokeStateSnapshot(stops, coins, gears, applied);
    }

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

    private static string FindGodotConsoleExecutable()
    {
        string? envPath = Environment.GetEnvironmentVariable("GODOT_BIN");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
            return envPath;

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string wingetDir = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(wingetDir))
        {
            foreach (string pkgDir in Directory.EnumerateDirectories(wingetDir, "GodotEngine.GodotEngine.Mono_*"))
            {
                string exact = Path.Combine(
                    pkgDir,
                    "Godot_v4.7.2-stable_mono_win64",
                    "Godot_v4.7.2-stable_mono_win64_console.exe");
                if (File.Exists(exact))
                    return exact;

                string? fallback = Directory
                    .EnumerateFiles(pkgDir, "Godot_v4.*_console.exe", SearchOption.AllDirectories)
                    .FirstOrDefault();
                if (fallback is not null)
                    return fallback;
            }
        }

        throw new FileNotFoundException(
            "Godot 4.7.2 .NET 콘솔 실행 파일을 찾을 수 없다. winget 설치 또는 GODOT_BIN 환경 변수를 확인하세요.");
    }
}
