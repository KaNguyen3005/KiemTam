using KiemTam.Core.Models;

namespace KiemTam.Core.Data;

public interface IKiemTamRepository
{
    void Initialize();
    SessionServiceSnapshot LoadSnapshot(long nowMs);
    AppSettings GetSettings();
    void SaveSettings(AppSettings settings);
    string? GetUiState(string key);
    void SetUiState(string key, string value);
    WindowPlacement LoadWindowPlacement();
    void SaveWindowPlacement(WindowPlacement placement);

    OperationResult<TaskItem> CreateTask(string title, bool pinImmediately, long nowMs);
    OperationResult<TaskItem> UpdateTask(string taskId, string title, string nextStep, long nowMs);
    OperationResult<TaskItem> SetPinned(string taskId, bool isPinned, long nowMs);
    OperationResult<TaskItem> ArchiveTask(string taskId, long nowMs);
    OperationResult<TaskItem> RestoreTask(string taskId, long nowMs);
    OperationResult<TaskItem> ReopenTask(string taskId, long nowMs);

    OperationResult<SessionRecord> StartTask(string taskId, string? expectedRunningSessionId, long nowMs);
    OperationResult<(TaskItem Task, SessionRecord Session)> QuickStart(string? expectedRunningSessionId, long nowMs);
    OperationResult<StopSessionOutcome> StopRunning(string? expectedRunningSessionId, long nowMs);
    OperationResult<CompleteTaskOutcome> CompleteTask(string taskId, string? expectedRunningSessionId, long nowMs);
    OperationResult<SwitchTaskOutcome> SwitchTask(string targetTaskId, string? expectedRunningSessionId, long nowMs);
    OperationResult<StopSessionOutcome> CloseRunningSessionAt(string sessionId, long endMs, long nowMs);

    OperationResult<SessionRecord> EditClosedSession(
        string sessionId,
        long expectedStartMs,
        long expectedEndMs,
        long newStartMs,
        long newEndMs,
        long nowMs);

    OperationResult DeleteClosedSession(string sessionId, long nowMs);

    OperationResult ReplaceAllFromBackup(
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        AppSettings settings);
}
