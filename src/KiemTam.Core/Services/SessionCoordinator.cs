using KiemTam.Core.Clock;
using KiemTam.Core.Data;
using KiemTam.Core.Models;
using KiemTam.Core.Time;

namespace KiemTam.Core.Services;

public sealed class SessionCoordinator : ISessionCoordinator
{
    private readonly IKiemTamRepository _repository;
    private readonly IClock _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile SessionServiceSnapshot _snapshot;

    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    public SessionCoordinator(IKiemTamRepository repository, IClock clock)
    {
        _repository = repository;
        _clock = clock;
        _snapshot = new SessionServiceSnapshot([], [], null, null, AppSettings.Default, clock.UtcNowMs);
    }

    public SessionServiceSnapshot CurrentSnapshot => _snapshot;
    public long CurrentNowMs => _clock.UtcNowMs;
    public bool IsClockReverted => _snapshot.IsClockReverted(_clock.UtcNowMs);

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _repository.Initialize();
            RefreshSnapshotLocked("initialize");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<SessionServiceSnapshot> ReloadFromStorageAsync(string reason = "reload", CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return RefreshSnapshotLocked(reason);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<TaskItem>> CreateTaskAsync(string title, bool pinImmediately, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.CreateTask(title, pinImmediately, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("create_task");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<TaskItem>> UpdateTaskAsync(string taskId, string title, string nextStep, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.UpdateTask(taskId, title, nextStep, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("update_task");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<TaskItem>> SetPinnedAsync(string taskId, bool isPinned, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.SetPinned(taskId, isPinned, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("set_pinned");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<TaskItem>> ArchiveTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.ArchiveTask(taskId, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("archive_task");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<TaskItem>> RestoreTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.RestoreTask(taskId, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("restore_task");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<TaskItem>> ReopenTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.ReopenTask(taskId, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("reopen_task");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<SessionRecord>> StartTaskAsync(
        string taskId,
        string? expectedRunningSessionId,
        long? capturedAtMs = null,
        CancellationToken cancellationToken = default)
    {
        var stampMs = capturedAtMs ?? _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.StartTask(taskId, expectedRunningSessionId, stampMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("start_task");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<(TaskItem Task, SessionRecord Session)>> QuickStartAsync(
        string? expectedRunningSessionId,
        long? capturedAtMs = null,
        CancellationToken cancellationToken = default)
    {
        var stampMs = capturedAtMs ?? _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.QuickStart(expectedRunningSessionId, stampMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("quick_start");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<StopSessionOutcome>> StopAsync(
        string? expectedRunningSessionId,
        long? capturedAtMs = null,
        CancellationToken cancellationToken = default)
    {
        var stampMs = capturedAtMs ?? _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.StopRunning(expectedRunningSessionId, stampMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("stop_session");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<CompleteTaskOutcome>> CompleteTaskAsync(
        string taskId,
        string? expectedRunningSessionId,
        long? capturedAtMs = null,
        CancellationToken cancellationToken = default)
    {
        var stampMs = capturedAtMs ?? _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.CompleteTask(taskId, expectedRunningSessionId, stampMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("complete_task");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<SwitchTaskOutcome>> SwitchTaskAsync(
        string targetTaskId,
        string? expectedRunningSessionId,
        long? capturedAtMs = null,
        CancellationToken cancellationToken = default)
    {
        var stampMs = capturedAtMs ?? _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.SwitchTask(targetTaskId, expectedRunningSessionId, stampMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("switch_task");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<StopSessionOutcome>> CloseRunningSessionAtAsync(
        string sessionId,
        long endMs,
        CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.CloseRunningSessionAt(sessionId, endMs, nowMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("close_running_at");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult<SessionRecord>> EditClosedSessionAsync(
        string sessionId,
        long expectedStartMs,
        long expectedEndMs,
        long newStartMs,
        long newEndMs,
        CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.EditClosedSession(sessionId, expectedStartMs, expectedEndMs, newStartMs, newEndMs, nowMs);
            if (result.IsSuccess)
            {
                RefreshSnapshotLocked("edit_session");
                return result;
            }

            if (result.ErrorCode == ErrorCodes.StaleCommand)
            {
                RefreshSnapshotLocked("stale_command");
                return result with { WasIgnoredStaleCommand = true };
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult> DeleteClosedSessionAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var nowMs = _clock.UtcNowMs;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.DeleteClosedSession(sessionId, nowMs);
            if (result.IsSuccess)
                RefreshSnapshotLocked("delete_session");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult> SetReduceMotionAsync(bool reduceMotion, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var settings = new AppSettings(VietnamTime.TimeZoneId, reduceMotion);
            _repository.SaveSettings(settings);
            RefreshSnapshotLocked("update_settings");
            return OperationResult.Ok(_clock.UtcNowMs);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ErrorCodes.StorageError, $"Không thể lưu cài đặt: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult> RestoreFromBackupAsync(
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = _repository.ReplaceAllFromBackup(tasks, sessions, settings);
            if (result.IsSuccess)
                RefreshSnapshotLocked("restore_backup");
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public IReadOnlyList<TaskItem> SearchTasks(TaskFilterMode filter, string? query)
    {
        var snap = _snapshot;
        return snap.Tasks
            .Where(t => filter switch
            {
                TaskFilterMode.Open => t.IsOpen,
                TaskFilterMode.Completed => t.IsCompleted && !t.IsArchived,
                TaskFilterMode.Archived => t.IsArchived,
                _ => t.IsOpen
            })
            .Where(t => VietnameseTextNormalizer.Contains(t.Title, query))
            .OrderByDescending(t => t.UpdatedAt)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToArray();
    }

    public TaskItem? GetPrimaryTodayTask(SessionServiceSnapshot? snapshot = null)
    {
        var snap = snapshot ?? _snapshot;

        // 1. Running session task
        if (snap.RunningTask != null)
            return snap.RunningTask;

        var openTasks = snap.Tasks.Where(t => t.IsOpen).ToDictionary(t => t.Id, StringComparer.Ordinal);
        if (openTasks.Count == 0)
            return null;

        // 2. Open, unarchived task with most recently ended session
        SessionRecord? mostRecentEnded = null;
        for (int i = 0; i < snap.Sessions.Count; i++)
        {
            var s = snap.Sessions[i];
            if (!s.EndMs.HasValue || !openTasks.ContainsKey(s.TaskId))
                continue;

            if (mostRecentEnded == null || s.EndMs.Value > mostRecentEnded.EndMs!.Value ||
                (s.EndMs.Value == mostRecentEnded.EndMs!.Value && string.CompareOrdinal(s.Id, mostRecentEnded.Id) < 0))
            {
                mostRecentEnded = s;
            }
        }

        if (mostRecentEnded != null)
            return openTasks[mostRecentEnded.TaskId];

        // 3. Most recently pinned open task
        return openTasks.Values
            .Where(t => t.PinnedAt.HasValue)
            .OrderByDescending(t => t.PinnedAt!.Value)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    public IReadOnlyList<TaskItem> GetRemainingPinnedTodayTasks(SessionServiceSnapshot? snapshot = null)
    {
        var snap = snapshot ?? _snapshot;
        var primary = GetPrimaryTodayTask(snap);

        return snap.Tasks
            .Where(t => t.IsPinned && (primary == null || t.Id != primary.Id))
            .OrderByDescending(t => t.PinnedAt!.Value)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private SessionServiceSnapshot RefreshSnapshotLocked(string reason)
    {
        var snap = _repository.LoadSnapshot(_clock.UtcNowMs);
        _snapshot = snap;
        StateChanged?.Invoke(this, new SessionStateChangedEventArgs(snap, reason));
        return snap;
    }
}
