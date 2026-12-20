using KiemTam.Core.Data;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;
using KiemTam.Tests.Helpers;
using Xunit;

namespace KiemTam.Tests;

public sealed class Milestone3Tests
{
    private static (TestWorkspace Ws, FakeClock Clock, ToggleableFaultInjector Fault, SessionCoordinator Coord) CreateEnv(DateOnly date, int hour, int minute)
    {
        var ws = new TestWorkspace();
        var clock = new FakeClock(VietnamTime.ToUnixMs(date, hour, minute, 0));
        var fault = new ToggleableFaultInjector();
        var repo = new SqliteKiemTamRepository(ws.Paths, clock, fault);
        var coord = new SessionCoordinator(repo, clock);
        coord.InitializeAsync().GetAwaiter().GetResult();
        return (ws, clock, fault, coord);
    }

    [Fact]
    public async Task TC15_FR18_FR21_MidnightSplitSingleSession()
    {
        var day1 = new DateOnly(2026, 12, 19);
        var day2 = new DateOnly(2026, 12, 20);
        var (ws, clock, _, coord) = CreateEnv(day1, 23, 50);
        using var _ = ws;

        var task = (await coord.CreateTaskAsync("Đọc qua nửa đêm", true)).Value!;
        var s = (await coord.StartTaskAsync(task.Id, null)).Value!;

        clock.UtcNowMs = VietnamTime.ToUnixMs(day2, 0, 15, 0);
        var stop = await coord.StopAsync(s.Id);
        Assert.True(stop.IsSuccess);

        var stats = new StatisticsService();
        var d1 = stats.GetDaySummary(day1, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var d2 = stats.GetDaySummary(day2, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);

        Assert.Equal(10 * 60_000L, d1.TotalMs);
        Assert.Single(d1.SessionSlices);
        Assert.Equal(15 * 60_000L, d2.TotalMs);
        Assert.Single(d2.SessionSlices);
        Assert.Single(coord.CurrentSnapshot.Sessions);
        Assert.Equal(25 * 60_000L, coord.CurrentSnapshot.GetTaskTotalMs(task.Id, clock.UtcNowMs));
    }

    [Fact]
    public void TC16_FR20_HeatmapLevelsAndSubMinuteRounding()
    {
        Assert.Equal(0, DurationFormatter.GetHeatmapLevel(0));
        Assert.Equal(1, DurationFormatter.GetHeatmapLevel(1_000));
        Assert.Equal(1, DurationFormatter.GetHeatmapLevel(29 * 60_000L + 59_000L));
        Assert.Equal(2, DurationFormatter.GetHeatmapLevel(30 * 60_000L));
        Assert.Equal(2, DurationFormatter.GetHeatmapLevel(59 * 60_000L + 59_000L));
        Assert.Equal(3, DurationFormatter.GetHeatmapLevel(60 * 60_000L));
        Assert.Equal(3, DurationFormatter.GetHeatmapLevel(119 * 60_000L + 59_000L));
        Assert.Equal(4, DurationFormatter.GetHeatmapLevel(120 * 60_000L));

        Assert.Equal("< 1 phút", DurationFormatter.FormatCompact(30_000L));
        Assert.Equal("1 phút", DurationFormatter.FormatCompact(30_000L + 30_000L));
    }

    [Fact]
    public async Task TC17_FR18_21_FullSection02Scenario()
    {
        var day = new DateOnly(2026, 12, 20);
        var (ws, clock, _, coord) = CreateEnv(day, 8, 10);
        using var _ = ws;

        var t1 = (await coord.CreateTaskAsync("Soạn dàn ý chương 2", true)).Value!;
        var t2 = (await coord.CreateTaskAsync("Vẽ sơ đồ tư duy", true)).Value!;

        // 08:10 start t1 -> 08:28 stop (18m)
        var s1 = (await coord.StartTaskAsync(t1.Id, null)).Value!;
        clock.UtcNowMs = VietnamTime.ToUnixMs(day, 8, 28, 0);
        await coord.StopAsync(s1.Id);

        // 08:40 resume t1 -> 09:12 complete (32m, total 50m)
        clock.UtcNowMs = VietnamTime.ToUnixMs(day, 8, 40, 0);
        var s2 = (await coord.StartTaskAsync(t1.Id, null)).Value!;
        clock.UtcNowMs = VietnamTime.ToUnixMs(day, 9, 12, 0);
        var c1 = await coord.CompleteTaskAsync(t1.Id, s2.Id);
        Assert.Equal(50 * 60_000L, c1.Value!.TaskTotalMs);

        // 09:20 start t2 -> 09:35 complete (15m)
        clock.UtcNowMs = VietnamTime.ToUnixMs(day, 9, 20, 0);
        var s3 = (await coord.StartTaskAsync(t2.Id, null)).Value!;
        clock.UtcNowMs = VietnamTime.ToUnixMs(day, 9, 35, 0);
        await coord.CompleteTaskAsync(t2.Id, s3.Id);

        var stats = new StatisticsService();
        var summary = stats.GetDaySummary(day, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var seven = stats.GetLastSevenDays(day, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var cal = stats.GetContributionCalendar(day, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var todayCell = cal.Cells.Single(c => c.Date == day);

        Assert.Equal(65 * 60_000L, summary.TotalMs);
        Assert.Equal("1 giờ 05 phút", DurationFormatter.FormatCompact(summary.TotalMs));
        Assert.Equal(2, summary.CompletedCount);
        Assert.Equal(3, summary.SessionCount);
        Assert.Equal(3, summary.Level);
        Assert.Equal(7, seven.Count);
        Assert.Equal(3, todayCell.Level);
        Assert.True(todayCell.HasCompletedTasks);
        Assert.Equal(53, cal.WeekCount);
    }

    [Fact]
    public async Task TC18_FR19_21_EmptyWeekZeroSessionCompletedTaskFutureLocked()
    {
        var day = new DateOnly(2026, 12, 20);
        var (ws, clock, _, coord) = CreateEnv(day, 15, 0);
        using var _ = ws;

        var task = (await coord.CreateTaskAsync("Đánh dấu không bấm giờ", true)).Value!;
        await coord.CompleteTaskAsync(task.Id, null);

        var stats = new StatisticsService();
        var seven = stats.GetLastSevenDays(day, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var cal = stats.GetContributionCalendar(day, coord.CurrentSnapshot.Tasks, coord.CurrentSnapshot.Sessions, clock.UtcNowMs);
        var todayCell = cal.Cells.Single(c => c.Date == day);
        var tomorrowCell = cal.Cells.FirstOrDefault(c => c.Date == day.AddDays(1));

        Assert.Equal(7, seven.Count);
        Assert.All(seven, d => Assert.Equal(0L, d.TotalMs));
        Assert.Equal(0, todayCell.Level);
        Assert.True(todayCell.HasCompletedTasks);
        if (tomorrowCell != null)
        {
            Assert.True(tomorrowCell.IsFuture);
            Assert.False(tomorrowCell.IsSelectable);
        }
    }

    [Fact]
    public async Task TC21_FR25_FR26_ExportBlockedWhileRunningRoundTripAndSection09SampleJson()
    {
        // Set FakeClock to 2026-12-20 10:00:00 +07:00 so sample JSON (exportedAt=1797730200000 -> 08:30 VN) is in the past
        var day = new DateOnly(2026, 12, 20);
        var (ws, clock, _, coord) = CreateEnv(day, 10, 0);
        using var _ = ws;

        var backup = new BackupService();
        var t = (await coord.CreateTaskAsync("Việc xuất sao lưu", true)).Value!;
        var s = (await coord.StartTaskAsync(t.Id, null)).Value!;

        // Blocked while running
        var blocked = backup.ExportToJson(coord.CurrentSnapshot, clock.UtcNowMs);
        Assert.False(blocked.IsSuccess);
        Assert.Equal(ErrorCodes.RunningSessionExists, blocked.ErrorCode);

        // Stop -> export -> restore into fresh empty store
        clock.AdvanceMinutes(20);
        await coord.StopAsync(s.Id);
        await coord.UpdateTaskAsync(t.Id, t.Title, "Ghi chú sau dừng");
        var exported = backup.ExportToJson(coord.CurrentSnapshot, clock.UtcNowMs);
        Assert.True(exported.IsSuccess);

        var (wsEmpty, clockEmpty, _, coordEmpty) = CreateEnv(day, 11, 0);
        using var __ = wsEmpty;
        var preview = backup.ValidateJson(exported.Value!, clockEmpty.UtcNowMs);
        Assert.True(preview.IsValid);
        var restoreRes = await coordEmpty.RestoreFromBackupAsync(preview.Payload!.Tasks, preview.Payload.Sessions, preview.Payload.Settings);
        Assert.True(restoreRes.IsSuccess);
        Assert.Equal(t.Title, coordEmpty.CurrentSnapshot.Tasks[0].Title);
        Assert.Equal("Ghi chú sau dừng", coordEmpty.CurrentSnapshot.Tasks[0].NextStep);
        Assert.Equal(20 * 60_000L, coordEmpty.CurrentSnapshot.GetTaskTotalMs(t.Id, clockEmpty.UtcNowMs));

        // Test exact sample JSON from SRS §09
        const string sampleJson = """
            {
              "schemaVersion": 1,
              "exportedAt": 1797730200000,
              "settings": {"timeZone": "Asia/Ho_Chi_Minh", "reduceMotion": false},
              "tasks": [{
                "id": "t1", "title": "Vẽ sơ đồ tư duy", "nextStep": "Thêm ví dụ",
                "createdAt": 1797728400000, "updatedAt": 1797729300000,
                "pinnedAt": 1797728400000, "completedAt": null, "archivedAt": null
              }],
              "sessions": [{
                "id": "s1", "taskId": "t1",
                "startMs": 1797728400000, "endMs": 1797729300000
              }]
            }
            """;

        var samplePreview = backup.ValidateJson(sampleJson, clockEmpty.UtcNowMs);
        Assert.True(samplePreview.IsValid);
        await coordEmpty.RestoreFromBackupAsync(samplePreview.Payload!.Tasks, samplePreview.Payload.Sessions, samplePreview.Payload.Settings);

        var stats = new StatisticsService();
        var dec20 = stats.GetDaySummary(new DateOnly(2026, 12, 20), coordEmpty.CurrentSnapshot.Tasks, coordEmpty.CurrentSnapshot.Sessions, clockEmpty.UtcNowMs);
        Assert.Equal(15 * 60_000L, dec20.TotalMs);
    }

    [Fact]
    public async Task TC22_FR26_InvalidBackupsCancelAndMidWriteFailurePreserveOriginalData()
    {
        var day = new DateOnly(2026, 12, 20);
        var (ws, clock, fault, coord) = CreateEnv(day, 10, 0);
        using var _ = ws;

        var origTask = (await coord.CreateTaskAsync("Dữ liệu gốc", true)).Value!;
        var origStart = (await coord.StartTaskAsync(origTask.Id, null)).Value!;
        clock.AdvanceMinutes(30);
        await coord.StopAsync(origStart.Id);
        var beforeSnapshot = coord.CurrentSnapshot;

        var backup = new BackupService();

        // 1. Wrong schemaVersion
        var badVersion = """
            {"schemaVersion":2,"exportedAt":1797730200000,"settings":{"timeZone":"Asia/Ho_Chi_Minh","reduceMotion":false},"tasks":[],"sessions":[]}
            """;
        var p1 = backup.ValidateJson(badVersion, clock.UtcNowMs);
        Assert.False(p1.IsValid);
        Assert.Contains(p1.Errors, e => e.Contains("Phiên bản"));

        // 2. Missing referenced task
        var missingTask = """
            {"schemaVersion":1,"exportedAt":1797730200000,"settings":{"timeZone":"Asia/Ho_Chi_Minh","reduceMotion":false},"tasks":[],"sessions":[{"id":"s1","taskId":"missing","startMs":1797728400000,"endMs":1797729300000}]}
            """;
        var p2 = backup.ValidateJson(missingTask, clock.UtcNowMs);
        Assert.False(p2.IsValid);
        Assert.Contains(p2.Errors, e => e.Contains("không tồn tại"));

        // 3. Overlapping sessions
        var overlapping = """
            {"schemaVersion":1,"exportedAt":1797730200000,"settings":{"timeZone":"Asia/Ho_Chi_Minh","reduceMotion":false},"tasks":[{"id":"t1","title":"A","nextStep":"","createdAt":1797728400000,"updatedAt":1797729300000,"pinnedAt":null,"completedAt":null,"archivedAt":null}],"sessions":[{"id":"s1","taskId":"t1","startMs":1797728400000,"endMs":1797729300000},{"id":"s2","taskId":"t1","startMs":1797729000000,"endMs":1797729900000}]}
            """;
        var p3 = backup.ValidateJson(overlapping, clock.UtcNowMs);
        Assert.False(p3.IsValid);
        Assert.Contains(p3.Errors, e => e.Contains("chồng lấn"));

        // 4. Open session rejected
        var openSession = """
            {"schemaVersion":1,"exportedAt":1797730200000,"settings":{"timeZone":"Asia/Ho_Chi_Minh","reduceMotion":false},"tasks":[{"id":"t1","title":"A","nextStep":"","createdAt":1797728400000,"updatedAt":1797729300000,"pinnedAt":null,"completedAt":null,"archivedAt":null}],"sessions":[{"id":"s1","taskId":"t1","startMs":1797728400000,"endMs":null}]}
            """;
        var p4 = backup.ValidateJson(openSession, clock.UtcNowMs);
        Assert.False(p4.IsValid);
        Assert.Contains(p4.Errors, e => e.Contains("chưa đóng"));

        // 5. Simulate mid-write failure during restore -> rollback leaves original data intact
        var validJson = """
            {"schemaVersion":1,"exportedAt":1797730200000,"settings":{"timeZone":"Asia/Ho_Chi_Minh","reduceMotion":false},"tasks":[{"id":"t9","title":"Mới","nextStep":"","createdAt":1797728400000,"updatedAt":1797729300000,"pinnedAt":null,"completedAt":null,"archivedAt":null}],"sessions":[{"id":"s9","taskId":"t9","startMs":1797728400000,"endMs":1797729300000}]}
            """;
        var pValid = backup.ValidateJson(validJson, clock.UtcNowMs);
        Assert.True(pValid.IsValid);

        fault.FailOperation = "ReplaceAllFromBackup";
        var failedRestore = await coord.RestoreFromBackupAsync(pValid.Payload!.Tasks, pValid.Payload.Sessions, pValid.Payload.Settings);
        Assert.False(failedRestore.IsSuccess);

        // Verify original data unchanged 100%
        var afterSnapshot = coord.CurrentSnapshot;
        Assert.Equal(beforeSnapshot.Tasks.Count, afterSnapshot.Tasks.Count);
        Assert.Equal(beforeSnapshot.Tasks[0].Id, afterSnapshot.Tasks[0].Id);
        Assert.Equal(beforeSnapshot.Tasks[0].Title, afterSnapshot.Tasks[0].Title);
        Assert.Equal(beforeSnapshot.Sessions.Count, afterSnapshot.Sessions.Count);
        Assert.Equal(beforeSnapshot.Sessions[0].Id, afterSnapshot.Sessions[0].Id);
        Assert.Equal(30 * 60_000L, afterSnapshot.GetTaskTotalMs(origTask.Id, clock.UtcNowMs));
    }
}
