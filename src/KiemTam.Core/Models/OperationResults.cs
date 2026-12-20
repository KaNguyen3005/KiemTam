namespace KiemTam.Core.Models;

public enum TaskFilterMode
{
    Open,
    Completed,
    Archived
}

public sealed record OverlapConflict(
    string ConflictingSessionId,
    string ConflictingTaskId,
    string ConflictingTaskTitle,
    long StartMs,
    long? EndMs);

public sealed record OperationResult(
    bool IsSuccess,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    OverlapConflict? Conflict = null,
    long? CapturedTimestampMs = null,
    bool WasIgnoredStaleCommand = false)
{
    public static OperationResult Ok(long? capturedTimestampMs = null, bool ignoredStale = false)
        => new(true, null, null, null, capturedTimestampMs, ignoredStale);

    public static OperationResult Fail(
        string errorCode,
        string errorMessage,
        OverlapConflict? conflict = null,
        long? capturedTimestampMs = null)
        => new(false, errorCode, errorMessage, conflict, capturedTimestampMs, false);
}

public sealed record OperationResult<T>(
    bool IsSuccess,
    T? Value = default,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    OverlapConflict? Conflict = null,
    long? CapturedTimestampMs = null,
    bool WasIgnoredStaleCommand = false)
{
    public static OperationResult<T> Ok(T value, long? capturedTimestampMs = null, bool ignoredStale = false)
        => new(true, value, null, null, null, capturedTimestampMs, ignoredStale);

    public static OperationResult<T> Fail(
        string errorCode,
        string errorMessage,
        OverlapConflict? conflict = null,
        long? capturedTimestampMs = null)
        => new(false, default, errorCode, errorMessage, conflict, capturedTimestampMs, false);
}

public sealed record SessionServiceSnapshot(
    IReadOnlyList<TaskItem> Tasks,
    IReadOnlyList<SessionRecord> Sessions,
    SessionRecord? RunningSession,
    TaskItem? RunningTask,
    AppSettings Settings,
    long CapturedAtMs)
{
    public long GetTaskTotalMs(string taskId, long nowMs)
    {
        long total = 0;
        for (int i = 0; i < Sessions.Count; i++)
        {
            var s = Sessions[i];
            if (s.TaskId == taskId)
                total += s.GetDurationMs(nowMs);
        }
        return total;
    }

    public bool IsClockReverted(long nowMs)
        => RunningSession != null && nowMs < RunningSession.StartMs;

    public bool IsRunningOverFourHours(long nowMs)
        => RunningSession != null && nowMs - RunningSession.StartMs >= 4L * 3_600_000L;
}

public sealed record StopSessionOutcome(
    SessionRecord? StoppedSession,
    TaskItem Task,
    long DurationMs,
    long TaskTotalMs,
    bool DroppedEmptySession);

public sealed record CompleteTaskOutcome(
    TaskItem Task,
    SessionRecord? StoppedSession,
    long SessionDurationMs,
    long TaskTotalMs,
    bool AllPinnedCompleted,
    bool WasAlreadyCompleted,
    bool OtherTaskStillRunning);

public sealed record SwitchTaskOutcome(
    TaskItem PreviousTask,
    SessionRecord? StoppedSession,
    TaskItem TargetTask,
    SessionRecord NewRunningSession,
    long SwitchTimestampMs);
