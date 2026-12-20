using KiemTam.Core.Data;
using KiemTam.Core.Services;
using KiemTam.Core.Time;
using KiemTam.Tests.Helpers;
using Xunit;

namespace KiemTam.Tests;

public sealed class Milestone1Tests
{
    private static readonly DateOnly BaseDate = new(2026, 12, 20);

    private static (TestWorkspace Ws, FakeClock Clock, SqliteKiemTamRepository Repo, SessionCoordinator Coord) CreateEnv(int hour = 8, int minute = 0)
    {
        var ws = new TestWorkspace();
        var clock = new FakeClock(VietnamTime.ToUnixMs(BaseDate, hour, minute, 0));
        var repo = new SqliteKiemTamRepository(ws.Paths, clock);
        var coord = new SessionCoordinator(repo, clock);
        coord.InitializeAsync().GetAwaiter().GetResult();
        return (ws, clock, repo, coord);
    }

    [Fact]
    public async Task TC01_FR01_EmptyStoreValidationAndTrimAndPin()
    {
        var (ws, _, _, coord) = CreateEnv();
        using var _ = ws;

        // Empty store must have zero sample data
        Assert.Empty(coord.CurrentSnapshot.Tasks);
        Assert.Empty(coord.CurrentSnapshot.Sessions);
        Assert.Null(coord.CurrentSnapshot.RunningSession);

        // Whitespace-only title rejected with guidance
        var whitespaceRes = await coord.CreateTaskAsync("     ", pinImmediately: true);
        Assert.False(whitespaceRes.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(whitespaceRes.ErrorMessage));
        Assert.Empty(coord.CurrentSnapshot.Tasks);

        // 121-character title rejected with guidance
        var tooLong = new string('a', 121);
        var tooLongRes = await coord.CreateTaskAsync(tooLong, pinImmediately: true);
        Assert.False(tooLongRes.IsSuccess);
        Assert.Contains("120", tooLongRes.ErrorMessage);
        Assert.Empty(coord.CurrentSnapshot.Tasks);

        // Valid title with surrounding spaces trimmed and pinned on Today
        var okRes = await coord.CreateTaskAsync("  Vẽ sơ đồ  ", pinImmediately: true);
        Assert.True(okRes.IsSuccess);
        Assert.Single(coord.CurrentSnapshot.Tasks);
        var created = coord.CurrentSnapshot.Tasks[0];
        Assert.Equal("Vẽ sơ đồ", created.Title);
        Assert.True(created.IsPinned);
        Assert.True(created.IsOpen);
    }

    [Fact]
    public async Task TC05_FR07_FR09_StartStopResumeAccumulatesTwoSessions()
    {
        var (ws, clock, _, coord) = CreateEnv(8, 10);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Soạn dàn ý chương 2", true)).Value!;

        // 08:10 start A
        var s1 = await coord.StartTaskAsync(taskA.Id, null);
        Assert.True(s1.IsSuccess);

        // Repeated start on same running task keeps original startMs
        clock.AdvanceMinutes(2);
        var s1Repeat = await coord.StartTaskAsync(taskA.Id, s1.Value!.Id);
        Assert.True(s1Repeat.IsSuccess);
        Assert.Equal(s1.Value.StartMs, s1Repeat.Value!.StartMs);

        // 08:28 stop (18 minutes)
        clock.AdvanceMinutes(16);
        var stop1 = await coord.StopAsync(s1.Value.Id);
        Assert.True(stop1.IsSuccess);
        Assert.Equal(18 * 60_000L, stop1.Value!.DurationMs);
        Assert.Equal("18 phút", DurationFormatter.FormatCompact(stop1.Value.DurationMs));

        // 12-minute break
        clock.AdvanceMinutes(12);

        // 08:40 resume A
        var s2 = await coord.StartTaskAsync(taskA.Id, null);
        Assert.True(s2.IsSuccess);

        // 09:12 check running clock before stopping: 00:32:00
        clock.AdvanceMinutes(32);
        var elapsedNow = clock.UtcNowMs - coord.CurrentSnapshot.RunningSession!.StartMs;
        Assert.Equal("00:32:00", DurationFormatter.FormatClock(elapsedNow));

        // Stop -> 50 minutes total across 2 closed sessions, task A still open
        var stop2 = await coord.StopAsync(s2.Value!.Id);
        Assert.True(stop2.IsSuccess);
        Assert.Equal(32 * 60_000L, stop2.Value!.DurationMs);
        Assert.Equal(50 * 60_000L, stop2.Value.TaskTotalMs);
        Assert.Equal(2, coord.CurrentSnapshot.Sessions.Count);
        Assert.All(coord.CurrentSnapshot.Sessions, s => Assert.False(s.IsRunning));
        Assert.True(coord.CurrentSnapshot.Tasks.Single(t => t.Id == taskA.Id).IsOpen);
    }

    [Fact]
    public async Task TC06_FR08_QuickStartDoubleClickCreatesSingleTaskAndRenameKeepsStart()
    {
        var (ws, clock, _, coord) = CreateEnv(9, 0);
        using var _ = ws;

        // Simulate double-click calling QuickStart concurrently with null expected session
        var t1 = coord.QuickStartAsync(null);
        var t2 = coord.QuickStartAsync(null);
        var results = await Task.WhenAll(t1, t2);

        Assert.Single(results, r => r.IsSuccess);
        Assert.Single(results, r => !r.IsSuccess && r.WasIgnoredStaleCommand);
        Assert.Single(coord.CurrentSnapshot.Tasks);
        Assert.Single(coord.CurrentSnapshot.Sessions);

        var createdTask = coord.CurrentSnapshot.Tasks[0];
        var runningSession = coord.CurrentSnapshot.RunningSession!;
        var originalStartMs = runningSession.StartMs;
        Assert.Equal("Việc chưa đặt tên", createdTask.Title);

        clock.AdvanceMinutes(5);
        var renameRes = await coord.UpdateTaskAsync(createdTask.Id, "Đọc chương mở đầu", "Ghi chú tiếp");
        Assert.True(renameRes.IsSuccess);
        Assert.Equal(createdTask.Id, coord.CurrentSnapshot.RunningTask!.Id);
        Assert.Equal("Đọc chương mở đầu", coord.CurrentSnapshot.RunningTask!.Title);
        Assert.Equal(originalStartMs, coord.CurrentSnapshot.RunningSession!.StartMs);
    }

    [Fact]
    public async Task TC07_FR10_CompleteLastPinnedTaskTwiceIsIdempotent()
    {
        var (ws, clock, _, coord) = CreateEnv(10, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc cuối cùng", true)).Value!;
        var s = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(14);

        var c1 = await coord.CompleteTaskAsync(taskA.Id, s.Id);
        var c2 = await coord.CompleteTaskAsync(taskA.Id, s.Id);

        Assert.True(c1.IsSuccess);
        Assert.Equal(14 * 60_000L, c1.Value!.SessionDurationMs);
        Assert.Equal(14 * 60_000L, c1.Value.TaskTotalMs);
        Assert.True(c1.Value.AllPinnedCompleted);

        Assert.True(c2.IsSuccess);
        Assert.True(c2.Value!.WasAlreadyCompleted);
        Assert.Single(coord.CurrentSnapshot.Sessions);
        Assert.Null(coord.CurrentSnapshot.RunningSession);
        Assert.True(coord.CurrentSnapshot.Tasks.Single(t => t.Id == taskA.Id).IsCompleted);
    }

    [Fact]
    public async Task TC11_FR13_FR14_CrashRecoveryAfterFourHoursAndCloseAtCustomTime()
    {
        var (ws, clock, _, coord) = CreateEnv(8, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Viết báo cáo", true)).Value!;
        var started = (await coord.StartTaskAsync(taskA.Id, null)).Value!;

        // Simulate forced termination & reopening app at 12:10 on same SQLite database
        clock.UtcNowMs = VietnamTime.ToUnixMs(BaseDate, 12, 10, 0);
        var repoReopened = new SqliteKiemTamRepository(ws.Paths, clock);
        var coordReopened = new SessionCoordinator(repoReopened, clock);
        await coordReopened.InitializeAsync();

        var snap = coordReopened.CurrentSnapshot;
        Assert.NotNull(snap.RunningSession);
        Assert.Equal(started.Id, snap.RunningSession!.Id);
        Assert.Equal(started.StartMs, snap.RunningSession.StartMs);
        Assert.Equal("04:10:00", DurationFormatter.FormatClock(clock.UtcNowMs - snap.RunningSession.StartMs));
        Assert.True(snap.IsRunningOverFourHours(clock.UtcNowMs));

        // User chooses to close session at 09:00
        var endAtNine = VietnamTime.ToUnixMs(BaseDate, 9, 0, 0);
        var closed = await coordReopened.CloseRunningSessionAtAsync(snap.RunningSession.Id, endAtNine);
        Assert.True(closed.IsSuccess);
        Assert.Equal(60 * 60_000L, closed.Value!.DurationMs);
        Assert.Equal(60 * 60_000L, closed.Value.TaskTotalMs);
        Assert.Null(coordReopened.CurrentSnapshot.RunningSession);
    }
}
