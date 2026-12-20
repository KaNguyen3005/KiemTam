namespace KiemTam.Core.Models;

public sealed record SessionRecord(
    string Id,
    string TaskId,
    long StartMs,
    long? EndMs)
{
    public bool IsRunning => !EndMs.HasValue;

    public long GetDurationMs(long nowMs)
    {
        var end = EndMs ?? nowMs;
        var diff = end - StartMs;
        return diff > 0 ? diff : 0L;
    }
}
