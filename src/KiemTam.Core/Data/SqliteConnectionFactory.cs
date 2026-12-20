using Microsoft.Data.Sqlite;

namespace KiemTam.Core.Data;

public interface IWriteFaultInjector
{
    void BeforeCommit(string operationName);
}

public sealed class SqliteConnectionFactory
{
    public string DatabasePath { get; }

    public SqliteConnectionFactory(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
    }

    public string BuildConnectionString()
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
            ForeignKeys = true,
            Pooling = true
        };
        return builder.ToString();
    }

    public SqliteConnection OpenConnection()
    {
        var dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var connection = new SqliteConnection(BuildConnectionString());
        connection.Open();

        using var pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = """
            PRAGMA foreign_keys = ON;
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            PRAGMA busy_timeout = 5000;
            """;
        pragmaCmd.ExecuteNonQuery();

        return connection;
    }

    public void CheckpointAndClosePools()
    {
        try
        {
            if (File.Exists(DatabasePath))
            {
                using var conn = OpenConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                cmd.ExecuteNonQuery();
            }
        }
        catch
        {
            // Ignore checkpoint failures during cleanup/shutdown.
        }
        finally
        {
            SqliteConnection.ClearAllPools();
        }
    }
}
