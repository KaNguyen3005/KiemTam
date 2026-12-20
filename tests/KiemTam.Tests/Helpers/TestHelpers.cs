using KiemTam.Core.Clock;

namespace KiemTam.Tests.Helpers;

public sealed class FakeClock : IClock
{
    private long _nowMs;

    public FakeClock(long initialNowMs)
    {
        _nowMs = initialNowMs;
    }

    public long UtcNowMs
    {
        get => Interlocked.Read(ref _nowMs);
        set => Interlocked.Exchange(ref _nowMs, value);
    }

    public void Advance(TimeSpan delta)
    {
        Interlocked.Add(ref _nowMs, (long)delta.TotalMilliseconds);
    }

    public void AdvanceMinutes(double minutes) => Advance(TimeSpan.FromMinutes(minutes));
    public void AdvanceSeconds(double seconds) => Advance(TimeSpan.FromSeconds(seconds));
    public void AdvanceHours(double hours) => Advance(TimeSpan.FromHours(hours));
}

public sealed class TestWorkspace : IDisposable
{
    public string DataDirectory { get; }
    public KiemTam.Core.Data.KiemTamPaths Paths { get; }

    public TestWorkspace()
    {
        DataDirectory = Path.Combine(Path.GetTempPath(), "KiemTamTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);
        Paths = new KiemTam.Core.Data.KiemTamPaths(DataDirectory);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(DataDirectory))
                Directory.Delete(DataDirectory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup on Windows.
        }
    }
}

public sealed class ToggleableFaultInjector : KiemTam.Core.Data.IWriteFaultInjector
{
    public string? FailOperation { get; set; }
    public Exception ExceptionToThrow { get; set; } = new IOException("Giả lập lỗi ghi dữ liệu / hết dung lượng đĩa.");
    public int TriggerCount { get; private set; }

    public void BeforeCommit(string operationName)
    {
        if (FailOperation != null && (FailOperation == "*" || string.Equals(FailOperation, operationName, StringComparison.OrdinalIgnoreCase)))
        {
            TriggerCount++;
            throw ExceptionToThrow;
        }
    }
}
