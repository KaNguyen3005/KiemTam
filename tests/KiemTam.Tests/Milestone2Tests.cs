using KiemTam.Core.Data;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;
using KiemTam.Tests.Helpers;
using Xunit;

namespace KiemTam.Tests;

public sealed class Milestone2Tests
{
    private static readonly DateOnly BaseDate = new(2026, 12, 20);

    private static (TestWorkspace Ws, FakeClock Clock, ToggleableFaultInjector Fault, SqliteKiemTamRepository Repo, SessionCoordinator Coord) CreateEnv(int hour = 9, int minute = 0)
    {
        var ws = new TestWorkspace();
        var clock = new FakeClock(VietnamTime.ToUnixMs(BaseDate, hour, minute, 0));
        var fault = new ToggleableFaultInjector();
        var repo = new SqliteKiemTamRepository(ws.Paths, clock, fault);
        var coord = new SessionCoordinator(repo, clock);
        coord.InitializeAsync().GetAwaiter().GetResult();
        return (ws, clock, fault, repo, coord);
    }

    [Fact]
    public async Task TC02_FR02_FR04_EditRunningTaskAndVietnameseAccentInsensitiveSearch()
    {
        var (ws, clock, _, _, coord) = CreateEnv(8, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Đọc tài liệu cũ", true)).Value!;
        var s = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(12);

        // Edit title & note while running
        var updated = await coord.UpdateTaskAsync(taskA.Id, "Đọc chương hai", "Tiếp từ mục 2.3");
        Assert.True(updated.IsSuccess);
        Assert.Equal(taskA.Id, updated.Value!.Id);
        Assert.Equal(s.StartMs, coord.CurrentSnapshot.RunningSession!.StartMs);

        // Search ignoring accents, case, and đ/Đ
        var results = coord.SearchTasks(TaskFilterMode.Open, "doc chuong hai");
        Assert.Single(results);
        Assert.Equal(taskA.Id, results[0].Id);

        // Reload from SQLite simulates restart
        var repo2 = new SqliteKiemTamRepository(ws.Paths, clock);
        var coord2 = new SessionCoordinator(repo2, clock);
        await coord2.InitializeAsync();
        var persisted = coord2.CurrentSnapshot.Tasks.Single(t => t.Id == taskA.Id);
        Assert.Equal("Tiếp từ mục 2.3", persisted.NextStep);
        Assert.Equal(s.StartMs, coord2.CurrentSnapshot.RunningSession!.StartMs);
    }

    [Fact]
    public async Task TC03_FR03_PinFiveTasksUnpinRunningCrossMidnight()
    {
        var (ws, clock, _, _, coord) = CreateEnv(23, 50);
        using var _ = ws;

        var tasks = new List<TaskItem>();
        for (int i = 1; i <= 5; i++)
        {
            var t = (await coord.CreateTaskAsync($"Việc {i}", true)).Value!;
            tasks.Add(t);
            clock.AdvanceSeconds(1);
        }

        // Start task 5 (most recently pinned)
        var s = (await coord.StartTaskAsync(tasks[4].Id, null)).Value!;

        // Unpin running task -> session MUST keep running
        var unpinRes = await coord.SetPinnedAsync(tasks[4].Id, false);
        Assert.True(unpinRes.IsSuccess);
        Assert.False(unpinRes.Value!.IsPinned);
        Assert.Equal(s.Id, coord.CurrentSnapshot.RunningSession!.Id);

        // Cross midnight into next day
        clock.AdvanceMinutes(20);
        Assert.Equal(new DateOnly(2026, 12, 21), VietnamTime.ToVietnamDate(clock.UtcNowMs));

        // Four remaining pinned tasks still present; running task is primary so all 4 are in remaining pinned list
        var remaining = coord.GetRemainingPinnedTodayTasks();
        Assert.Equal(4, remaining.Count);
        Assert.Equal(tasks[3].Id, remaining[0].Id); // most recently pinned first
        Assert.Equal(3, remaining.Take(3).Count());
        Assert.Single(remaining.Skip(3)); // available via "Xem thêm"
    }

    [Fact]
    public async Task TC04_FR05_FR06_ArchiveRestoreReopenLifecycle()
    {
        var (ws, clock, _, _, coord) = CreateEnv(9, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc cần lưu trữ", true)).Value!;
        var s = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(15);

        // Archiving running task MUST be blocked
        var blockedArchive = await coord.ArchiveTaskAsync(taskA.Id);
        Assert.False(blockedArchive.IsSuccess);
        Assert.Equal(ErrorCodes.TaskRunning, blockedArchive.ErrorCode);

        // Complete -> Archive -> Restore -> Reopen
        var comp = await coord.CompleteTaskAsync(taskA.Id, s.Id);
        Assert.True(comp.IsSuccess);
        var completedAt = comp.Value!.Task.CompletedAt;
        Assert.NotNull(completedAt);

        var archived = await coord.ArchiveTaskAsync(taskA.Id);
        Assert.True(archived.IsSuccess);
        Assert.True(archived.Value!.IsArchived);
        Assert.Equal(completedAt, archived.Value.CompletedAt);
        Assert.False(archived.Value.IsPinned);

        // Reopen archived task must fail until restored
        var reopenWhileArchived = await coord.ReopenTaskAsync(taskA.Id);
        Assert.False(reopenWhileArchived.IsSuccess);

        var restored = await coord.RestoreTaskAsync(taskA.Id);
        Assert.True(restored.IsSuccess);
        Assert.False(restored.Value!.IsArchived);
        Assert.Equal(completedAt, restored.Value.CompletedAt);
        Assert.Equal(15 * 60_000L, coord.CurrentSnapshot.GetTaskTotalMs(taskA.Id, clock.UtcNowMs));

        var reopened = await coord.ReopenTaskAsync(taskA.Id);
        Assert.True(reopened.IsSuccess);
        Assert.True(reopened.Value!.IsOpen);
        Assert.Null(reopened.Value.CompletedAt);
        Assert.Null(reopened.Value.PinnedAt);
        Assert.Equal(15 * 60_000L, coord.CurrentSnapshot.GetTaskTotalMs(taskA.Id, clock.UtcNowMs));
    }

    [Fact]
    public async Task TC08_FR10_CompleteTaskBWhileTaskARuns()
    {
        var (ws, clock, _, _, coord) = CreateEnv(10, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc A", true)).Value!;
        var taskB = (await coord.CreateTaskAsync("Việc B", true)).Value!;
        var sA = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(5);

        var compB = await coord.CompleteTaskAsync(taskB.Id, sA.Id);
        Assert.True(compB.IsSuccess);
        Assert.True(compB.Value!.OtherTaskStillRunning);
        Assert.Equal(0L, compB.Value.TaskTotalMs);
        Assert.Equal(sA.Id, coord.CurrentSnapshot.RunningSession!.Id);
        Assert.Equal(taskA.Id, coord.CurrentSnapshot.RunningTask!.Id);
    }

    [Fact]
    public async Task TC09_FR11_SwitchTaskAtomicallySharesExactBoundary()
    {
        var (ws, clock, _, _, coord) = CreateEnv(9, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc A", true)).Value!;
        var taskB = (await coord.CreateTaskAsync("Việc B", true)).Value!;

        var sA = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(20); // 09:20
        var sw = await coord.SwitchTaskAsync(taskB.Id, sA.Id);
        Assert.True(sw.IsSuccess);

        clock.AdvanceMinutes(10); // 09:30
        var stopB = await coord.StopAsync(sw.Value!.NewRunningSession.Id);
        Assert.True(stopB.IsSuccess);

        Assert.True(coord.CurrentSnapshot.Tasks.Single(t => t.Id == taskA.Id).IsOpen);
        Assert.Equal(20 * 60_000L, coord.CurrentSnapshot.GetTaskTotalMs(taskA.Id, clock.UtcNowMs));
        Assert.Equal(10 * 60_000L, coord.CurrentSnapshot.GetTaskTotalMs(taskB.Id, clock.UtcNowMs));
        Assert.Equal(sw.Value.StoppedSession!.EndMs, sw.Value.NewRunningSession.StartMs);
        Assert.Equal(30 * 60_000L, coord.CurrentSnapshot.Sessions.Sum(x => x.GetDurationMs(clock.UtcNowMs)));
    }

    [Fact]
    public async Task TC10_FR12_NoInterruptAt25Or50MinutesAndRestDoesNotCount()
    {
        var (ws, clock, _, _, coord) = CreateEnv(8, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Đọc chuyên sâu", true)).Value!;
        var s = (await coord.StartTaskAsync(taskA.Id, null)).Value!;

        clock.AdvanceMinutes(25);
        Assert.Equal(s.Id, coord.CurrentSnapshot.RunningSession!.Id);
        clock.AdvanceMinutes(25);
        Assert.Equal(s.Id, coord.CurrentSnapshot.RunningSession!.Id);
        clock.AdvanceMinutes(5); // 55 minutes

        var comp = await coord.CompleteTaskAsync(taskA.Id, s.Id);
        Assert.True(comp.IsSuccess);
        Assert.Equal(55 * 60_000L, comp.Value!.TaskTotalMs);

        // Simulate 17-minute free rest
        clock.AdvanceMinutes(17);
        Assert.Null(coord.CurrentSnapshot.RunningSession);
        Assert.Equal(55 * 60_000L, coord.CurrentSnapshot.GetTaskTotalMs(taskA.Id, clock.UtcNowMs));
        Assert.Single(coord.CurrentSnapshot.Sessions);
    }

    [Fact]
    public async Task TC12_FR17_StaleStopIgnoredAndFailedSwitchKeepsARunning()
    {
        var (ws, clock, fault, _, coord) = CreateEnv(9, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc A", true)).Value!;
        var taskB = (await coord.CreateTaskAsync("Việc B", true)).Value!;

        var sA = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(5);

        // Failed switch transaction must rollback completely so A stays running
        fault.FailOperation = "SwitchTask";
        var failedSwitch = await coord.SwitchTaskAsync(taskB.Id, sA.Id);
        Assert.False(failedSwitch.IsSuccess);
        Assert.Equal(sA.Id, coord.CurrentSnapshot.RunningSession!.Id);
        Assert.Equal(taskA.Id, coord.CurrentSnapshot.RunningTask!.Id);

        // Clear fault and switch A -> B
        fault.FailOperation = null;
        var sw = await coord.SwitchTaskAsync(taskB.Id, sA.Id);
        Assert.True(sw.IsSuccess);

        // Late stop command from tray carrying old session ID (sA.Id) must be ignored
        clock.AdvanceMinutes(3);
        var staleStop = await coord.StopAsync(sA.Id);
        Assert.False(staleStop.IsSuccess);
        Assert.True(staleStop.WasIgnoredStaleCommand);
        Assert.Equal(sw.Value!.NewRunningSession.Id, coord.CurrentSnapshot.RunningSession!.Id);
        Assert.Equal(taskB.Id, coord.CurrentSnapshot.RunningTask!.Id);
    }

    [Fact]
    public async Task TC13_FR15_FR16_EditOverlapRejectedThenValidEditThenDelete()
    {
        var (ws, clock, _, _, coord) = CreateEnv(8, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc A", true)).Value!;
        var taskB = (await coord.CreateTaskAsync("Việc B", true)).Value!;

        var sA = (await coord.StartTaskAsync(taskA.Id, null)).Value!;
        clock.AdvanceMinutes(60); // 09:00
        var sw = await coord.SwitchTaskAsync(taskB.Id, sA.Id);
        clock.AdvanceMinutes(30); // 09:30
        var stopB = await coord.StopAsync(sw.Value!.NewRunningSession.Id);

        var sessionA = coord.CurrentSnapshot.Sessions.Single(s => s.Id == sA.Id);
        var sessionB = coord.CurrentSnapshot.Sessions.Single(s => s.Id == stopB.Value!.StoppedSession!.Id);

        // Reject extending A to 09:01 and identify B as conflict
        var end0901 = VietnamTime.ToUnixMs(BaseDate, 9, 1, 0);
        var overlapRes = await coord.EditClosedSessionAsync(sessionA.Id, sessionA.StartMs, sessionA.EndMs!.Value, sessionA.StartMs, end0901);
        Assert.False(overlapRes.IsSuccess);
        Assert.Equal(ErrorCodes.SessionOverlap, overlapRes.ErrorCode);
        Assert.NotNull(overlapRes.Conflict);
        Assert.Equal("Việc B", overlapRes.Conflict!.ConflictingTaskTitle);

        // Valid edit: shorten A to 08:40 -> total 40 + 30 = 70 minutes
        var end0840 = VietnamTime.ToUnixMs(BaseDate, 8, 40, 0);
        var validEdit = await coord.EditClosedSessionAsync(sessionA.Id, sessionA.StartMs, sessionA.EndMs.Value, sessionA.StartMs, end0840);
        Assert.True(validEdit.IsSuccess);
        Assert.Equal(70 * 60_000L, coord.CurrentSnapshot.Sessions.Sum(s => s.GetDurationMs(clock.UtcNowMs)));

        // Delete B -> total 40 minutes, task B record remains
        var delRes = await coord.DeleteClosedSessionAsync(sessionB.Id);
        Assert.True(delRes.IsSuccess);
        Assert.Equal(40 * 60_000L, coord.CurrentSnapshot.Sessions.Sum(s => s.GetDurationMs(clock.UtcNowMs)));
        Assert.Contains(coord.CurrentSnapshot.Tasks, t => t.Id == taskB.Id);
    }

    [Fact]
    public async Task TC14_FR13_FR15_ClockRevertedAndFutureEndBlockedThenRecovers()
    {
        var (ws, clock, _, _, coord) = CreateEnv(10, 0);
        using var _ = ws;

        var taskA = (await coord.CreateTaskAsync("Việc kiểm tra giờ", true)).Value!;
        var s = (await coord.StartTaskAsync(taskA.Id, null)).Value!;

        // System clock reverts before session start (09:50)
        clock.UtcNowMs = VietnamTime.ToUnixMs(BaseDate, 9, 50, 0);
        Assert.True(coord.IsClockReverted);
        Assert.Equal("00:00:00", DurationFormatter.FormatClock(clock.UtcNowMs - s.StartMs));

        var stopWhileReverted = await coord.StopAsync(s.Id);
        Assert.False(stopWhileReverted.IsSuccess);
        Assert.Equal(ErrorCodes.ClockReverted, stopWhileReverted.ErrorCode);
        Assert.Equal(s.Id, coord.CurrentSnapshot.RunningSession!.Id);

        // Future end time rejected
        var futureEnd = VietnamTime.ToUnixMs(BaseDate, 10, 30, 0);
        var futureRes = await coord.CloseRunningSessionAtAsync(s.Id, futureEnd);
        Assert.False(futureRes.IsSuccess);
        Assert.Equal(ErrorCodes.FutureTimestamp, futureRes.ErrorCode);

        // Clock becomes valid again (10:15) -> stop succeeds
        clock.UtcNowMs = VietnamTime.ToUnixMs(BaseDate, 10, 15, 0);
        var stopOk = await coord.StopAsync(s.Id);
        Assert.True(stopOk.IsSuccess);
        Assert.Equal(15 * 60_000L, stopOk.Value!.DurationMs);
    }
}
