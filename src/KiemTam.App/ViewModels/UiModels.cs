using System.Windows;

namespace KiemTam.App.ViewModels;

public enum AppPage
{
    Today,
    TaskBank,
    Journal,
    Settings
}

public interface IAppDialogs
{
    Task<bool> ShowEditRunningEndAsync(string taskTitle, long startMs, string sessionId);
    Task<bool> ShowEditClosedSessionAsync(string taskTitle, KiemTam.Core.Models.SessionRecord session);
    Task<bool> ShowDeleteSessionConfirmAsync(string taskTitle, KiemTam.Core.Models.SessionRecord session);
    Task ShowMessageAsync(string title, string message);
}

public sealed class TodayPinnedTaskRow : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string NextStep { get; init; } = string.Empty;
    public string TotalText { get; init; } = string.Empty;
    public bool HasNextStep => !string.IsNullOrWhiteSpace(NextStep);
    public string ActionLabel { get; init; } = "Bắt đầu";
    public bool IsSwitchAction { get; init; }
}

public sealed class TodayCompletedTaskRow
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string TotalText { get; init; } = string.Empty;
    public string CompletedAtText { get; init; } = string.Empty;
}

public sealed class SessionDetailRow
{
    public string SessionId { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string TaskTitle { get; init; } = string.Empty;
    public string RangeText { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public KiemTam.Core.Models.SessionRecord Record { get; init; } = null!;
}
