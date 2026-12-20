using System.Globalization;
using KiemTam.Core.Clock;
using KiemTam.Core.Models;
using KiemTam.Core.Time;
using Microsoft.Data.Sqlite;

namespace KiemTam.Core.Data;

public static class ErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string NotFound = "NOT_FOUND";
    public const string StaleCommand = "STALE_COMMAND";
    public const string RunningSessionExists = "RUNNING_SESSION_EXISTS";
    public const string TaskRunning = "TASK_RUNNING";
    public const string TaskArchived = "TASK_ARCHIVED";
    public const string TaskCompleted = "TASK_COMPLETED";
    public const string TaskNotCompleted = "TASK_NOT_COMPLETED";
    public const string ClockReverted = "CLOCK_REVERTED";
    public const string FutureTimestamp = "FUTURE_TIMESTAMP";
    public const string InvalidRange = "INVALID_RANGE";
    public const string SessionOverlap = "SESSION_OVERLAP";
    public const string SessionStillRunning = "SESSION_STILL_RUNNING";
    public const string StorageError = "STORAGE_ERROR";
    public const string InvalidBackup = "INVALID_BACKUP";
}

public sealed class SqliteKiemTamRepository : IKiemTamRepository
{
    public const int MaxTitleLength = 120;
    public const int MaxNextStepLength = 500;
    public const string DefaultQuickStartTitle = "Việc chưa đặt tên";

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly DatabaseMigrator _migrator;
    private readonly IWriteFaultInjector? _faultInjector;

    public SqliteKiemTamRepository(
        KiemTamPaths paths,
        IClock clock,
        IWriteFaultInjector? faultInjector = null,
        IReadOnlyList<IMigrationStep>? migrationSteps = null)
    {
        _connectionFactory = new SqliteConnectionFactory(paths.DatabasePath);
        _migrator = new DatabaseMigrator(paths, _connectionFactory, clock, migrationSteps);
        _faultInjector = faultInjector;
    }

    public SqliteConnectionFactory ConnectionFactory => _connectionFactory;
    public DatabaseMigrator Migrator => _migrator;

    public void Initialize()
    {
        _migrator.EnsureMigrated();
    }

    public SessionServiceSnapshot LoadSnapshot(long nowMs)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = BeginReadTransaction(conn);

        var tasks = ReadAllTasks(conn, tx);
        var sessions = ReadAllSessions(conn, tx);
        var settings = ReadSettings(conn, tx);

        SessionRecord? runningSession = null;
        TaskItem? runningTask = null;
        for (int i = 0; i < sessions.Count; i++)
        {
            if (sessions[i].IsRunning)
            {
                runningSession = sessions[i];
                break;
            }
        }

        if (runningSession != null)
        {
            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].Id == runningSession.TaskId)
                {
                    runningTask = tasks[i];
                    break;
                }
            }
        }

        tx.Commit();
        return new SessionServiceSnapshot(tasks, sessions, runningSession, runningTask, settings, nowMs);
    }

    public AppSettings GetSettings()
    {
        using var conn = _connectionFactory.OpenConnection();
        return ReadSettings(conn, null);
    }

    public void SaveSettings(AppSettings settings)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = BeginImmediateTransaction(conn);
        WriteSettings(conn, tx, new AppSettings(VietnamTime.TimeZoneId, settings.ReduceMotion));
        _faultInjector?.BeforeCommit("SaveSettings");
        tx.Commit();
    }

    public string? GetUiState(string key)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM ui_state WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetUiState(string key, string value)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = BeginImmediateTransaction(conn);
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO ui_state (key, value) VALUES ($key, $value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        cmd.ExecuteNonQuery();
        _faultInjector?.BeforeCommit("SetUiState");
        tx.Commit();
    }

    public WindowPlacement LoadWindowPlacement()
    {
        using var conn = _connectionFactory.OpenConnection();
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT key, value FROM ui_state WHERE key LIKE 'window.%' OR key = 'tray.hintSeen';";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                map[reader.GetString(0)] = reader.GetString(1);
        }

        double ParseDouble(string key, double fallback)
            => map.TryGetValue(key, out var raw) && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
                ? val
                : fallback;

        bool ParseBool(string key, bool fallback)
            => map.TryGetValue(key, out var raw) && bool.TryParse(raw, out var val) ? val : fallback;

        var width = ParseDouble("window.width", 1280);
        var height = ParseDouble("window.height", 800);
        if (width < 480) width = 1280;
        if (height < 360) height = 800;

        return new WindowPlacement(
            Left: ParseDouble("window.left", double.NaN),
            Top: ParseDouble("window.top", double.NaN),
            Width: width,
            Height: height,
            IsMaximized: ParseBool("window.isMaximized", false),
            HasSeenTrayCloseHint: ParseBool("tray.hintSeen", false));
    }

    public void SaveWindowPlacement(WindowPlacement placement)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = BeginImmediateTransaction(conn);

        void Upsert(string key, string value)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO ui_state (key, value) VALUES ($key, $value)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                """;
            cmd.Parameters.AddWithValue("$key", key);
            cmd.Parameters.AddWithValue("$value", value);
            cmd.ExecuteNonQuery();
        }

        if (!double.IsNaN(placement.Left))
            Upsert("window.left", placement.Left.ToString("R", CultureInfo.InvariantCulture));
        if (!double.IsNaN(placement.Top))
            Upsert("window.top", placement.Top.ToString("R", CultureInfo.InvariantCulture));
        Upsert("window.width", placement.Width.ToString("R", CultureInfo.InvariantCulture));
        Upsert("window.height", placement.Height.ToString("R", CultureInfo.InvariantCulture));
        Upsert("window.isMaximized", placement.IsMaximized.ToString());
        Upsert("tray.hintSeen", placement.HasSeenTrayCloseHint.ToString());

        tx.Commit();
    }

    public OperationResult<TaskItem> CreateTask(string title, bool pinImmediately, long nowMs)
    {
        var validated = ValidateTitle(title);
        if (!validated.IsSuccess)
            return OperationResult<TaskItem>.Fail(validated.ErrorCode!, validated.ErrorMessage!);

        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var task = new TaskItem(
                Id: NewId("t"),
                Title: validated.Value!,
                NextStep: string.Empty,
                CreatedAt: nowMs,
                UpdatedAt: nowMs,
                PinnedAt: pinImmediately ? nowMs : null,
                CompletedAt: null,
                ArchivedAt: null);

            InsertTask(conn, tx, task);
            _faultInjector?.BeforeCommit("CreateTask");
            tx.Commit();
            return OperationResult<TaskItem>.Ok(task, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<TaskItem>.Fail(ErrorCodes.StorageError, FormatStorageError("thêm việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<TaskItem> UpdateTask(string taskId, string title, string nextStep, long nowMs)
    {
        var validatedTitle = ValidateTitle(title);
        if (!validatedTitle.IsSuccess)
            return OperationResult<TaskItem>.Fail(validatedTitle.ErrorCode!, validatedTitle.ErrorMessage!);

        var normalizedNote = (nextStep ?? string.Empty).Replace("\r\n", "\n").Trim();
        if (normalizedNote.Length > MaxNextStepLength)
        {
            return OperationResult<TaskItem>.Fail(
                ErrorCodes.ValidationError,
                $"Ghi chú “Lần tới làm gì?” tối đa {MaxNextStepLength} ký tự (hiện có {normalizedNote.Length} ký tự).");
        }

        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var existing = ReadTaskById(conn, tx, taskId);
            if (existing == null)
                return OperationResult<TaskItem>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.");

            var updated = existing with
            {
                Title = validatedTitle.Value!,
                NextStep = normalizedNote,
                UpdatedAt = Math.Max(existing.UpdatedAt, nowMs)
            };

            UpdateTaskRow(conn, tx, updated);
            _faultInjector?.BeforeCommit("UpdateTask");
            tx.Commit();
            return OperationResult<TaskItem>.Ok(updated, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<TaskItem>.Fail(ErrorCodes.StorageError, FormatStorageError("cập nhật việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<TaskItem> SetPinned(string taskId, bool isPinned, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var existing = ReadTaskById(conn, tx, taskId);
            if (existing == null)
                return OperationResult<TaskItem>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.");

            if (isPinned && !existing.IsOpen)
            {
                return OperationResult<TaskItem>.Fail(
                    existing.IsArchived ? ErrorCodes.TaskArchived : ErrorCodes.TaskCompleted,
                    "Chỉ có thể ghim việc đang mở và chưa lưu trữ.");
            }

            var updated = existing with
            {
                PinnedAt = isPinned ? nowMs : null,
                UpdatedAt = Math.Max(existing.UpdatedAt, nowMs)
            };

            UpdateTaskRow(conn, tx, updated);
            _faultInjector?.BeforeCommit("SetPinned");
            tx.Commit();
            return OperationResult<TaskItem>.Ok(updated, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<TaskItem>.Fail(ErrorCodes.StorageError, FormatStorageError("cập nhật ghim", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<TaskItem> ArchiveTask(string taskId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var existing = ReadTaskById(conn, tx, taskId);
            if (existing == null)
                return OperationResult<TaskItem>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.");

            var running = ReadRunningSession(conn, tx);
            if (running != null && running.TaskId == taskId)
            {
                return OperationResult<TaskItem>.Fail(
                    ErrorCodes.TaskRunning,
                    "Việc này đang chạy đồng hồ. Hãy bấm Dừng trước khi lưu trữ.");
            }

            if (existing.IsArchived)
                return OperationResult<TaskItem>.Ok(existing, nowMs);

            var updated = existing with
            {
                PinnedAt = null,
                ArchivedAt = nowMs,
                UpdatedAt = Math.Max(existing.UpdatedAt, nowMs)
            };

            UpdateTaskRow(conn, tx, updated);
            _faultInjector?.BeforeCommit("ArchiveTask");
            tx.Commit();
            return OperationResult<TaskItem>.Ok(updated, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<TaskItem>.Fail(ErrorCodes.StorageError, FormatStorageError("lưu trữ việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<TaskItem> RestoreTask(string taskId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var existing = ReadTaskById(conn, tx, taskId);
            if (existing == null)
                return OperationResult<TaskItem>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.");

            if (!existing.IsArchived)
                return OperationResult<TaskItem>.Ok(existing, nowMs);

            var updated = existing with
            {
                ArchivedAt = null,
                UpdatedAt = Math.Max(existing.UpdatedAt, nowMs)
            };

            UpdateTaskRow(conn, tx, updated);
            _faultInjector?.BeforeCommit("RestoreTask");
            tx.Commit();
            return OperationResult<TaskItem>.Ok(updated, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<TaskItem>.Fail(ErrorCodes.StorageError, FormatStorageError("khôi phục việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<TaskItem> ReopenTask(string taskId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var existing = ReadTaskById(conn, tx, taskId);
            if (existing == null)
                return OperationResult<TaskItem>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.");

            if (existing.IsArchived)
            {
                return OperationResult<TaskItem>.Fail(
                    ErrorCodes.TaskArchived,
                    "Hãy khôi phục việc từ Lưu trữ trước khi mở lại.");
            }

            if (!existing.IsCompleted)
                return OperationResult<TaskItem>.Ok(existing, nowMs);

            var updated = existing with
            {
                CompletedAt = null,
                PinnedAt = null,
                UpdatedAt = Math.Max(existing.UpdatedAt, nowMs)
            };

            UpdateTaskRow(conn, tx, updated);
            _faultInjector?.BeforeCommit("ReopenTask");
            tx.Commit();
            return OperationResult<TaskItem>.Ok(updated, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<TaskItem>.Fail(ErrorCodes.StorageError, FormatStorageError("mở lại việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<SessionRecord> StartTask(string taskId, string? expectedRunningSessionId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var task = ReadTaskById(conn, tx, taskId);
            if (task == null)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.", capturedTimestampMs: nowMs);

            if (task.IsArchived)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.TaskArchived, "Không thể bắt đầu việc đang lưu trữ.", capturedTimestampMs: nowMs);

            if (task.IsCompleted)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.TaskCompleted, "Hãy mở lại việc trước khi bấm giờ.", capturedTimestampMs: nowMs);

            var running = ReadRunningSession(conn, tx);
            if (running != null && running.TaskId == taskId)
            {
                // FR-07: repeated press on the same running task keeps its original startMs.
                tx.Commit();
                return OperationResult<SessionRecord>.Ok(running, nowMs);
            }

            if (running?.Id != expectedRunningSessionId)
            {
                return OperationResult<SessionRecord>.Fail(
                    ErrorCodes.StaleCommand,
                    "Trạng thái đồng hồ đã thay đổi. Đã cập nhật lại màn hình.",
                    capturedTimestampMs: nowMs);
            }

            if (running != null)
            {
                return OperationResult<SessionRecord>.Fail(
                    ErrorCodes.RunningSessionExists,
                    "Đang có một phiên khác chạy. Hãy dùng Chuyển sang hoặc Dừng trước.",
                    capturedTimestampMs: nowMs);
            }

            var conflict = FindOverlapConflict(conn, tx, nowMs, null, excludeSessionId: null);
            if (conflict != null)
            {
                return OperationResult<SessionRecord>.Fail(
                    ErrorCodes.SessionOverlap,
                    FormatOverlapError(conflict),
                    conflict,
                    nowMs);
            }

            var session = new SessionRecord(NewId("s"), taskId, nowMs, null);
            InsertSession(conn, tx, session);
            TouchTaskUpdatedAt(conn, tx, taskId, nowMs);

            _faultInjector?.BeforeCommit("StartTask");
            tx.Commit();
            return OperationResult<SessionRecord>.Ok(session, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<SessionRecord>.Fail(ErrorCodes.StorageError, FormatStorageError("bắt đầu phiên", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<(TaskItem Task, SessionRecord Session)> QuickStart(string? expectedRunningSessionId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var running = ReadRunningSession(conn, tx);
            if (running?.Id != expectedRunningSessionId)
            {
                return OperationResult<(TaskItem, SessionRecord)>.Fail(
                    ErrorCodes.StaleCommand,
                    "Trạng thái đồng hồ đã thay đổi. Đã cập nhật lại màn hình.",
                    capturedTimestampMs: nowMs);
            }

            if (running != null)
            {
                return OperationResult<(TaskItem, SessionRecord)>.Fail(
                    ErrorCodes.RunningSessionExists,
                    "Đồng hồ đang chạy. Hãy Dừng trước khi bấm giờ nhanh.",
                    capturedTimestampMs: nowMs);
            }

            var conflict = FindOverlapConflict(conn, tx, nowMs, null, excludeSessionId: null);
            if (conflict != null)
            {
                return OperationResult<(TaskItem, SessionRecord)>.Fail(
                    ErrorCodes.SessionOverlap,
                    FormatOverlapError(conflict),
                    conflict,
                    nowMs);
            }

            var task = new TaskItem(
                Id: NewId("t"),
                Title: DefaultQuickStartTitle,
                NextStep: string.Empty,
                CreatedAt: nowMs,
                UpdatedAt: nowMs,
                PinnedAt: nowMs,
                CompletedAt: null,
                ArchivedAt: null);

            var session = new SessionRecord(NewId("s"), task.Id, nowMs, null);

            InsertTask(conn, tx, task);
            InsertSession(conn, tx, session);

            _faultInjector?.BeforeCommit("QuickStart");
            tx.Commit();
            return OperationResult<(TaskItem, SessionRecord)>.Ok((task, session), nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<(TaskItem, SessionRecord)>.Fail(ErrorCodes.StorageError, FormatStorageError("bấm giờ nhanh", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<StopSessionOutcome> StopRunning(string? expectedRunningSessionId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var running = ReadRunningSession(conn, tx);
            if (running?.Id != expectedRunningSessionId)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.StaleCommand,
                    "Phiên đang chạy đã thay đổi. Đã cập nhật lại màn hình.",
                    capturedTimestampMs: nowMs);
            }

            if (running == null)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.StaleCommand,
                    "Hiện không có phiên nào đang chạy.",
                    capturedTimestampMs: nowMs);
            }

            if (nowMs < running.StartMs)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.ClockReverted,
                    $"Giờ hệ thống đang sớm hơn lúc bắt đầu ({VietnamTime.FormatDateTimeSeconds(running.StartMs)}). Hãy kiểm tra giờ hệ thống rồi thử lại hoặc dùng Sửa giờ dừng.",
                    capturedTimestampMs: nowMs);
            }

            var task = ReadTaskById(conn, tx, running.TaskId)
                ?? throw new InvalidOperationException("Không tìm thấy việc của phiên đang chạy.");

            SessionRecord? stoppedSession;
            long durationMs;
            bool droppedEmpty = false;

            if (nowMs == running.StartMs)
            {
                // SRS §05: stop at exact startMs drops the empty session while honoring intent.
                DeleteSessionRow(conn, tx, running.Id);
                stoppedSession = null;
                durationMs = 0;
                droppedEmpty = true;
            }
            else
            {
                var conflict = FindOverlapConflict(conn, tx, running.StartMs, nowMs, excludeSessionId: running.Id);
                if (conflict != null)
                {
                    return OperationResult<StopSessionOutcome>.Fail(
                        ErrorCodes.SessionOverlap,
                        FormatOverlapError(conflict),
                        conflict,
                        nowMs);
                }

                stoppedSession = running with { EndMs = nowMs };
                UpdateSessionRow(conn, tx, stoppedSession);
                durationMs = nowMs - running.StartMs;
            }

            TouchTaskUpdatedAt(conn, tx, task.Id, nowMs);
            var taskTotalMs = SumTaskDurationMs(conn, tx, task.Id, nowMs);

            _faultInjector?.BeforeCommit("StopRunning");
            tx.Commit();

            return OperationResult<StopSessionOutcome>.Ok(
                new StopSessionOutcome(stoppedSession, task, durationMs, taskTotalMs, droppedEmpty),
                nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<StopSessionOutcome>.Fail(ErrorCodes.StorageError, FormatStorageError("dừng phiên", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<CompleteTaskOutcome> CompleteTask(string taskId, string? expectedRunningSessionId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var task = ReadTaskById(conn, tx, taskId);
            if (task == null)
                return OperationResult<CompleteTaskOutcome>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc này.", capturedTimestampMs: nowMs);

            if (task.IsArchived)
                return OperationResult<CompleteTaskOutcome>.Fail(ErrorCodes.TaskArchived, "Hãy khôi phục việc trước khi đánh dấu hoàn thành.", capturedTimestampMs: nowMs);

            var running = ReadRunningSession(conn, tx);

            // Repeated click on an already completed task must not fail or create fake sessions.
            if (task.IsCompleted)
            {
                var existingTotal = SumTaskDurationMs(conn, tx, task.Id, nowMs);
                var allPinnedDoneExisting = CountPinnedOpenTasks(conn, tx) == 0;
                tx.Commit();
                return OperationResult<CompleteTaskOutcome>.Ok(
                    new CompleteTaskOutcome(task, null, 0, existingTotal, allPinnedDoneExisting, true, running != null),
                    nowMs);
            }

            if (running != null && running.TaskId == taskId)
            {
                if (running.Id != expectedRunningSessionId)
                {
                    return OperationResult<CompleteTaskOutcome>.Fail(
                        ErrorCodes.StaleCommand,
                        "Phiên đang chạy đã thay đổi. Đã cập nhật lại màn hình.",
                        capturedTimestampMs: nowMs);
                }

                if (nowMs < running.StartMs)
                {
                    return OperationResult<CompleteTaskOutcome>.Fail(
                        ErrorCodes.ClockReverted,
                        $"Giờ hệ thống đang sớm hơn lúc bắt đầu ({VietnamTime.FormatDateTimeSeconds(running.StartMs)}). Hãy kiểm tra giờ hệ thống rồi thử lại.",
                        capturedTimestampMs: nowMs);
                }
            }

            SessionRecord? stoppedSession = null;
            long sessionDurationMs = 0;
            bool otherRunning = running != null && running.TaskId != taskId;

            if (running != null && running.TaskId == taskId)
            {
                if (nowMs == running.StartMs)
                {
                    DeleteSessionRow(conn, tx, running.Id);
                }
                else
                {
                    var conflict = FindOverlapConflict(conn, tx, running.StartMs, nowMs, excludeSessionId: running.Id);
                    if (conflict != null)
                    {
                        return OperationResult<CompleteTaskOutcome>.Fail(
                            ErrorCodes.SessionOverlap,
                            FormatOverlapError(conflict),
                            conflict,
                            nowMs);
                    }

                    stoppedSession = running with { EndMs = nowMs };
                    UpdateSessionRow(conn, tx, stoppedSession);
                    sessionDurationMs = nowMs - running.StartMs;
                }
            }

            var updatedTask = task with
            {
                CompletedAt = nowMs,
                PinnedAt = null,
                UpdatedAt = Math.Max(task.UpdatedAt, nowMs)
            };

            UpdateTaskRow(conn, tx, updatedTask);
            var taskTotalMs = SumTaskDurationMs(conn, tx, task.Id, nowMs);
            var allPinnedDone = CountPinnedOpenTasks(conn, tx) == 0;

            _faultInjector?.BeforeCommit("CompleteTask");
            tx.Commit();

            return OperationResult<CompleteTaskOutcome>.Ok(
                new CompleteTaskOutcome(updatedTask, stoppedSession, sessionDurationMs, taskTotalMs, allPinnedDone, false, otherRunning),
                nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<CompleteTaskOutcome>.Fail(ErrorCodes.StorageError, FormatStorageError("hoàn thành việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<SwitchTaskOutcome> SwitchTask(string targetTaskId, string? expectedRunningSessionId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var running = ReadRunningSession(conn, tx);
            if (running?.Id != expectedRunningSessionId)
            {
                return OperationResult<SwitchTaskOutcome>.Fail(
                    ErrorCodes.StaleCommand,
                    "Phiên đang chạy đã thay đổi. Đã cập nhật lại màn hình.",
                    capturedTimestampMs: nowMs);
            }

            if (running == null)
            {
                return OperationResult<SwitchTaskOutcome>.Fail(
                    ErrorCodes.StaleCommand,
                    "Không có phiên nào đang chạy để chuyển. Hãy bấm Bắt đầu.",
                    capturedTimestampMs: nowMs);
            }

            if (running.TaskId == targetTaskId)
            {
                return OperationResult<SwitchTaskOutcome>.Fail(
                    ErrorCodes.ValidationError,
                    "Việc này đang chạy rồi.",
                    capturedTimestampMs: nowMs);
            }

            var previousTask = ReadTaskById(conn, tx, running.TaskId)
                ?? throw new InvalidOperationException("Không tìm thấy việc đang chạy.");

            var targetTask = ReadTaskById(conn, tx, targetTaskId);
            if (targetTask == null)
                return OperationResult<SwitchTaskOutcome>.Fail(ErrorCodes.NotFound, "Không tìm thấy việc cần chuyển sang.", capturedTimestampMs: nowMs);

            if (!targetTask.IsOpen)
                return OperationResult<SwitchTaskOutcome>.Fail(ErrorCodes.ValidationError, "Chỉ có thể chuyển sang việc đang mở và chưa lưu trữ.", capturedTimestampMs: nowMs);

            if (nowMs < running.StartMs)
            {
                return OperationResult<SwitchTaskOutcome>.Fail(
                    ErrorCodes.ClockReverted,
                    $"Giờ hệ thống đang sớm hơn lúc bắt đầu ({VietnamTime.FormatDateTimeSeconds(running.StartMs)}). Hãy kiểm tra giờ hệ thống rồi thử lại.",
                    capturedTimestampMs: nowMs);
            }

            SessionRecord? stoppedSession = null;
            if (nowMs == running.StartMs)
            {
                DeleteSessionRow(conn, tx, running.Id);
            }
            else
            {
                var closeConflict = FindOverlapConflict(conn, tx, running.StartMs, nowMs, excludeSessionId: running.Id);
                if (closeConflict != null)
                {
                    return OperationResult<SwitchTaskOutcome>.Fail(
                        ErrorCodes.SessionOverlap,
                        FormatOverlapError(closeConflict),
                        closeConflict,
                        nowMs);
                }

                stoppedSession = running with { EndMs = nowMs };
                UpdateSessionRow(conn, tx, stoppedSession);
            }

            TouchTaskUpdatedAt(conn, tx, previousTask.Id, nowMs);

            var openConflict = FindOverlapConflict(conn, tx, nowMs, null, excludeSessionId: running.Id);
            if (openConflict != null)
            {
                return OperationResult<SwitchTaskOutcome>.Fail(
                    ErrorCodes.SessionOverlap,
                    FormatOverlapError(openConflict),
                    openConflict,
                    nowMs);
            }

            var newSession = new SessionRecord(NewId("s"), targetTask.Id, nowMs, null);
            InsertSession(conn, tx, newSession);
            TouchTaskUpdatedAt(conn, tx, targetTask.Id, nowMs);

            // FR-11: fault here rolls back both closing A and opening B so A keeps running.
            _faultInjector?.BeforeCommit("SwitchTask");
            tx.Commit();

            return OperationResult<SwitchTaskOutcome>.Ok(
                new SwitchTaskOutcome(previousTask, stoppedSession, targetTask, newSession, nowMs),
                nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<SwitchTaskOutcome>.Fail(ErrorCodes.StorageError, FormatStorageError("chuyển việc", ex), capturedTimestampMs: nowMs);
        }
    }

    public OperationResult<StopSessionOutcome> CloseRunningSessionAt(string sessionId, long endMs, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var running = ReadRunningSession(conn, tx);
            if (running == null || running.Id != sessionId)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.StaleCommand,
                    "Phiên đang chạy đã thay đổi hoặc đã được dừng trước đó.");
            }

            if (endMs > nowMs)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.FutureTimestamp,
                    "Giờ kết thúc không được ở tương lai.");
            }

            if (endMs <= running.StartMs)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.InvalidRange,
                    "Giờ kết thúc phải lớn hơn giờ bắt đầu.");
            }

            var conflict = FindOverlapConflict(conn, tx, running.StartMs, endMs, excludeSessionId: running.Id);
            if (conflict != null)
            {
                return OperationResult<StopSessionOutcome>.Fail(
                    ErrorCodes.SessionOverlap,
                    FormatOverlapError(conflict),
                    conflict);
            }

            var stopped = running with { EndMs = endMs };
            UpdateSessionRow(conn, tx, stopped);

            var task = ReadTaskById(conn, tx, running.TaskId)
                ?? throw new InvalidOperationException("Không tìm thấy việc của phiên.");
            TouchTaskUpdatedAt(conn, tx, task.Id, nowMs);
            var totalMs = SumTaskDurationMs(conn, tx, task.Id, nowMs);

            _faultInjector?.BeforeCommit("CloseRunningSessionAt");
            tx.Commit();

            return OperationResult<StopSessionOutcome>.Ok(
                new StopSessionOutcome(stopped, task, endMs - running.StartMs, totalMs, false),
                nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<StopSessionOutcome>.Fail(ErrorCodes.StorageError, FormatStorageError("chốt giờ dừng", ex));
        }
    }

    public OperationResult<SessionRecord> EditClosedSession(
        string sessionId,
        long expectedStartMs,
        long expectedEndMs,
        long newStartMs,
        long newEndMs,
        long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var session = ReadSessionById(conn, tx, sessionId);
            if (session == null)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.NotFound, "Không tìm thấy phiên này.");

            if (session.IsRunning)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.SessionStillRunning, "Phiên đang chạy. Hãy dùng thao tác chốt giờ dừng.");

            if (session.StartMs != expectedStartMs || session.EndMs != expectedEndMs)
            {
                return OperationResult<SessionRecord>.Fail(
                    ErrorCodes.StaleCommand,
                    "Phiên này vừa bị thay đổi trước đó. Hãy mở lại để xem số liệu mới nhất.");
            }

            if (newEndMs > nowMs)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.FutureTimestamp, "Giờ kết thúc không được ở tương lai.");

            if (newStartMs >= newEndMs)
                return OperationResult<SessionRecord>.Fail(ErrorCodes.InvalidRange, "Giờ bắt đầu phải nhỏ hơn giờ kết thúc.");

            var conflict = FindOverlapConflict(conn, tx, newStartMs, newEndMs, excludeSessionId: session.Id);
            if (conflict != null)
            {
                return OperationResult<SessionRecord>.Fail(
                    ErrorCodes.SessionOverlap,
                    FormatOverlapError(conflict),
                    conflict);
            }

            var updated = session with { StartMs = newStartMs, EndMs = newEndMs };
            UpdateSessionRow(conn, tx, updated);
            TouchTaskUpdatedAt(conn, tx, session.TaskId, nowMs);

            _faultInjector?.BeforeCommit("EditClosedSession");
            tx.Commit();
            return OperationResult<SessionRecord>.Ok(updated, nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult<SessionRecord>.Fail(ErrorCodes.StorageError, FormatStorageError("sửa phiên", ex));
        }
    }

    public OperationResult DeleteClosedSession(string sessionId, long nowMs)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var session = ReadSessionById(conn, tx, sessionId);
            if (session == null)
                return OperationResult.Fail(ErrorCodes.NotFound, "Không tìm thấy phiên này.");

            if (session.IsRunning)
                return OperationResult.Fail(ErrorCodes.SessionStillRunning, "Không thể xóa phiên đang chạy. Hãy Dừng trước.");

            DeleteSessionRow(conn, tx, session.Id);
            TouchTaskUpdatedAt(conn, tx, session.TaskId, nowMs);

            _faultInjector?.BeforeCommit("DeleteClosedSession");
            tx.Commit();
            return OperationResult.Ok(nowMs);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ErrorCodes.StorageError, FormatStorageError("xóa phiên", ex));
        }
    }

    public OperationResult ReplaceAllFromBackup(
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<SessionRecord> sessions,
        AppSettings settings)
    {
        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = BeginImmediateTransaction(conn);

            var running = ReadRunningSession(conn, tx);
            if (running != null)
            {
                return OperationResult.Fail(
                    ErrorCodes.RunningSessionExists,
                    "Vui lòng bấm Dừng phiên đang chạy trước khi khôi phục dữ liệu.");
            }

            using (var deleteCmd = conn.CreateCommand())
            {
                deleteCmd.Transaction = tx;
                deleteCmd.CommandText = "DELETE FROM sessions; DELETE FROM tasks;";
                deleteCmd.ExecuteNonQuery();
            }

            foreach (var task in tasks)
                InsertTask(conn, tx, task);

            foreach (var session in sessions)
                InsertSession(conn, tx, session);

            WriteSettings(conn, tx, new AppSettings(VietnamTime.TimeZoneId, settings.ReduceMotion));

            _faultInjector?.BeforeCommit("ReplaceAllFromBackup");
            tx.Commit();
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ErrorCodes.StorageError, FormatStorageError("khôi phục bản sao", ex));
        }
    }

    public static OperationResult<string> ValidateTitle(string? rawTitle)
    {
        var trimmed = (rawTitle ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return OperationResult<string>.Fail(
                ErrorCodes.ValidationError,
                "Vui lòng nhập tên việc (không được chỉ gồm dấu cách).");
        }

        if (trimmed.Length > MaxTitleLength)
        {
            return OperationResult<string>.Fail(
                ErrorCodes.ValidationError,
                $"Tên việc tối đa {MaxTitleLength} ký tự (hiện có {trimmed.Length} ký tự).");
        }

        return OperationResult<string>.Ok(trimmed);
    }

    private static string FormatOverlapError(OverlapConflict conflict)
    {
        var endText = conflict.EndMs.HasValue
            ? VietnamTime.FormatDateTimeSeconds(conflict.EndMs.Value)
            : "đang chạy";
        return $"Khung giờ bị trùng với việc “{conflict.ConflictingTaskTitle}” ({VietnamTime.FormatDateTimeSeconds(conflict.StartMs)} – {endText}).";
    }

    private static string FormatStorageError(string action, Exception ex)
    {
        if (ex is SqliteException sqlEx && (sqlEx.SqliteErrorCode == 13 || sqlEx.SqliteExtendedErrorCode == 13))
            return $"Không thể {action} do hết dung lượng ổ đĩa. Dữ liệu đã lưu trước đó vẫn nguyên vẹn.";

        if (ex is IOException)
            return $"Không thể {action} do lỗi ổ đĩa hoặc hết dung lượng. Dữ liệu đã lưu trước đó vẫn nguyên vẹn.";

        return $"Không thể {action}: {ex.Message}";
    }

    private static SqliteTransaction BeginReadTransaction(SqliteConnection conn)
        => conn.BeginTransaction(System.Data.IsolationLevel.ReadCommitted);

    private static SqliteTransaction BeginImmediateTransaction(SqliteConnection conn)
        => conn.BeginTransaction(deferred: false);

    private static string NewId(string prefix)
        => $"{prefix}_{Guid.NewGuid():N}";

    private static OverlapConflict? FindOverlapConflict(
        SqliteConnection conn,
        SqliteTransaction tx,
        long newStartMs,
        long? newEndMs,
        string? excludeSessionId)
    {
        // Half-open [start, end) overlap check across ALL tasks (including archived).
        // Running session occupies [start, +infinity).
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;

        if (newEndMs.HasValue)
        {
            cmd.CommandText = """
                SELECT s.id, s.task_id, t.title, s.start_ms, s.end_ms
                FROM sessions s
                INNER JOIN tasks t ON t.id = s.task_id
                WHERE ($excludeId IS NULL OR s.id <> $excludeId)
                  AND s.start_ms < $newEndMs
                  AND (s.end_ms IS NULL OR s.end_ms > $newStartMs)
                ORDER BY s.start_ms ASC
                LIMIT 1;
                """;
            cmd.Parameters.AddWithValue("$newEndMs", newEndMs.Value);
        }
        else
        {
            cmd.CommandText = """
                SELECT s.id, s.task_id, t.title, s.start_ms, s.end_ms
                FROM sessions s
                INNER JOIN tasks t ON t.id = s.task_id
                WHERE ($excludeId IS NULL OR s.id <> $excludeId)
                  AND (s.end_ms IS NULL OR s.end_ms > $newStartMs)
                ORDER BY s.start_ms ASC
                LIMIT 1;
                """;
        }

        cmd.Parameters.AddWithValue("$excludeId", (object?)excludeSessionId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$newStartMs", newStartMs);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        return new OverlapConflict(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetInt64(3),
            reader.IsDBNull(4) ? null : reader.GetInt64(4));
    }

    private static List<TaskItem> ReadAllTasks(SqliteConnection conn, SqliteTransaction? tx)
    {
        var list = new List<TaskItem>();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, title, next_step, created_at, updated_at, pinned_at, completed_at, archived_at
            FROM tasks
            ORDER BY updated_at DESC, id ASC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(MapTask(reader));
        return list;
    }

    private static TaskItem? ReadTaskById(SqliteConnection conn, SqliteTransaction tx, string id)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, title, next_step, created_at, updated_at, pinned_at, completed_at, archived_at
            FROM tasks
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapTask(reader) : null;
    }

    private static List<SessionRecord> ReadAllSessions(SqliteConnection conn, SqliteTransaction? tx)
    {
        var list = new List<SessionRecord>();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, task_id, start_ms, end_ms
            FROM sessions
            ORDER BY start_ms ASC, id ASC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(MapSession(reader));
        return list;
    }

    private static SessionRecord? ReadSessionById(SqliteConnection conn, SqliteTransaction tx, string id)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, task_id, start_ms, end_ms
            FROM sessions
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapSession(reader) : null;
    }

    private static SessionRecord? ReadRunningSession(SqliteConnection conn, SqliteTransaction tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, task_id, start_ms, end_ms
            FROM sessions
            WHERE end_ms IS NULL
            LIMIT 1;
            """;
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapSession(reader) : null;
    }

    private static long SumTaskDurationMs(SqliteConnection conn, SqliteTransaction tx, string taskId, long nowMs)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT COALESCE(SUM(MAX(0, COALESCE(end_ms, $nowMs) - start_ms)), 0)
            FROM sessions
            WHERE task_id = $taskId;
            """;
        cmd.Parameters.AddWithValue("$taskId", taskId);
        cmd.Parameters.AddWithValue("$nowMs", nowMs);
        var val = cmd.ExecuteScalar();
        return val is null ? 0L : Convert.ToInt64(val, CultureInfo.InvariantCulture);
    }

    private static int CountPinnedOpenTasks(SqliteConnection conn, SqliteTransaction tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT COUNT(1)
            FROM tasks
            WHERE pinned_at IS NOT NULL AND completed_at IS NULL AND archived_at IS NULL;
            """;
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static AppSettings ReadSettings(SqliteConnection conn, SqliteTransaction? tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT time_zone, reduce_motion FROM settings WHERE id = 1;";
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return AppSettings.Default;

        return new AppSettings(reader.GetString(0), reader.GetInt64(1) != 0);
    }

    private static void WriteSettings(SqliteConnection conn, SqliteTransaction tx, AppSettings settings)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO settings (id, time_zone, reduce_motion) VALUES (1, $tz, $rm)
            ON CONFLICT(id) DO UPDATE SET time_zone = excluded.time_zone, reduce_motion = excluded.reduce_motion;
            """;
        cmd.Parameters.AddWithValue("$tz", settings.TimeZone);
        cmd.Parameters.AddWithValue("$rm", settings.ReduceMotion ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    private static void InsertTask(SqliteConnection conn, SqliteTransaction tx, TaskItem task)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO tasks (id, title, next_step, created_at, updated_at, pinned_at, completed_at, archived_at)
            VALUES ($id, $title, $nextStep, $createdAt, $updatedAt, $pinnedAt, $completedAt, $archivedAt);
            """;
        BindTask(cmd, task);
        cmd.ExecuteNonQuery();
    }

    private static void UpdateTaskRow(SqliteConnection conn, SqliteTransaction tx, TaskItem task)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE tasks
            SET title = $title,
                next_step = $nextStep,
                created_at = $createdAt,
                updated_at = $updatedAt,
                pinned_at = $pinnedAt,
                completed_at = $completedAt,
                archived_at = $archivedAt
            WHERE id = $id;
            """;
        BindTask(cmd, task);
        cmd.ExecuteNonQuery();
    }

    private static void TouchTaskUpdatedAt(SqliteConnection conn, SqliteTransaction tx, string taskId, long nowMs)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE tasks
            SET updated_at = MAX(updated_at, $nowMs)
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", taskId);
        cmd.Parameters.AddWithValue("$nowMs", nowMs);
        cmd.ExecuteNonQuery();
    }

    private static void InsertSession(SqliteConnection conn, SqliteTransaction tx, SessionRecord session)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO sessions (id, task_id, start_ms, end_ms)
            VALUES ($id, $taskId, $startMs, $endMs);
            """;
        cmd.Parameters.AddWithValue("$id", session.Id);
        cmd.Parameters.AddWithValue("$taskId", session.TaskId);
        cmd.Parameters.AddWithValue("$startMs", session.StartMs);
        cmd.Parameters.AddWithValue("$endMs", (object?)session.EndMs ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static void UpdateSessionRow(SqliteConnection conn, SqliteTransaction tx, SessionRecord session)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE sessions
            SET start_ms = $startMs, end_ms = $endMs
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", session.Id);
        cmd.Parameters.AddWithValue("$startMs", session.StartMs);
        cmd.Parameters.AddWithValue("$endMs", (object?)session.EndMs ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static void DeleteSessionRow(SqliteConnection conn, SqliteTransaction tx, string id)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM sessions WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    private static void BindTask(SqliteCommand cmd, TaskItem task)
    {
        cmd.Parameters.AddWithValue("$id", task.Id);
        cmd.Parameters.AddWithValue("$title", task.Title);
        cmd.Parameters.AddWithValue("$nextStep", task.NextStep);
        cmd.Parameters.AddWithValue("$createdAt", task.CreatedAt);
        cmd.Parameters.AddWithValue("$updatedAt", task.UpdatedAt);
        cmd.Parameters.AddWithValue("$pinnedAt", (object?)task.PinnedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$completedAt", (object?)task.CompletedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$archivedAt", (object?)task.ArchivedAt ?? DBNull.Value);
    }

    private static TaskItem MapTask(SqliteDataReader r) => new(
        Id: r.GetString(0),
        Title: r.GetString(1),
        NextStep: r.GetString(2),
        CreatedAt: r.GetInt64(3),
        UpdatedAt: r.GetInt64(4),
        PinnedAt: r.IsDBNull(5) ? null : r.GetInt64(5),
        CompletedAt: r.IsDBNull(6) ? null : r.GetInt64(6),
        ArchivedAt: r.IsDBNull(7) ? null : r.GetInt64(7));

    private static SessionRecord MapSession(SqliteDataReader r) => new(
        Id: r.GetString(0),
        TaskId: r.GetString(1),
        StartMs: r.GetInt64(2),
        EndMs: r.IsDBNull(3) ? null : r.GetInt64(3));
}
