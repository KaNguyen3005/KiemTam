using KiemTam.Core.Models;
using KiemTam.Core.Time;

namespace KiemTam.Core.Services;

public sealed record DayTaskTotal(
    string TaskId,
    string TaskTitle,
    long DurationMs,
    bool IsArchived);

public sealed record DaySessionSlice(
    string SessionId,
    string TaskId,
    string TaskTitle,
    long OriginalStartMs,
    long? OriginalEndMs,
    long SliceStartMs,
    long SliceEndMs,
    bool IsRunning)
{
    public long SliceDurationMs => Math.Max(0, SliceEndMs - SliceStartMs);
}

public sealed record DaySummary(
    DateOnly Date,
    long TotalMs,
    int Level,
    int SessionCount,
    int CompletedCount,
    bool IsLiveRunning,
    bool IsFuture,
    bool IsToday,
    IReadOnlyList<DayTaskTotal> TaskTotals,
    IReadOnlyList<DaySessionSlice> SessionSlices,
    IReadOnlyList<TaskItem> CompletedTasks)
{
    public bool HasCompletedTasks => CompletedCount > 0;
}

public sealed record CalendarDayCell(
    DateOnly Date,
    int WeekColumnIndex,
    int DayRowIndex,
    long TotalMs,
    int Level,
    int CompletedCount,
    bool IsToday,
    bool IsFuture)
{
    public bool HasCompletedTasks => CompletedCount > 0;
    public bool IsSelectable => !IsFuture;
}

public sealed record ContributionCalendar(
    DateOnly Today,
    DateOnly StartDate,
    DateOnly EndDate,
    int WeekCount,
    IReadOnlyList<CalendarDayCell> Cells);

public sealed class StatisticsService
{
    public DaySummary GetDaySummary(
        DateOnly date,
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        long nowMs)
    {
        var today = VietnamTime.ToVietnamDate(nowMs);
        var (dayStartMs, dayEndMs) = VietnamTime.GetDayBoundsMs(date);
        var isFuture = date > today;
        var isToday = date == today;

        if (isFuture)
        {
            return new DaySummary(date, 0, 0, 0, 0, false, true, false, [], [], []);
        }

        var taskMap = new Dictionary<string, TaskItem>(tasks.Count, StringComparer.Ordinal);
        for (int i = 0; i < tasks.Count; i++)
            taskMap[tasks[i].Id] = tasks[i];

        var perTaskMs = new Dictionary<string, long>(StringComparer.Ordinal);
        var slices = new List<DaySessionSlice>();
        long totalMs = 0;
        bool isLiveRunning = false;

        for (int i = 0; i < sessions.Count; i++)
        {
            var s = sessions[i];
            var effectiveEndMs = s.EndMs ?? nowMs;
            if (effectiveEndMs <= s.StartMs)
                continue;

            var overlap = VietnamTime.OverlapMs(s.StartMs, effectiveEndMs, dayStartMs, dayEndMs);
            if (overlap <= 0)
                continue;

            totalMs += overlap;
            if (s.IsRunning)
                isLiveRunning = true;

            perTaskMs.TryGetValue(s.TaskId, out var existing);
            perTaskMs[s.TaskId] = existing + overlap;

            var sliceStart = Math.Max(s.StartMs, dayStartMs);
            var sliceEnd = Math.Min(effectiveEndMs, dayEndMs);
            var title = taskMap.TryGetValue(s.TaskId, out var t) ? t.Title : "(Không rõ)";

            slices.Add(new DaySessionSlice(
                s.Id,
                s.TaskId,
                title,
                s.StartMs,
                s.EndMs,
                sliceStart,
                sliceEnd,
                s.IsRunning));
        }

        slices.Sort((a, b) =>
        {
            var cmp = a.SliceStartMs.CompareTo(b.SliceStartMs);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.SessionId, b.SessionId);
        });

        var taskTotals = perTaskMs
            .Select(kv =>
            {
                var found = taskMap.TryGetValue(kv.Key, out var task);
                return new DayTaskTotal(
                    kv.Key,
                    found ? task!.Title : "(Không rõ)",
                    kv.Value,
                    found && task!.IsArchived);
            })
            .OrderByDescending(x => x.DurationMs)
            .ThenBy(x => x.TaskId, StringComparer.Ordinal)
            .ToArray();

        var completedTasks = tasks
            .Where(t => t.CompletedAt.HasValue && t.CompletedAt.Value >= dayStartMs && t.CompletedAt.Value < dayEndMs)
            .OrderByDescending(t => t.CompletedAt!.Value)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToArray();

        return new DaySummary(
            Date: date,
            TotalMs: totalMs,
            Level: DurationFormatter.GetHeatmapLevel(totalMs),
            SessionCount: slices.Count,
            CompletedCount: completedTasks.Length,
            IsLiveRunning: isLiveRunning,
            IsFuture: false,
            IsToday: isToday,
            TaskTotals: taskTotals,
            SessionSlices: slices,
            CompletedTasks: completedTasks);
    }

    public IReadOnlyList<DaySummary> GetLastSevenDays(
        DateOnly today,
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        long nowMs)
    {
        var startDate = today.AddDays(-6);
        var (rangeStartMs, _) = VietnamTime.GetDayBoundsMs(startDate);
        var (_, rangeEndMs) = VietnamTime.GetDayBoundsMs(today);

        var dailyMs = new long[7];
        var dailySessionCount = new int[7];
        var dailyCompleted = new int[7];
        var dailyRunning = new bool[7];

        AggregateRange(rangeStartMs, rangeEndMs, 7, startDate, tasks, sessions, nowMs, dailyMs, dailySessionCount, dailyCompleted, dailyRunning);

        var result = new DaySummary[7];
        for (int i = 0; i < 7; i++)
        {
            var d = startDate.AddDays(i);
            var total = dailyMs[i];
            result[i] = new DaySummary(
                Date: d,
                TotalMs: total,
                Level: DurationFormatter.GetHeatmapLevel(total),
                SessionCount: dailySessionCount[i],
                CompletedCount: dailyCompleted[i],
                IsLiveRunning: dailyRunning[i],
                IsFuture: false,
                IsToday: d == today,
                TaskTotals: [],
                SessionSlices: [],
                CompletedTasks: []);
        }

        return result;
    }

    public ContributionCalendar GetContributionCalendar(
        DateOnly today,
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        long nowMs)
    {
        // 53 week columns ending at the week containing today; Monday (0) -> Sunday (6).
        const int weekCount = 53;
        var todayDow = VietnamTime.DayOfWeekMondayIndex(today);
        var currentWeekMonday = today.AddDays(-todayDow);
        var startDate = currentWeekMonday.AddDays(-(weekCount - 1) * 7);
        var endDate = currentWeekMonday.AddDays(6);
        var totalDays = weekCount * 7;

        var (rangeStartMs, _) = VietnamTime.GetDayBoundsMs(startDate);
        var (_, rangeEndMs) = VietnamTime.GetDayBoundsMs(today);

        var dailyMs = new long[totalDays];
        var dailySessionCount = new int[totalDays];
        var dailyCompleted = new int[totalDays];
        var dailyRunning = new bool[totalDays];

        AggregateRange(rangeStartMs, rangeEndMs, totalDays, startDate, tasks, sessions, nowMs, dailyMs, dailySessionCount, dailyCompleted, dailyRunning);

        var cells = new List<CalendarDayCell>(totalDays);
        for (int w = 0; w < weekCount; w++)
        {
            for (int r = 0; r < 7; r++)
            {
                var idx = w * 7 + r;
                var d = startDate.AddDays(idx);
                var isFuture = d > today;
                var ms = isFuture ? 0L : dailyMs[idx];
                var comp = isFuture ? 0 : dailyCompleted[idx];

                cells.Add(new CalendarDayCell(
                    Date: d,
                    WeekColumnIndex: w,
                    DayRowIndex: r,
                    TotalMs: ms,
                    Level: isFuture ? 0 : DurationFormatter.GetHeatmapLevel(ms),
                    CompletedCount: comp,
                    IsToday: d == today,
                    IsFuture: isFuture));
            }
        }

        return new ContributionCalendar(today, startDate, endDate, weekCount, cells);
    }

    private static void AggregateRange(
        long rangeStartMs,
        long rangeEndMs,
        int dayCount,
        DateOnly startDate,
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        long nowMs,
        long[] dailyMs,
        int[] dailySessionCount,
        int[] dailyCompleted,
        bool[] dailyRunning)
    {
        for (int i = 0; i < sessions.Count; i++)
        {
            var s = sessions[i];
            var end = s.EndMs ?? nowMs;
            if (end <= s.StartMs)
                continue;

            var clampedStart = Math.Max(s.StartMs, rangeStartMs);
            var clampedEnd = Math.Min(end, rangeEndMs);
            if (clampedEnd <= clampedStart)
                continue;

            var startIdx = (int)((clampedStart - rangeStartMs) / VietnamTime.MsPerDay);
            var lastMs = clampedEnd - 1;
            var endIdx = (int)((lastMs - rangeStartMs) / VietnamTime.MsPerDay);

            if (startIdx < 0) startIdx = 0;
            if (endIdx >= dayCount) endIdx = dayCount - 1;

            for (int idx = startIdx; idx <= endIdx; idx++)
            {
                var dStart = rangeStartMs + idx * VietnamTime.MsPerDay;
                var dEnd = dStart + VietnamTime.MsPerDay;
                var overlap = VietnamTime.OverlapMs(clampedStart, clampedEnd, dStart, dEnd);
                if (overlap > 0)
                {
                    dailyMs[idx] += overlap;
                    dailySessionCount[idx]++;
                    if (s.IsRunning)
                        dailyRunning[idx] = true;
                }
            }
        }

        for (int i = 0; i < tasks.Count; i++)
        {
            var completedAt = tasks[i].CompletedAt;
            if (!completedAt.HasValue)
                continue;

            var ts = completedAt.Value;
            if (ts < rangeStartMs || ts >= rangeEndMs)
                continue;

            var idx = (int)((ts - rangeStartMs) / VietnamTime.MsPerDay);
            if (idx >= 0 && idx < dayCount)
                dailyCompleted[idx]++;
        }
    }
}
