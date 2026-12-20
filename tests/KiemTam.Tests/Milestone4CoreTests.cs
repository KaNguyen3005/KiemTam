using KiemTam.Core.Data;
using KiemTam.Core.Services;
using KiemTam.Core.Time;
using KiemTam.Tests.Helpers;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KiemTam.Tests;

public sealed class Milestone4CoreTests
{
    private sealed class FailingV2Migration : IMigrationStep
    {
        public int TargetVersion => 2;

        public void Apply(SqliteConnection connection, SqliteTransaction transaction)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "CREATE TABLE broken_temp (id TEXT PRIMARY KEY);";
            cmd.ExecuteNonQuery();
            throw new InvalidOperationException("Giả lập lỗi nâng cấp lược đồ v2.");
        }
    }

    [Fact]
    public async Task TC23_NFR01_NoNetworkCallsAndDiskFullErrorPreservesData()
    {
        // Confirm no network APIs exist in core or feature source code (only optional GitHub Releases updater AppUpdateService.cs may use HttpClient)
        var srcRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src"));
        Assert.True(Directory.Exists(srcRoot), $"Source root not found: {srcRoot}");
        var forbidden = new[] { "HttpClient", "WebClient", "HttpWebRequest", "TelemetryClient" };
        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            var isOptionalUpdater = file.EndsWith($"{Path.DirectorySeparatorChar}Infrastructure{Path.DirectorySeparatorChar}AppUpdateService.cs", StringComparison.OrdinalIgnoreCase);
            var content = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                if (isOptionalUpdater && token == "HttpClient")
                    continue;
                Assert.DoesNotContain(token, content);
            }
        }

        // Simulate SQLITE_FULL error during Stop -> error reported & running session intact
        var ws = new TestWorkspace();
        using var _ = ws;
        var clock = new FakeClock(VietnamTime.ToUnixMs(new DateOnly(2026, 12, 20), 9, 0, 0));
        var fault = new ToggleableFaultInjector();
        var repo = new SqliteKiemTamRepository(ws.Paths, clock, fault);
        var coord = new SessionCoordinator(repo, clock);
        await coord.InitializeAsync();

        var task = (await coord.CreateTaskAsync("Việc ngoại tuyến", true)).Value!;
        var s = (await coord.StartTaskAsync(task.Id, null)).Value!;
        clock.AdvanceMinutes(10);

        fault.FailOperation = "StopRunning";
        fault.ExceptionToThrow = new SqliteException("database or disk is full", 13);
        var stopFail = await coord.StopAsync(s.Id);
        Assert.False(stopFail.IsSuccess);
        Assert.Contains("hết dung lượng", stopFail.ErrorMessage);
        Assert.Equal(s.Id, coord.CurrentSnapshot.RunningSession!.Id);
    }

    [Fact]
    public async Task TC30_FR32_FailedSchemaUpgradeCreatesBackupAndRestoresOriginalDatabase()
    {
        var ws = new TestWorkspace();
        using var _ = ws;
        var clock = new FakeClock(VietnamTime.ToUnixMs(new DateOnly(2026, 12, 20), 8, 0, 0));

        // Seed v1 database with real task and closed session
        var repoV1 = new SqliteKiemTamRepository(ws.Paths, clock);
        var coordV1 = new SessionCoordinator(repoV1, clock);
        await coordV1.InitializeAsync();
        var t = (await coordV1.CreateTaskAsync("Dữ liệu trước nâng cấp", true)).Value!;
        var s = (await coordV1.StartTaskAsync(t.Id, null)).Value!;
        clock.AdvanceMinutes(42);
        await coordV1.StopAsync(s.Id);
        repoV1.ConnectionFactory.CheckpointAndClosePools();

        // Attempt upgrade to v2 with failing migration step
        var repoV2 = new SqliteKiemTamRepository(
            ws.Paths,
            clock,
            migrationSteps: [new SchemaV1Migration(), new FailingV2Migration()]);

        var ex = Assert.Throws<DatabaseMigrationException>(() => repoV2.Initialize());
        Assert.NotNull(ex.BackupPath);
        Assert.True(File.Exists(ex.BackupPath));

        // Reopen with v1 -> schema version still 1 and all tasks/hours intact
        var repoRecovered = new SqliteKiemTamRepository(ws.Paths, clock);
        var coordRecovered = new SessionCoordinator(repoRecovered, clock);
        await coordRecovered.InitializeAsync();

        using (var conn = repoRecovered.ConnectionFactory.OpenConnection())
        {
            Assert.Equal(1, DatabaseMigrator.ReadUserVersion(conn));
        }
        Assert.Single(coordRecovered.CurrentSnapshot.Tasks);
        Assert.Equal("Dữ liệu trước nâng cấp", coordRecovered.CurrentSnapshot.Tasks[0].Title);
        Assert.Equal(42 * 60_000L, coordRecovered.CurrentSnapshot.GetTaskTotalMs(t.Id, clock.UtcNowMs));
    }
}
