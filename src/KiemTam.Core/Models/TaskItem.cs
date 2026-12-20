namespace KiemTam.Core.Models;

public sealed record TaskItem(
    string Id,
    string Title,
    string NextStep,
    long CreatedAt,
    long UpdatedAt,
    long? PinnedAt,
    long? CompletedAt,
    long? ArchivedAt)
{
    public bool IsArchived => ArchivedAt.HasValue;
    public bool IsCompleted => CompletedAt.HasValue;
    public bool IsOpen => !CompletedAt.HasValue && !ArchivedAt.HasValue;
    public bool IsPinned => PinnedAt.HasValue && IsOpen;
}
