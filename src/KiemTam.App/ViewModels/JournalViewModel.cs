using System.Collections.ObjectModel;
using KiemTam.Core.Clock;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.ViewModels;

public sealed class SevenDayBarItem
{
    public DateOnly Date { get; init; }
    public string DayLabel { get; init; } = string.Empty;
    public string DateShortLabel { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public long TotalMs { get; init; }
    public double HeightRatio { get; init; }
    public double BarHeightDip { get; init; }
    public int Level { get; init; }
    public bool IsToday { get; init; }
    public bool IsSelected { get; init; }
    public bool HasCompleted { get; init; }
    public string TooltipText { get; init; } = string.Empty;
}

public sealed class DayTaskTotalRow
{
    public string TaskId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public string ArchivedLabel { get; init; } = string.Empty;
    public bool IsArchived { get; init; }
}

public sealed class DaySliceRow
{
    public string SessionId { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string TaskTitle { get; init; } = string.Empty;
    public string RangeText { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public bool IsRunning { get; init; }
    public DaySessionSlice Slice { get; init; } = null!;
}

public sealed class DayCompletedRow
{
    public string TaskId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CompletedAtText { get; init; } = string.Empty;
    public string TotalText { get; init; } = string.Empty;
}

public sealed class JournalViewModel : ObservableObject
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;
    private readonly StatisticsService _stats;
    private readonly IAppDialogs _dialogs;

    private DateOnly _today;
    private DateOnly _selectedDate;
    private ContributionCalendar? _calendar;

    // Today summary (FR-18)
    private string _todayTotalText = "0 phút";
    private string _todayCompletedText = "0 việc xong";
    private string _todaySessionText = "0 phiên";
    private bool _isTodayLiveRunning;
    private bool _isAllWeekEmpty = true;

    // Selected day detail (FR-21)
    private string _selectedDateHeader = string.Empty;
    private string _selectedDayTotalText = "0 phút";
    private string _selectedDayMetaText = string.Empty;
    private bool _isSelectedDayEmpty = true;
    private bool _isSelectedDayRunning;

    public event EventHandler<ContributionCalendar>? CalendarUpdated;

    public JournalViewModel(
        ISessionCoordinator coordinator,
        IClock clock,
        StatisticsService stats,
        IAppDialogs dialogs)
    {
        _coordinator = coordinator;
        _clock = clock;
        _stats = stats;
        _dialogs = dialogs;

        var nowDate = VietnamTime.ToVietnamDate(clock.UtcNowMs);
        _today = nowDate;
        _selectedDate = nowDate;

        SevenDayBars = new ObservableCollection<SevenDayBarItem>();
        SelectedTaskTotals = new ObservableCollection<DayTaskTotalRow>();
        SelectedSlices = new ObservableCollection<DaySliceRow>();
        SelectedCompletedTasks = new ObservableCollection<DayCompletedRow>();

        SelectDateCommand = new RelayCommand(p =>
        {
            if (p is DateOnly d)
                SelectDate(d);
        });
        EditSliceCommand = new AsyncRelayCommand(async p =>
        {
            if (p is DaySliceRow row)
                await EditSliceAsync(row);
        });
        DeleteSliceCommand = new AsyncRelayCommand(async p =>
        {
            if (p is DaySliceRow row)
                await DeleteSliceAsync(row);
        });
    }

    public ObservableCollection<SevenDayBarItem> SevenDayBars { get; }
    public ObservableCollection<DayTaskTotalRow> SelectedTaskTotals { get; }
    public ObservableCollection<DaySliceRow> SelectedSlices { get; }
    public ObservableCollection<DayCompletedRow> SelectedCompletedTasks { get; }

    public RelayCommand SelectDateCommand { get; }
    public AsyncRelayCommand EditSliceCommand { get; }
    public AsyncRelayCommand DeleteSliceCommand { get; }

    public DateOnly Today => _today;
    public DateTime MaxSelectableDateTime => new(_today.Year, _today.Month, _today.Day);

    public DateOnly SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (value > _today)
                return;
            if (SetProperty(ref _selectedDate, value))
            {
                OnPropertyChanged(nameof(SelectedDateTime));
                RefreshSelectedDayAndVisuals(_coordinator.CurrentSnapshot, _clock.UtcNowMs);
            }
        }
    }

    public DateTime SelectedDateTime
    {
        get => new(_selectedDate.Year, _selectedDate.Month, _selectedDate.Day);
        set
        {
            var d = DateOnly.FromDateTime(value);
            if (d <= _today)
                SelectedDate = d;
            else
                OnPropertyChanged(nameof(SelectedDateTime));
        }
    }

    public ContributionCalendar? Calendar => _calendar;

    public string TodayTotalText
    {
        get => _todayTotalText;
        private set => SetProperty(ref _todayTotalText, value);
    }

    public string TodayCompletedText
    {
        get => _todayCompletedText;
        private set => SetProperty(ref _todayCompletedText, value);
    }

    public string TodaySessionText
    {
        get => _todaySessionText;
        private set => SetProperty(ref _todaySessionText, value);
    }

    public bool IsTodayLiveRunning
    {
        get => _isTodayLiveRunning;
        private set => SetProperty(ref _isTodayLiveRunning, value);
    }

    public bool IsAllWeekEmpty
    {
        get => _isAllWeekEmpty;
        private set => SetProperty(ref _isAllWeekEmpty, value);
    }

    public string SelectedDateHeader
    {
        get => _selectedDateHeader;
        private set => SetProperty(ref _selectedDateHeader, value);
    }

    public string SelectedDayTotalText
    {
        get => _selectedDayTotalText;
        private set => SetProperty(ref _selectedDayTotalText, value);
    }

    public string SelectedDayMetaText
    {
        get => _selectedDayMetaText;
        private set => SetProperty(ref _selectedDayMetaText, value);
    }

    public bool IsSelectedDayEmpty
    {
        get => _isSelectedDayEmpty;
        private set => SetProperty(ref _isSelectedDayEmpty, value);
    }

    public bool IsSelectedDayRunning
    {
        get => _isSelectedDayRunning;
        private set => SetProperty(ref _isSelectedDayRunning, value);
    }

    public void SelectDate(DateOnly date)
    {
        if (date > _today)
            return;
        SelectedDate = date;
    }

    public void RefreshFromSnapshot(SessionServiceSnapshot snap, bool checkDayRollover = true)
    {
        var nowMs = _clock.UtcNowMs;
        var currentToday = VietnamTime.ToVietnamDate(nowMs);
        if (checkDayRollover && currentToday != _today)
        {
            var wasViewingOldToday = _selectedDate == _today;
            _today = currentToday;
            OnPropertyChanged(nameof(Today));
            OnPropertyChanged(nameof(MaxSelectableDateTime));
            if (wasViewingOldToday)
            {
                _selectedDate = currentToday;
                OnPropertyChanged(nameof(SelectedDate));
                OnPropertyChanged(nameof(SelectedDateTime));
            }
        }

        // Today summary (FR-18)
        var todaySummary = _stats.GetDaySummary(_today, snap.Tasks, snap.Sessions, nowMs);
        TodayTotalText = DurationFormatter.FormatCompact(todaySummary.TotalMs);
        TodayCompletedText = $"{todaySummary.CompletedCount} việc xong";
        TodaySessionText = $"{todaySummary.SessionCount} phiên";
        IsTodayLiveRunning = todaySummary.IsLiveRunning;

        // 53-week calendar (FR-20)
        _calendar = _stats.GetContributionCalendar(_today, snap.Tasks, snap.Sessions, nowMs);
        CalendarUpdated?.Invoke(this, _calendar);

        RefreshSelectedDayAndVisuals(snap, nowMs);
    }

    public void UpdateLiveTick()
    {
        var snap = _coordinator.CurrentSnapshot;
        var nowMs = _clock.UtcNowMs;
        var currentToday = VietnamTime.ToVietnamDate(nowMs);
        if (currentToday != _today)
        {
            RefreshFromSnapshot(snap, checkDayRollover: true);
            return;
        }

        if (snap.RunningSession == null)
            return;

        var todaySummary = _stats.GetDaySummary(_today, snap.Tasks, snap.Sessions, nowMs);
        TodayTotalText = DurationFormatter.FormatCompact(todaySummary.TotalMs);
        TodaySessionText = $"{todaySummary.SessionCount} phiên";
        IsTodayLiveRunning = todaySummary.IsLiveRunning;

        if (_selectedDate == _today)
        {
            SelectedDayTotalText = DurationFormatter.FormatCompact(todaySummary.TotalMs);
            IsSelectedDayRunning = todaySummary.IsLiveRunning;
        }
    }

    private void RefreshSelectedDayAndVisuals(SessionServiceSnapshot snap, long nowMs)
    {
        // Last 7 days bar chart (FR-19)
        var seven = _stats.GetLastSevenDays(_today, snap.Tasks, snap.Sessions, nowMs);
        var maxMs = seven.Max(d => d.TotalMs);
        IsAllWeekEmpty = maxMs <= 0;

        SevenDayBars.Clear();
        foreach (var d in seven)
        {
            var ratio = maxMs > 0 ? (double)d.TotalMs / maxMs : 0;
            var heightDip = d.TotalMs > 0 ? Math.Max(6, ratio * 84) : 0;
            SevenDayBars.Add(new SevenDayBarItem
            {
                Date = d.Date,
                DayLabel = d.Date == _today ? "Nay" : VietnamTime.DayOfWeekShortVietnamese(d.Date),
                DateShortLabel = $"{d.Date.Day:D2}/{d.Date.Month:D2}",
                DurationText = DurationFormatter.FormatCompact(d.TotalMs),
                TotalMs = d.TotalMs,
                HeightRatio = ratio,
                BarHeightDip = heightDip,
                Level = d.Level,
                IsToday = d.IsToday,
                IsSelected = d.Date == _selectedDate,
                HasCompleted = d.HasCompletedTasks,
                TooltipText = $"{VietnamTime.FormatDate(d.Date)} · {DurationFormatter.FormatCompact(d.TotalMs)} · {d.CompletedCount} việc xong"
            });
        }

        // Selected day details (FR-21)
        var detail = _stats.GetDaySummary(_selectedDate, snap.Tasks, snap.Sessions, nowMs);
        SelectedDateHeader = _selectedDate == _today
            ? $"Hôm nay · {VietnamTime.FormatDate(_selectedDate)}"
            : $"Ngày {VietnamTime.FormatDate(_selectedDate)}";
        SelectedDayTotalText = DurationFormatter.FormatCompact(detail.TotalMs);
        SelectedDayMetaText = $"{detail.SessionCount} phiên · {detail.CompletedCount} việc xong";
        IsSelectedDayRunning = detail.IsLiveRunning;
        IsSelectedDayEmpty = detail.TotalMs == 0 && detail.SessionCount == 0 && detail.CompletedCount == 0;

        SelectedTaskTotals.Clear();
        foreach (var tt in detail.TaskTotals)
        {
            SelectedTaskTotals.Add(new DayTaskTotalRow
            {
                TaskId = tt.TaskId,
                Title = tt.TaskTitle,
                DurationText = DurationFormatter.FormatCompact(tt.DurationMs),
                ArchivedLabel = tt.IsArchived ? "Lưu trữ" : string.Empty,
                IsArchived = tt.IsArchived
            });
        }

        SelectedSlices.Clear();
        foreach (var sl in detail.SessionSlices)
        {
            var endText = sl.IsRunning ? "đang chạy" : VietnamTime.FormatTimeSeconds(sl.SliceEndMs);
            SelectedSlices.Add(new DaySliceRow
            {
                SessionId = sl.SessionId,
                TaskId = sl.TaskId,
                TaskTitle = sl.TaskTitle,
                RangeText = $"{VietnamTime.FormatTimeSeconds(sl.SliceStartMs)} – {endText}",
                DurationText = DurationFormatter.FormatDetail(sl.SliceDurationMs),
                IsRunning = sl.IsRunning,
                Slice = sl
            });
        }

        SelectedCompletedTasks.Clear();
        foreach (var t in detail.CompletedTasks)
        {
            SelectedCompletedTasks.Add(new DayCompletedRow
            {
                TaskId = t.Id,
                Title = t.Title,
                CompletedAtText = VietnamTime.FormatTimeMinutes(t.CompletedAt!.Value),
                TotalText = DurationFormatter.FormatCompact(snap.GetTaskTotalMs(t.Id, nowMs))
            });
        }
    }

    private async Task EditSliceAsync(DaySliceRow row)
    {
        var sl = row.Slice;
        if (sl.IsRunning)
        {
            await _dialogs.ShowEditRunningEndAsync(sl.TaskTitle, sl.OriginalStartMs, sl.SessionId);
        }
        else
        {
            var orig = new SessionRecord(sl.SessionId, sl.TaskId, sl.OriginalStartMs, sl.OriginalEndMs);
            await _dialogs.ShowEditClosedSessionAsync(sl.TaskTitle, orig);
        }
    }

    private async Task DeleteSliceAsync(DaySliceRow row)
    {
        var sl = row.Slice;
        if (sl.IsRunning)
            return;

        var orig = new SessionRecord(sl.SessionId, sl.TaskId, sl.OriginalStartMs, sl.OriginalEndMs);
        var confirmed = await _dialogs.ShowDeleteSessionConfirmAsync(sl.TaskTitle, orig);
        if (!confirmed)
            return;

        await _coordinator.DeleteClosedSessionAsync(sl.SessionId);
    }
}
