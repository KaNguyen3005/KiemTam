using System.Diagnostics;
using System.Runtime.InteropServices;
using KiemTam.Core.Data;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;
using KiemTam.Tests.Helpers;
using Microsoft.Data.Sqlite;
using Xunit;
using Xunit.Abstractions;

namespace KiemTam.Tests;

public sealed class PerformanceBenchmarkTests
{
    private readonly ITestOutputHelper _output;

    public PerformanceBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task TC24_NFR02_ThousandTasksTenThousandSessionsPerformance()
    {
        var ws = new TestWorkspace();
        using var _ = ws;
        var baseDay = new DateOnly(2026, 12, 20);
        var nowMs = VietnamTime.ToUnixMs(baseDay, 20, 0, 0);
        var clock = new FakeClock(nowMs);
        var repo = new SqliteKiemTamRepository(ws.Paths, clock);
        repo.Initialize();

        // Bulk seed 1,000 tasks & 10,000 non-overlapping closed sessions across ~340 days
        var seedSw = Stopwatch.StartNew();
        using (var conn = repo.ConnectionFactory.OpenConnection())
        using (var tx = conn.BeginTransaction(deferred: false))
        {
            using var taskCmd = conn.CreateCommand();
            taskCmd.Transaction = tx;
            taskCmd.CommandText = """
                INSERT INTO tasks (id, title, next_step, created_at, updated_at, pinned_at, completed_at, archived_at)
                VALUES ($id, $title, '', $c, $u, $p, $done, NULL);
                """;
            var pId = taskCmd.Parameters.Add("$id", SqliteType.Text);
            var pTitle = taskCmd.Parameters.Add("$title", SqliteType.Text);
            var pC = taskCmd.Parameters.Add("$c", SqliteType.Integer);
            var pU = taskCmd.Parameters.Add("$u", SqliteType.Integer);
            var pP = taskCmd.Parameters.Add("$p", SqliteType.Integer);
            var pDone = taskCmd.Parameters.Add("$done", SqliteType.Integer);

            var startAnchorMs = VietnamTime.ToUnixMs(baseDay.AddDays(-340), 0, 0, 0);
            for (int i = 0; i < 1000; i++)
            {
                pId.Value = $"t_{i:D4}";
                pTitle.Value = $"Việc hiệu năng số {i + 1}";
                var ts = startAnchorMs + i * 3600_000L;
                pC.Value = ts;
                pU.Value = ts;
                pP.Value = i < 5 ? ts : DBNull.Value;
                pDone.Value = i >= 800 ? ts + 1000 : DBNull.Value;
                taskCmd.ExecuteNonQuery();
            }

            using var sessCmd = conn.CreateCommand();
            sessCmd.Transaction = tx;
            sessCmd.CommandText = """
                INSERT INTO sessions (id, task_id, start_ms, end_ms)
                VALUES ($id, $tid, $s, $e);
                """;
            var psId = sessCmd.Parameters.Add("$id", SqliteType.Text);
            var psTid = sessCmd.Parameters.Add("$tid", SqliteType.Text);
            var psS = sessCmd.Parameters.Add("$s", SqliteType.Integer);
            var psE = sessCmd.Parameters.Add("$e", SqliteType.Integer);

            // 10,000 sessions of 20 min spaced 40 min apart = 277 days (well before nowMs)
            long cursor = startAnchorMs;
            for (int i = 0; i < 10_000; i++)
            {
                psId.Value = $"s_{i:D5}";
                psTid.Value = $"t_{i % 800:D4}";
                psS.Value = cursor;
                psE.Value = cursor + 20 * 60_000L;
                sessCmd.ExecuteNonQuery();
                cursor += 40 * 60_000L;
            }

            tx.Commit();
        }
        seedSw.Stop();

        var coord = new SessionCoordinator(repo, clock);
        var openSw = Stopwatch.StartNew();
        await coord.InitializeAsync();
        var stats = new StatisticsService();
        var cal = stats.GetContributionCalendar(baseDay, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var seven = stats.GetLastSevenDays(baseDay, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var today = stats.GetDaySummary(baseDay, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        openSw.Stop();

        Assert.Equal(1000, coord.CurrentSnapshot.Tasks.Count);
        Assert.Equal(10_000, coord.CurrentSnapshot.Sessions.Count);
        Assert.Equal(53, cal.WeekCount);
        Assert.Equal(7, seven.Count);
        Assert.NotNull(today);

        // Warm-up 1 Start/Stop pair
        var targetTask = coord.CurrentSnapshot.Tasks.First(t => t.IsOpen).Id;
        var warmStart = await coord.StartTaskAsync(targetTask, null);
        clock.AdvanceSeconds(10);
        await coord.StopAsync(warmStart.Value!.Id);

        // Measure 20 Start & 20 Stop calls
        var startTimes = new List<double>(20);
        var stopTimes = new List<double>(20);

        for (int i = 0; i < 20; i++)
        {
            clock.AdvanceSeconds(5);
            var sw1 = Stopwatch.StartNew();
            var st = await coord.StartTaskAsync(targetTask, null);
            sw1.Stop();
            Assert.True(st.IsSuccess);
            startTimes.Add(sw1.Elapsed.TotalMilliseconds);

            clock.AdvanceSeconds(5);
            var sw2 = Stopwatch.StartNew();
            var sp = await coord.StopAsync(st.Value!.Id);
            sw2.Stop();
            Assert.True(sp.IsSuccess);
            stopTimes.Add(sw2.Elapsed.TotalMilliseconds);
        }

        var startPassed = startTimes.Count(ms => ms <= 200.0);
        var stopPassed = stopTimes.Count(ms => ms <= 200.0);

        _output.WriteLine($"Machine: OS={RuntimeInformation.OSDescription}, Arch={RuntimeInformation.OSArchitecture}, CPUs={Environment.ProcessorCount}, Framework={RuntimeInformation.FrameworkDescription}");
        _output.WriteLine($"Seed time: {seedSw.ElapsedMilliseconds} ms (1,000 tasks, 10,000 sessions)");
        _output.WriteLine($"Calendar load + compute (53 weeks + 7 days + today): {openSw.Elapsed.TotalMilliseconds:F2} ms (limit <= 1000 ms)");
        _output.WriteLine($"Start (ms): [{string.Join(", ", startTimes.Select(x => x.ToString("F1")))}] -> {startPassed}/20 <= 200 ms");
        _output.WriteLine($"Stop  (ms): [{string.Join(", ", stopTimes.Select(x => x.ToString("F1")))}] -> {stopPassed}/20 <= 200 ms");

        Assert.True(openSw.Elapsed.TotalMilliseconds <= 1000.0, $"Mở lịch mất {openSw.Elapsed.TotalMilliseconds:F1} ms (> 1000 ms)");
        Assert.True(startPassed >= 19, $"Start đạt {startPassed}/20 lần <= 200 ms (< 19)");
        Assert.True(stopPassed >= 19, $"Stop đạt {stopPassed}/20 lần <= 200 ms (< 19)");
    }
}
