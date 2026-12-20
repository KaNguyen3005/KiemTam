using System.Globalization;
using KiemTam.Core.Clock;
using KiemTam.Core.Time;
using Microsoft.Data.Sqlite;

namespace KiemTam.Core.Data;

public interface IMigrationStep
{
    int TargetVersion { get; }
    void Apply(SqliteConnection connection, SqliteTransaction transaction);
}

public sealed class SchemaV1Migration : IMigrationStep
{
    public int TargetVersion => 1;

    public void Apply(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS tasks (
                id TEXT PRIMARY KEY NOT NULL,
                title TEXT NOT NULL CHECK(length(title) >= 1 AND length(title) <= 120),
                next_step TEXT NOT NULL DEFAULT '' CHECK(length(next_step) <= 500),
                created_at INTEGER NOT NULL,
                updated_at INTEGER NOT NULL,
                pinned_at INTEGER NULL,
                completed_at INTEGER NULL,
                archived_at INTEGER NULL,
                CHECK(pinned_at IS NULL OR (completed_at IS NULL AND archived_at IS NULL))
            );

            CREATE TABLE IF NOT EXISTS sessions (
                id TEXT PRIMARY KEY NOT NULL,
                task_id TEXT NOT NULL,
                start_ms INTEGER NOT NULL,
                end_ms INTEGER NULL CHECK(end_ms IS NULL OR end_ms > start_ms),
                FOREIGN KEY (task_id) REFERENCES tasks(id) ON DELETE RESTRICT
            );

            CREATE UNIQUE INDEX IF NOT EXISTS ux_sessions_single_running
                ON sessions((1)) WHERE end_ms IS NULL;

            CREATE INDEX IF NOT EXISTS ix_sessions_task_id
                ON sessions(task_id);

            CREATE INDEX IF NOT EXISTS ix_sessions_start_ms
                ON sessions(start_ms);

            CREATE INDEX IF NOT EXISTS ix_sessions_end_ms
                ON sessions(end_ms);

            CREATE INDEX IF NOT EXISTS ix_tasks_updated_id
                ON tasks(updated_at DESC, id ASC);

            CREATE INDEX IF NOT EXISTS ix_tasks_completed_at
                ON tasks(completed_at);

            CREATE TABLE IF NOT EXISTS settings (
                id INTEGER PRIMARY KEY CHECK(id = 1),
                time_zone TEXT NOT NULL,
                reduce_motion INTEGER NOT NULL DEFAULT 0 CHECK(reduce_motion IN (0, 1))
            );

            INSERT OR IGNORE INTO settings (id, time_zone, reduce_motion)
                VALUES (1, 'Asia/Ho_Chi_Minh', 0);

            CREATE TABLE IF NOT EXISTS ui_state (
                key TEXT PRIMARY KEY NOT NULL,
                value TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }
}

public sealed class DatabaseMigrationException : Exception
{
    public string? BackupPath { get; }

    public DatabaseMigrationException(string message, string? backupPath, Exception innerException)
        : base(message, innerException)
    {
        BackupPath = backupPath;
    }
}

public sealed class DatabaseMigrator
{
    public const int CurrentSchemaVersion = 1;

    private readonly KiemTamPaths _paths;
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IClock _clock;
    private readonly IReadOnlyList<IMigrationStep> _steps;

    public DatabaseMigrator(
        KiemTamPaths paths,
        SqliteConnectionFactory connectionFactory,
        IClock clock,
        IReadOnlyList<IMigrationStep>? steps = null)
    {
        _paths = paths;
        _connectionFactory = connectionFactory;
        _clock = clock;
        _steps = (steps ?? [new SchemaV1Migration()])
            .OrderBy(s => s.TargetVersion)
            .ToArray();
    }

    public string? LastBackupPath { get; private set; }

    public void EnsureMigrated()
    {
        _paths.EnsureDirectories();
        int currentVersion;
        using (var conn = _connectionFactory.OpenConnection())
        {
            currentVersion = ReadUserVersion(conn);
        }

        var pending = _steps.Where(s => s.TargetVersion > currentVersion).ToArray();
        if (pending.Length == 0)
            return;

        string? backupPath = null;
        if (currentVersion > 0 && File.Exists(_paths.DatabasePath))
        {
            var maxTarget = pending[^1].TargetVersion;
            var stamp = VietnamTime.ToVietnamDateTimeOffset(_clock.UtcNowMs)
                .ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            backupPath = Path.Combine(_paths.BackupDirectory, $"kiem-tam-pre-v{maxTarget}-{stamp}.db");
            CreateConsistentBackup(backupPath);
            LastBackupPath = backupPath;
        }

        try
        {
            using var conn = _connectionFactory.OpenConnection();
            using var tx = conn.BeginTransaction(deferred: false);

            foreach (var step in pending)
            {
                step.Apply(conn, tx);
                using var versionCmd = conn.CreateCommand();
                versionCmd.Transaction = tx;
                versionCmd.CommandText = $"PRAGMA user_version = {step.TargetVersion};";
                versionCmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
        catch (Exception ex)
        {
            SqliteConnection.ClearAllPools();
            if (backupPath != null && File.Exists(backupPath))
            {
                RestoreFromBackup(backupPath);
            }

            throw new DatabaseMigrationException(
                "Không thể nâng cấp cơ sở dữ liệu. Đã hoàn tác và giữ nguyên dữ liệu cũ từ bản sao an toàn.",
                backupPath,
                ex);
        }
    }

    public void CreateConsistentBackup(string destinationPath)
    {
        var destDir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(destDir))
            Directory.CreateDirectory(destDir);

        if (File.Exists(destinationPath))
            File.Delete(destinationPath);

        using var source = _connectionFactory.OpenConnection();
        using var dest = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());
        dest.Open();
        source.BackupDatabase(dest);
    }

    private void RestoreFromBackup(string backupPath)
    {
        SqliteConnection.ClearAllPools();

        var walPath = _paths.DatabasePath + "-wal";
        var shmPath = _paths.DatabasePath + "-shm";

        if (File.Exists(walPath))
            File.Delete(walPath);
        if (File.Exists(shmPath))
            File.Delete(shmPath);

        File.Copy(backupPath, _paths.DatabasePath, overwrite: true);
    }

    public static int ReadUserVersion(SqliteConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        var result = cmd.ExecuteScalar();
        return result is null ? 0 : Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }
}
