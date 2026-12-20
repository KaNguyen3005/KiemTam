using System.Collections.ObjectModel;
using KiemTam.Core.Clock;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.ViewModels;

public sealed class TodayViewModel : ObservableObject
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;
    private readonly IAppDialogs _dialogs;
    private readonly Action<string> _announce;
    private readonly Action _triggerStartEffect;
    private readonly Action _triggerCompleteEffect;

    private string _newTaskTitle = string.Empty;
    private string _validationError = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;

    // Primary task state
    private TaskItem? _primaryTask;
    private bool _hasPrimaryTask;
    private bool _isRunning;
    private string _primaryTitle = string.Empty;
    private string _primaryNextStep = string.Empty;
    private string _primaryTotalText = "0 phút";
    private string _primaryActionLabel = "Bắt đầu";
    private string _clockText = "00:00:00";
    private string _startedAtText = string.Empty;
    private bool _showFourHourReminder;
    private bool _showClockRevertedWarning;
    private string _clockRevertedMessage = string.Empty;

    // Post-stop optional note panel (FR-09)
    private bool _showPostStopBanner;
    private string _postStopTaskId = string.Empty;
    private string _postStopTitle = string.Empty;
    private string _postStopSummary = string.Empty;
    private string _postStopNote = string.Empty;

    // Post-complete banner (FR-10)
    private bool _showPostCompleteBanner;
    private string _postCompleteSummary = string.Empty;
    private bool _showAllPinnedDoneLine;

    // Rest mode (FR-12)
    private bool _isRestMode;

    // Pinned list & completed today list
    private bool _isPinnedExpanded;
    private int _hiddenPinnedCount;
    private bool _isCompletedTodayExpanded;
    private int _completedTodayCount;

    public TodayViewModel(
        ISessionCoordinator coordinator,
        IClock clock,
        IAppDialogs dialogs,
        Action<string> announce,
        Action triggerStartEffect,
        Action triggerCompleteEffect)
    {
        _coordinator = coordinator;
        _clock = clock;
        _dialogs = dialogs;
        _announce = announce;
        _triggerStartEffect = triggerStartEffect;
        _triggerCompleteEffect = triggerCompleteEffect;

        PinnedRows = new ObservableCollection<TodayPinnedTaskRow>();
        CompletedTodayRows = new ObservableCollection<TodayCompletedTaskRow>();

        AddTaskCommand = new AsyncRelayCommand(AddTaskAsync);
        QuickStartCommand = new AsyncRelayCommand(QuickStartAsync, () => !IsRunning);
        PrimaryStartOrResumeCommand = new AsyncRelayCommand(StartOrResumePrimaryAsync);
        StopCommand = new AsyncRelayCommand(StopRunningAsync, () => IsRunning);
        CompletePrimaryCommand = new AsyncRelayCommand(CompletePrimaryAsync, () => HasPrimaryTask);
        EditRunningEndCommand = new AsyncRelayCommand(EditRunningEndAsync, () => IsRunning);
        EditPrimaryNoteCommand = new AsyncRelayCommand(SavePrimaryNoteAsync);
        SavePostStopNoteCommand = new AsyncRelayCommand(SavePostStopNoteAsync);
        DismissPostStopCommand = new RelayCommand(() => ShowPostStopBanner = false);
        DismissPostCompleteCommand = new RelayCommand(() => ShowPostCompleteBanner = false);
        EnterRestModeCommand = new RelayCommand(EnterRestMode, () => !IsRunning);
        ExitRestModeCommand = new RelayCommand(ExitRestMode);
        TogglePinnedExpandedCommand = new RelayCommand(() =>
        {
            IsPinnedExpanded = !IsPinnedExpanded;
            RefreshFromSnapshot(_coordinator.CurrentSnapshot);
        });
        ToggleCompletedTodayCommand = new RelayCommand(() => IsCompletedTodayExpanded = !IsCompletedTodayExpanded);

        StartOrSwitchTaskCommand = new AsyncRelayCommand(async p =>
        {
            if (p is string taskId)
                await StartOrSwitchTaskAsync(taskId);
        });
        CompleteTaskCommand = new AsyncRelayCommand(async p =>
        {
            if (p is string taskId)
                await CompleteSpecificTaskAsync(taskId);
        });
        UnpinTaskCommand = new AsyncRelayCommand(async p =>
        {
            if (p is string taskId)
                await UnpinTaskAsync(taskId);
        });
    }

    public ObservableCollection<TodayPinnedTaskRow> PinnedRows { get; }
    public ObservableCollection<TodayCompletedTaskRow> CompletedTodayRows { get; }

    public AsyncRelayCommand AddTaskCommand { get; }
    public AsyncRelayCommand QuickStartCommand { get; }
    public AsyncRelayCommand PrimaryStartOrResumeCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand CompletePrimaryCommand { get; }
    public AsyncRelayCommand EditRunningEndCommand { get; }
    public AsyncRelayCommand EditPrimaryNoteCommand { get; }
    public AsyncRelayCommand SavePostStopNoteCommand { get; }
    public RelayCommand DismissPostStopCommand { get; }
    public RelayCommand DismissPostCompleteCommand { get; }
    public RelayCommand EnterRestModeCommand { get; }
    public RelayCommand ExitRestModeCommand { get; }
    public RelayCommand TogglePinnedExpandedCommand { get; }
    public RelayCommand ToggleCompletedTodayCommand { get; }
    public AsyncRelayCommand StartOrSwitchTaskCommand { get; }
    public AsyncRelayCommand CompleteTaskCommand { get; }
    public AsyncRelayCommand UnpinTaskCommand { get; }

    public string NewTaskTitle
    {
        get => _newTaskTitle;
        set
        {
            if (SetProperty(ref _newTaskTitle, value) && !string.IsNullOrEmpty(_validationError))
                ValidationError = string.Empty;
        }
    }

    public string ValidationError
    {
        get => _validationError;
        set => SetProperty(ref _validationError, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsStatusError
    {
        get => _isStatusError;
        set => SetProperty(ref _isStatusError, value);
    }

    public bool HasPrimaryTask
    {
        get => _hasPrimaryTask;
        private set
        {
            if (SetProperty(ref _hasPrimaryTask, value))
                CompletePrimaryCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                QuickStartCommand.RaiseCanExecuteChanged();
                StopCommand.RaiseCanExecuteChanged();
                EditRunningEndCommand.RaiseCanExecuteChanged();
                EnterRestModeCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string PrimaryTitle
    {
        get => _primaryTitle;
        private set => SetProperty(ref _primaryTitle, value);
    }

    public string PrimaryNextStep
    {
        get => _primaryNextStep;
        set => SetProperty(ref _primaryNextStep, value);
    }

    public bool HasPrimaryNextStep => !string.IsNullOrWhiteSpace(_primaryNextStep);

    public string PrimaryTotalText
    {
        get => _primaryTotalText;
        private set => SetProperty(ref _primaryTotalText, value);
    }

    public string PrimaryActionLabel
    {
        get => _primaryActionLabel;
        private set => SetProperty(ref _primaryActionLabel, value);
    }

    public string ClockText
    {
        get => _clockText;
        private set => SetProperty(ref _clockText, value);
    }

    public string StartedAtText
    {
        get => _startedAtText;
        private set => SetProperty(ref _startedAtText, value);
    }

    public bool ShowFourHourReminder
    {
        get => _showFourHourReminder;
        private set => SetProperty(ref _showFourHourReminder, value);
    }

    public bool ShowClockRevertedWarning
    {
        get => _showClockRevertedWarning;
        private set => SetProperty(ref _showClockRevertedWarning, value);
    }

    public string ClockRevertedMessage
    {
        get => _clockRevertedMessage;
        private set => SetProperty(ref _clockRevertedMessage, value);
    }

    public bool ShowPostStopBanner
    {
        get => _showPostStopBanner;
        set => SetProperty(ref _showPostStopBanner, value);
    }

    public string PostStopTitle
    {
        get => _postStopTitle;
        private set => SetProperty(ref _postStopTitle, value);
    }

    public string PostStopSummary
    {
        get => _postStopSummary;
        private set => SetProperty(ref _postStopSummary, value);
    }

    public string PostStopNote
    {
        get => _postStopNote;
        set => SetProperty(ref _postStopNote, value);
    }

    public bool ShowPostCompleteBanner
    {
        get => _showPostCompleteBanner;
        set => SetProperty(ref _showPostCompleteBanner, value);
    }

    public string PostCompleteSummary
    {
        get => _postCompleteSummary;
        private set => SetProperty(ref _postCompleteSummary, value);
    }

    public bool ShowAllPinnedDoneLine
    {
        get => _showAllPinnedDoneLine;
        private set => SetProperty(ref _showAllPinnedDoneLine, value);
    }

    public bool IsRestMode
    {
        get => _isRestMode;
        private set => SetProperty(ref _isRestMode, value);
    }

    public bool IsPinnedExpanded
    {
        get => _isPinnedExpanded;
        private set
        {
            if (SetProperty(ref _isPinnedExpanded, value))
                OnPropertyChanged(nameof(TogglePinnedButtonText));
        }
    }

    public int HiddenPinnedCount
    {
        get => _hiddenPinnedCount;
        private set
        {
            if (SetProperty(ref _hiddenPinnedCount, value))
            {
                OnPropertyChanged(nameof(ShowTogglePinnedButton));
                OnPropertyChanged(nameof(TogglePinnedButtonText));
            }
        }
    }

    public bool ShowTogglePinnedButton => _hiddenPinnedCount > 0 || _isPinnedExpanded;

    public string TogglePinnedButtonText => _isPinnedExpanded
        ? "Thu gọn"
        : $"Xem thêm ({_hiddenPinnedCount})";

    public bool IsCompletedTodayExpanded
    {
        get => _isCompletedTodayExpanded;
        set => SetProperty(ref _isCompletedTodayExpanded, value);
    }

    public int CompletedTodayCount
    {
        get => _completedTodayCount;
        private set
        {
            if (SetProperty(ref _completedTodayCount, value))
                OnPropertyChanged(nameof(CompletedTodayHeader));
        }
    }

    public string CompletedTodayHeader => $"Đã xong hôm nay ({_completedTodayCount})";

    public bool HasNoPinnedTasks => PinnedRows.Count == 0 && !HasPrimaryTask;

    public string? PrimaryTaskId => _primaryTask?.Id;

    public void RefreshFromSnapshot(SessionServiceSnapshot snap)
    {
        var nowMs = _clock.UtcNowMs;
        var running = snap.RunningSession;
        IsRunning = running != null;

        if (IsRunning && IsRestMode)
            IsRestMode = false;

        _primaryTask = _coordinator.GetPrimaryTodayTask(snap);
        HasPrimaryTask = _primaryTask != null;

        if (_primaryTask != null)
        {
            PrimaryTitle = _primaryTask.Title;
            PrimaryNextStep = _primaryTask.NextStep;
            OnPropertyChanged(nameof(HasPrimaryNextStep));

            var totalMs = snap.GetTaskTotalMs(_primaryTask.Id, nowMs);
            PrimaryTotalText = $"Tổng đã ghi: {DurationFormatter.FormatCompact(totalMs)}";

            var hasEndedSession = snap.Sessions.Any(s => s.TaskId == _primaryTask.Id && s.EndMs.HasValue);
            PrimaryActionLabel = hasEndedSession ? "Làm tiếp" : "Bắt đầu";
        }
        else
        {
            PrimaryTitle = string.Empty;
            PrimaryNextStep = string.Empty;
            OnPropertyChanged(nameof(HasPrimaryNextStep));
            PrimaryTotalText = "0 phút";
            PrimaryActionLabel = "Bắt đầu";
        }

        UpdateClockDisplay(snap, nowMs);

        // Remaining pinned tasks (do not duplicate primary)
        var allRemaining = _coordinator.GetRemainingPinnedTodayTasks(snap);
        var visibleCount = IsPinnedExpanded ? allRemaining.Count : Math.Min(3, allRemaining.Count);
        HiddenPinnedCount = Math.Max(0, allRemaining.Count - 3);

        PinnedRows.Clear();
        for (int i = 0; i < visibleCount; i++)
        {
            var t = allRemaining[i];
            var taskMs = snap.GetTaskTotalMs(t.Id, nowMs);
            var hasHistory = snap.Sessions.Any(s => s.TaskId == t.Id && s.EndMs.HasValue);
            PinnedRows.Add(new TodayPinnedTaskRow
            {
                Id = t.Id,
                Title = t.Title,
                NextStep = t.NextStep,
                TotalText = taskMs > 0 ? DurationFormatter.FormatCompact(taskMs) : "Chưa bấm giờ",
                ActionLabel = IsRunning ? "Chuyển sang" : (hasHistory ? "Làm tiếp" : "Bắt đầu"),
                IsSwitchAction = IsRunning
            });
        }

        // Completed today (Vietnam time)
        var today = VietnamTime.ToVietnamDate(nowMs);
        var (dayStart, dayEnd) = VietnamTime.GetDayBoundsMs(today);
        var completedToday = snap.Tasks
            .Where(t => t.CompletedAt.HasValue && t.CompletedAt.Value >= dayStart && t.CompletedAt.Value < dayEnd)
            .OrderByDescending(t => t.CompletedAt!.Value)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToArray();

        CompletedTodayRows.Clear();
        foreach (var t in completedToday)
        {
            var totalMs = snap.GetTaskTotalMs(t.Id, nowMs);
            CompletedTodayRows.Add(new TodayCompletedTaskRow
            {
                Id = t.Id,
                Title = t.Title,
                TotalText = DurationFormatter.FormatCompact(totalMs),
                CompletedAtText = VietnamTime.FormatTimeMinutes(t.CompletedAt!.Value)
            });
        }
        CompletedTodayCount = completedToday.Length;
        OnPropertyChanged(nameof(HasNoPinnedTasks));
    }

    public void UpdateClockTick()
    {
        var snap = _coordinator.CurrentSnapshot;
        var nowMs = _clock.UtcNowMs;
        UpdateClockDisplay(snap, nowMs);
    }

    private void UpdateClockDisplay(SessionServiceSnapshot snap, long nowMs)
    {
        var running = snap.RunningSession;
        if (running == null)
        {
            ClockText = "00:00:00";
            StartedAtText = string.Empty;
            ShowFourHourReminder = false;
            ShowClockRevertedWarning = false;
            ClockRevertedMessage = string.Empty;
            return;
        }

        StartedAtText = $"Bắt đầu lúc {VietnamTime.FormatDateTimeSeconds(running.StartMs)}";

        if (nowMs < running.StartMs)
        {
            ClockText = "00:00:00";
            ShowClockRevertedWarning = true;
            ClockRevertedMessage = $"Giờ hệ thống đang sớm hơn lúc bắt đầu ({VietnamTime.FormatDateTimeSeconds(running.StartMs)}). Hãy kiểm tra giờ hệ thống trước khi dừng hoặc dùng Sửa giờ dừng.";
            ShowFourHourReminder = false;
            return;
        }

        ShowClockRevertedWarning = false;
        ClockRevertedMessage = string.Empty;

        var elapsedMs = nowMs - running.StartMs;
        ClockText = DurationFormatter.FormatClock(elapsedMs);
        ShowFourHourReminder = elapsedMs >= 4L * VietnamTime.MsPerHour;
        PrimaryTotalText = $"Tổng đã ghi: {DurationFormatter.FormatCompact(snap.GetTaskTotalMs(running.TaskId, nowMs))}";
    }

    public void EnterRestMode()
    {
        if (IsRunning)
            return;
        ShowPostCompleteBanner = false;
        ShowPostStopBanner = false;
        IsRestMode = true;
        _announce("Đã chuyển sang chế độ nghỉ tự do.");
    }

    public void ExitRestMode()
    {
        IsRestMode = false;
        _announce("Đã quay lại màn hình Hôm nay.");
    }

    public async Task AddTaskAsync()
    {
        var res = await _coordinator.CreateTaskAsync(NewTaskTitle, pinImmediately: true);
        if (!res.IsSuccess)
        {
            ValidationError = res.ErrorMessage ?? "Không thể thêm việc.";
            return;
        }

        NewTaskTitle = string.Empty;
        ValidationError = string.Empty;
        ShowPostCompleteBanner = false;
        SetStatus($"Đã thêm và ghim “{res.Value!.Title}”.", isError: false);
        _announce($"Đã thêm việc {res.Value!.Title}.");
    }

    public async Task QuickStartAsync()
    {
        var expected = _coordinator.CurrentSnapshot.RunningSession?.Id;
        var res = await _coordinator.QuickStartAsync(expected);
        if (!res.IsSuccess)
        {
            if (!res.WasIgnoredStaleCommand)
                SetStatus(res.ErrorMessage ?? "Không thể bấm giờ nhanh.", isError: true);
            return;
        }

        ShowPostStopBanner = false;
        ShowPostCompleteBanner = false;
        IsRestMode = false;
        SetStatus("Đang chạy “Việc chưa đặt tên”. Bạn có thể đổi tên bất kỳ lúc nào.", isError: false);
        _triggerStartEffect();
        _announce("Đã bắt đầu bấm giờ nhanh.");
    }

    public async Task StartOrResumePrimaryAsync()
    {
        if (_primaryTask == null)
            return;
        await StartOrSwitchTaskAsync(_primaryTask.Id);
    }

    public async Task StartOrSwitchTaskAsync(string taskId)
    {
        var snap = _coordinator.CurrentSnapshot;
        var expected = snap.RunningSession?.Id;

        if (snap.RunningSession != null && snap.RunningSession.TaskId != taskId)
        {
            var switchRes = await _coordinator.SwitchTaskAsync(taskId, expected);
            if (!switchRes.IsSuccess)
            {
                if (!switchRes.WasIgnoredStaleCommand)
                    SetStatus(switchRes.ErrorMessage ?? "Không thể chuyển việc.", isError: true);
                return;
            }

            ShowPostStopBanner = false;
            ShowPostCompleteBanner = false;
            IsRestMode = false;
            SetStatus($"Đã chuyển sang “{switchRes.Value!.TargetTask.Title}”. Việc trước vẫn còn mở.", isError: false);
            _triggerStartEffect();
            _announce($"Đã chuyển sang việc {switchRes.Value!.TargetTask.Title}.");
            return;
        }

        var startRes = await _coordinator.StartTaskAsync(taskId, expected);
        if (!startRes.IsSuccess)
        {
            if (!startRes.WasIgnoredStaleCommand)
                SetStatus(startRes.ErrorMessage ?? "Không thể bắt đầu.", isError: true);
            return;
        }

        ShowPostStopBanner = false;
        ShowPostCompleteBanner = false;
        IsRestMode = false;
        SetStatus(string.Empty, isError: false);
        _triggerStartEffect();
        var task = _coordinator.CurrentSnapshot.Tasks.FirstOrDefault(t => t.Id == taskId);
        if (task != null)
            _announce($"Đang làm {task.Title}.");
    }

    public async Task StopRunningAsync()
    {
        var running = _coordinator.CurrentSnapshot.RunningSession;
        if (running == null)
            return;

        var res = await _coordinator.StopAsync(running.Id);
        if (!res.IsSuccess)
        {
            if (!res.WasIgnoredStaleCommand)
                SetStatus(res.ErrorMessage ?? "Không thể dừng phiên.", isError: true);
            return;
        }

        var outcome = res.Value!;
        _postStopTaskId = outcome.Task.Id;
        PostStopTitle = outcome.Task.Title;
        PostStopSummary = outcome.DroppedEmptySession
            ? "Đã dừng (phiên rỗng 0 giây không được lưu)"
            : $"Đã lưu {DurationFormatter.FormatCompact(outcome.DurationMs)} · Tổng: {DurationFormatter.FormatCompact(outcome.TaskTotalMs)}";
        PostStopNote = outcome.Task.NextStep;
        ShowPostStopBanner = true;
        ShowPostCompleteBanner = false;
        SetStatus(string.Empty, isError: false);
        _announce(PostStopSummary);
    }

    public async Task CompletePrimaryAsync()
    {
        if (_primaryTask == null)
            return;
        await CompleteSpecificTaskAsync(_primaryTask.Id);
    }

    public async Task CompleteSpecificTaskAsync(string taskId)
    {
        var expected = _coordinator.CurrentSnapshot.RunningSession?.Id;
        var res = await _coordinator.CompleteTaskAsync(taskId, expected);
        if (!res.IsSuccess)
        {
            if (!res.WasIgnoredStaleCommand)
                SetStatus(res.ErrorMessage ?? "Không thể hoàn thành việc.", isError: true);
            return;
        }

        var outcome = res.Value!;
        _triggerCompleteEffect();

        if (outcome.OtherTaskStillRunning)
        {
            // TC-08: do not cover the currently running task with rest prompt
            SetStatus($"Đã xong “{outcome.Task.Title}” ({DurationFormatter.FormatCompact(outcome.TaskTotalMs)}). Đồng hồ hiện tại vẫn đang chạy.", isError: false);
            _announce($"Đã hoàn thành {outcome.Task.Title}.");
            return;
        }

        ShowPostStopBanner = false;
        PostCompleteSummary = $"Đã xong · {DurationFormatter.FormatCompact(outcome.TaskTotalMs)} cho việc này";
        ShowAllPinnedDoneLine = outcome.AllPinnedCompleted;
        ShowPostCompleteBanner = true;
        SetStatus(string.Empty, isError: false);
        _announce(PostCompleteSummary);
    }

    private async Task UnpinTaskAsync(string taskId)
    {
        var res = await _coordinator.SetPinnedAsync(taskId, false);
        if (!res.IsSuccess)
            SetStatus(res.ErrorMessage ?? "Không thể bỏ ghim.", isError: true);
    }

    private async Task EditRunningEndAsync()
    {
        var running = _coordinator.CurrentSnapshot.RunningSession;
        var task = _coordinator.CurrentSnapshot.RunningTask;
        if (running == null || task == null)
            return;

        var saved = await _dialogs.ShowEditRunningEndAsync(task.Title, running.StartMs, running.Id);
        if (saved)
        {
            SetStatus("Đã chốt giờ dừng thành công.", isError: false);
            _announce("Đã chốt giờ dừng.");
        }
    }

    private async Task SavePrimaryNoteAsync()
    {
        if (_primaryTask == null)
            return;
        var res = await _coordinator.UpdateTaskAsync(_primaryTask.Id, _primaryTask.Title, PrimaryNextStep);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể lưu ghi chú.", isError: true);
            return;
        }
        SetStatus("Đã lưu ghi chú “Lần tới làm gì?”.", isError: false);
    }

    private async Task SavePostStopNoteAsync()
    {
        if (string.IsNullOrEmpty(_postStopTaskId))
            return;
        var task = _coordinator.CurrentSnapshot.Tasks.FirstOrDefault(t => t.Id == _postStopTaskId);
        if (task == null)
            return;

        var res = await _coordinator.UpdateTaskAsync(task.Id, task.Title, PostStopNote);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể lưu ghi chú.", isError: true);
            return;
        }

        ShowPostStopBanner = false;
        SetStatus("Đã lưu bước tiếp theo.", isError: false);
    }

    private void SetStatus(string msg, bool isError)
    {
        StatusMessage = msg;
        IsStatusError = isError;
    }
}
