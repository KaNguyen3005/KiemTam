using KiemTam.Core.Data;
using KiemTam.Core.Models;

namespace KiemTam.Core.Services;

public sealed class SessionStateChangedEventArgs : EventArgs
{
    public SessionServiceSnapshot Snapshot { get; }
    public string Reason { get; }

    public SessionStateChangedEventArgs(SessionServiceSnapshot snapshot, string reason)
    {
        Snapshot = snapshot;
        Reason = reason;
    }
}

public interface ISessionCoordinator
{
    event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    SessionServiceSnapshot CurrentSnapshot { get; }
    long CurrentNowMs { get; }
    bool IsClockReverted { get; }

    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<SessionServiceSnapshot> ReloadFromStorageAsync(string reason = "reload", CancellationToken cancellationToken = default);

    Task<OperationResult<TaskItem>> CreateTaskAsync(string title, bool pinImmediately, CancellationToken cancellationToken = default);
    Task<OperationResult<TaskItem>> UpdateTaskAsync(string taskId, string title, string nextStep, CancellationToken cancellationToken = default);
    Task<OperationResult<TaskItem>> SetPinnedAsync(string taskId, bool isPinned, CancellationToken cancellationToken = default);
    Task<OperationResult<TaskItem>> ArchiveTaskAsync(string taskId, CancellationToken cancellationToken = default);
    Task<OperationResult<TaskItem>> RestoreTaskAsync(string taskId, CancellationToken cancellationToken = default);
    Task<OperationResult<TaskItem>> ReopenTaskAsync(string taskId, CancellationToken cancellationToken = default);

    Task<OperationResult<SessionRecord>> StartTaskAsync(string taskId, string? expectedRunningSessionId, long? capturedAtMs = null, CancellationToken cancellationToken = default);
    Task<OperationResult<(TaskItem Task, SessionRecord Session)>> QuickStartAsync(string? expectedRunningSessionId, long? capturedAtMs = null, CancellationToken cancellationToken = default);
    Task<OperationResult<StopSessionOutcome>> StopAsync(string? expectedRunningSessionId, long? capturedAtMs = null, CancellationToken cancellationToken = default);
    Task<OperationResult<CompleteTaskOutcome>> CompleteTaskAsync(string taskId, string? expectedRunningSessionId, long? capturedAtMs = null, CancellationToken cancellationToken = default);
    Task<OperationResult<SwitchTaskOutcome>> SwitchTaskAsync(string targetTaskId, string? expectedRunningSessionId, long? capturedAtMs = null, CancellationToken cancellationToken = default);
    Task<OperationResult<StopSessionOutcome>> CloseRunningSessionAtAsync(string sessionId, long endMs, CancellationToken cancellationToken = default);

    Task<OperationResult<SessionRecord>> EditClosedSessionAsync(
        string sessionId,
        long expectedStartMs,
        long expectedEndMs,
        long newStartMs,
        long newEndMs,
        CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteClosedSessionAsync(string sessionId, CancellationToken cancellationToken = default);

    Task<OperationResult> SetReduceMotionAsync(bool reduceMotion, CancellationToken cancellationToken = default);

    Task<OperationResult> RestoreFromBackupAsync(
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        AppSettings settings,
        CancellationToken cancellationToken = default);

    IReadOnlyList<TaskItem> SearchTasks(TaskFilterMode filter, string? query);
    TaskItem? GetPrimaryTodayTask(SessionServiceSnapshot? snapshot = null);
    IReadOnlyList<TaskItem> GetRemainingPinnedTodayTasks(SessionServiceSnapshot? snapshot = null);
}
