using System.Collections.ObjectModel;
using KiemTam.Core.Clock;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.ViewModels;

public sealed class TaskBankRow
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string NextStep { get; init; } = string.Empty;
    public bool HasNextStep => !string.IsNullOrWhiteSpace(NextStep);
    public string TotalText { get; init; } = string.Empty;
    public string BadgeText { get; init; } = string.Empty;
    public bool ShowBadge => !string.IsNullOrWhiteSpace(BadgeText);
    public bool IsPinned { get; init; }
    public bool IsOpen { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsArchived { get; init; }
    public bool IsRunning { get; init; }
}

public sealed class TaskBankViewModel : ObservableObject
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;
    private readonly IAppDialogs _dialogs;
    private readonly Action<string> _announce;
    private readonly Action _triggerStartEffect;
    private readonly Action _triggerCompleteEffect;

    private TaskFilterMode _activeFilter = TaskFilterMode.Open;
    private string _searchQuery = string.Empty;
    private string _newTaskTitle = string.Empty;
    private string _validationError = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;

    // Selected task detail panel
    private TaskItem? _selectedTask;
    private bool _hasSelectedTask;
    private string _editTitle = string.Empty;
    private string _editNextStep = string.Empty;
    private string _selectedTotalText = "0 phút";
    private string _selectedStateText = string.Empty;
    private bool _selectedIsOpen;
    private bool _selectedIsCompleted;
    private bool _selectedIsArchived;
    private bool _selectedIsPinned;
    private bool _selectedIsRunning;
    private bool _anyOtherTaskRunning;

    public TaskBankViewModel(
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

        Rows = new ObservableCollection<TaskBankRow>();
        SelectedSessions = new ObservableCollection<SessionDetailRow>();

        AddTaskCommand = new AsyncRelayCommand(AddTaskAsync);
        SetFilterCommand = new RelayCommand(p =>
        {
            if (p is string s && Enum.TryParse<TaskFilterMode>(s, out var mode))
            {
                ActiveFilter = mode;
            }
        });
        SelectTaskCommand = new RelayCommand(p =>
        {
            if (p is string taskId)
                SelectTask(taskId);
        });
        SaveSelectedTaskCommand = new AsyncRelayCommand(SaveSelectedTaskAsync, () => HasSelectedTask);
        TogglePinSelectedCommand = new AsyncRelayCommand(TogglePinSelectedAsync, () => HasSelectedTask && SelectedIsOpen);
        StartOrSwitchSelectedCommand = new AsyncRelayCommand(StartOrSwitchSelectedAsync, () => HasSelectedTask && SelectedIsOpen && !SelectedIsRunning);
        CompleteSelectedCommand = new AsyncRelayCommand(CompleteSelectedAsync, () => HasSelectedTask && SelectedIsOpen);
        ArchiveSelectedCommand = new AsyncRelayCommand(ArchiveSelectedAsync, () => HasSelectedTask && !SelectedIsArchived);
        RestoreSelectedCommand = new AsyncRelayCommand(RestoreSelectedAsync, () => HasSelectedTask && SelectedIsArchived);
        ReopenSelectedCommand = new AsyncRelayCommand(ReopenSelectedAsync, () => HasSelectedTask && SelectedIsCompleted && !SelectedIsArchived);

        EditSessionCommand = new AsyncRelayCommand(async p =>
        {
            if (p is SessionDetailRow row)
                await EditSessionAsync(row);
        });
        DeleteSessionCommand = new AsyncRelayCommand(async p =>
        {
            if (p is SessionDetailRow row)
                await DeleteSessionAsync(row);
        });
    }

    public ObservableCollection<TaskBankRow> Rows { get; }
    public ObservableCollection<SessionDetailRow> SelectedSessions { get; }

    public AsyncRelayCommand AddTaskCommand { get; }
    public RelayCommand SetFilterCommand { get; }
    public RelayCommand SelectTaskCommand { get; }
    public AsyncRelayCommand SaveSelectedTaskCommand { get; }
    public AsyncRelayCommand TogglePinSelectedCommand { get; }
    public AsyncRelayCommand StartOrSwitchSelectedCommand { get; }
    public AsyncRelayCommand CompleteSelectedCommand { get; }
    public AsyncRelayCommand ArchiveSelectedCommand { get; }
    public AsyncRelayCommand RestoreSelectedCommand { get; }
    public AsyncRelayCommand ReopenSelectedCommand { get; }
    public AsyncRelayCommand EditSessionCommand { get; }
    public AsyncRelayCommand DeleteSessionCommand { get; }

    public TaskFilterMode ActiveFilter
    {
        get => _activeFilter;
        set
        {
            if (SetProperty(ref _activeFilter, value))
            {
                OnPropertyChanged(nameof(IsFilterOpen));
                OnPropertyChanged(nameof(IsFilterCompleted));
                OnPropertyChanged(nameof(IsFilterArchived));
                RefreshFromSnapshot(_coordinator.CurrentSnapshot);
            }
        }
    }

    public bool IsFilterOpen => _activeFilter == TaskFilterMode.Open;
    public bool IsFilterCompleted => _activeFilter == TaskFilterMode.Completed;
    public bool IsFilterArchived => _activeFilter == TaskFilterMode.Archived;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
                RefreshFromSnapshot(_coordinator.CurrentSnapshot);
        }
    }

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

    public bool HasSelectedTask
    {
        get => _hasSelectedTask;
        private set
        {
            if (SetProperty(ref _hasSelectedTask, value))
                RaiseDetailCommands();
        }
    }

    public string EditTitle
    {
        get => _editTitle;
        set => SetProperty(ref _editTitle, value);
    }

    public string EditNextStep
    {
        get => _editNextStep;
        set => SetProperty(ref _editNextStep, value);
    }

    public string SelectedTotalText
    {
        get => _selectedTotalText;
        private set => SetProperty(ref _selectedTotalText, value);
    }

    public string SelectedStateText
    {
        get => _selectedStateText;
        private set => SetProperty(ref _selectedStateText, value);
    }

    public bool SelectedIsOpen
    {
        get => _selectedIsOpen;
        private set
        {
            if (SetProperty(ref _selectedIsOpen, value))
                RaiseDetailCommands();
        }
    }

    public bool SelectedIsCompleted
    {
        get => _selectedIsCompleted;
        private set
        {
            if (SetProperty(ref _selectedIsCompleted, value))
                RaiseDetailCommands();
        }
    }

    public bool SelectedIsArchived
    {
        get => _selectedIsArchived;
        private set
        {
            if (SetProperty(ref _selectedIsArchived, value))
                RaiseDetailCommands();
        }
    }

    public bool SelectedIsPinned
    {
        get => _selectedIsPinned;
        private set
        {
            if (SetProperty(ref _selectedIsPinned, value))
                OnPropertyChanged(nameof(PinButtonLabel));
        }
    }

    public string PinButtonLabel => _selectedIsPinned ? "Bỏ ghim" : "Ghim vào Hôm nay";

    public bool SelectedIsRunning
    {
        get => _selectedIsRunning;
        private set
        {
            if (SetProperty(ref _selectedIsRunning, value))
            {
                RaiseDetailCommands();
                OnPropertyChanged(nameof(StartOrSwitchLabel));
            }
        }
    }

    public bool AnyOtherTaskRunning
    {
        get => _anyOtherTaskRunning;
        private set
        {
            if (SetProperty(ref _anyOtherTaskRunning, value))
                OnPropertyChanged(nameof(StartOrSwitchLabel));
        }
    }

    public string StartOrSwitchLabel => _anyOtherTaskRunning ? "Chuyển sang" : "Bắt đầu";

    public void RefreshFromSnapshot(SessionServiceSnapshot snap)
    {
        var nowMs = _clock.UtcNowMs;
        var runningTaskId = snap.RunningSession?.TaskId;

        var filtered = _coordinator.SearchTasks(ActiveFilter, SearchQuery);
        Rows.Clear();
        foreach (var t in filtered)
        {
            var isRun = t.Id == runningTaskId;
            var totalMs = snap.GetTaskTotalMs(t.Id, nowMs);
            var badge = isRun ? "Đang chạy" : (t.IsPinned ? "Đã ghim" : (t.IsArchived ? "Lưu trữ" : (t.IsCompleted ? "Đã xong" : string.Empty)));
            Rows.Add(new TaskBankRow
            {
                Id = t.Id,
                Title = t.Title,
                NextStep = t.NextStep,
                TotalText = DurationFormatter.FormatCompact(totalMs),
                BadgeText = badge,
                IsPinned = t.IsPinned,
                IsOpen = t.IsOpen,
                IsCompleted = t.IsCompleted,
                IsArchived = t.IsArchived,
                IsRunning = isRun
            });
        }

        if (_selectedTask != null)
        {
            var latest = snap.Tasks.FirstOrDefault(t => t.Id == _selectedTask.Id);
            if (latest != null)
                BindSelected(latest, snap, nowMs, preserveEditBuffers: true);
            else
                ClearSelection();
        }
    }

    public void SelectTask(string taskId)
    {
        var snap = _coordinator.CurrentSnapshot;
        var task = snap.Tasks.FirstOrDefault(t => t.Id == taskId);
        if (task == null)
            return;

        StatusMessage = string.Empty;
        BindSelected(task, snap, _clock.UtcNowMs, preserveEditBuffers: false);
    }

    private void BindSelected(TaskItem task, SessionServiceSnapshot snap, long nowMs, bool preserveEditBuffers)
    {
        var changingTask = _selectedTask?.Id != task.Id;
        _selectedTask = task;
        HasSelectedTask = true;

        if (!preserveEditBuffers || changingTask)
        {
            EditTitle = task.Title;
            EditNextStep = task.NextStep;
        }

        SelectedIsOpen = task.IsOpen;
        SelectedIsCompleted = task.IsCompleted;
        SelectedIsArchived = task.IsArchived;
        SelectedIsPinned = task.IsPinned;
        SelectedIsRunning = snap.RunningSession?.TaskId == task.Id;
        AnyOtherTaskRunning = snap.RunningSession != null && !SelectedIsRunning;

        var totalMs = snap.GetTaskTotalMs(task.Id, nowMs);
        SelectedTotalText = $"Tổng thời gian: {DurationFormatter.FormatDetail(totalMs)}";

        SelectedStateText = task.IsArchived
            ? (task.IsCompleted ? "Đã lưu trữ (đã hoàn thành)" : "Đã lưu trữ")
            : (task.IsCompleted ? $"Hoàn thành lúc {VietnamTime.FormatDateTimeSeconds(task.CompletedAt!.Value)}" :
                (SelectedIsRunning ? "Đang chạy đồng hồ" : (task.IsPinned ? "Đang mở · Đã ghim vào Hôm nay" : "Đang mở · Chưa ghim")));

        SelectedSessions.Clear();
        var taskSessions = snap.Sessions
            .Where(s => s.TaskId == task.Id)
            .OrderByDescending(s => s.StartMs)
            .ToArray();

        foreach (var s in taskSessions)
        {
            var date = VietnamTime.FormatDate(VietnamTime.ToVietnamDate(s.StartMs));
            var endText = s.EndMs.HasValue ? VietnamTime.FormatTimeSeconds(s.EndMs.Value) : "đang chạy";
            var durMs = s.GetDurationMs(nowMs);
            SelectedSessions.Add(new SessionDetailRow
            {
                SessionId = s.Id,
                TaskId = task.Id,
                TaskTitle = task.Title,
                RangeText = $"{date} · {VietnamTime.FormatTimeSeconds(s.StartMs)} – {endText}",
                DurationText = s.IsRunning ? $"{DurationFormatter.FormatDetail(durMs)} (đang chạy)" : DurationFormatter.FormatDetail(durMs),
                Record = s
            });
        }
    }

    private void ClearSelection()
    {
        _selectedTask = null;
        HasSelectedTask = false;
        EditTitle = string.Empty;
        EditNextStep = string.Empty;
        SelectedSessions.Clear();
    }

    private async Task AddTaskAsync()
    {
        // FR-01: Adding from Task Bank defaults to unpinned.
        var res = await _coordinator.CreateTaskAsync(NewTaskTitle, pinImmediately: false);
        if (!res.IsSuccess)
        {
            ValidationError = res.ErrorMessage ?? "Không thể thêm việc.";
            return;
        }

        NewTaskTitle = string.Empty;
        ValidationError = string.Empty;
        ActiveFilter = TaskFilterMode.Open;
        SelectTask(res.Value!.Id);
        SetStatus($"Đã thêm “{res.Value!.Title}” vào Kho việc (chưa ghim).", isError: false);
    }

    private async Task SaveSelectedTaskAsync()
    {
        if (_selectedTask == null)
            return;

        var res = await _coordinator.UpdateTaskAsync(_selectedTask.Id, EditTitle, EditNextStep);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể lưu thay đổi.", isError: true);
            return;
        }

        BindSelected(res.Value!, _coordinator.CurrentSnapshot, _clock.UtcNowMs, preserveEditBuffers: false);
        SetStatus("Đã lưu tên và ghi chú.", isError: false);
    }

    private async Task TogglePinSelectedAsync()
    {
        if (_selectedTask == null)
            return;

        var res = await _coordinator.SetPinnedAsync(_selectedTask.Id, !_selectedTask.IsPinned);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể đổi trạng thái ghim.", isError: true);
            return;
        }
        SetStatus(res.Value!.IsPinned ? "Đã ghim vào Hôm nay." : "Đã bỏ ghim.", isError: false);
    }

    private async Task StartOrSwitchSelectedAsync()
    {
        if (_selectedTask == null)
            return;

        var snap = _coordinator.CurrentSnapshot;
        var expected = snap.RunningSession?.Id;

        if (snap.RunningSession != null && snap.RunningSession.TaskId != _selectedTask.Id)
        {
            var sw = await _coordinator.SwitchTaskAsync(_selectedTask.Id, expected);
            if (!sw.IsSuccess)
            {
                if (!sw.WasIgnoredStaleCommand)
                    SetStatus(sw.ErrorMessage ?? "Không thể chuyển việc.", isError: true);
                return;
            }
            _triggerStartEffect();
            SetStatus($"Đã chuyển sang “{sw.Value!.TargetTask.Title}”.", isError: false);
            _announce($"Đã chuyển sang {sw.Value!.TargetTask.Title}.");
            return;
        }

        var st = await _coordinator.StartTaskAsync(_selectedTask.Id, expected);
        if (!st.IsSuccess)
        {
            if (!st.WasIgnoredStaleCommand)
                SetStatus(st.ErrorMessage ?? "Không thể bắt đầu.", isError: true);
            return;
        }
        _triggerStartEffect();
        SetStatus("Đã bắt đầu bấm giờ.", isError: false);
        _announce($"Đã bắt đầu {_selectedTask.Title}.");
    }

    private async Task CompleteSelectedAsync()
    {
        if (_selectedTask == null)
            return;

        var expected = _coordinator.CurrentSnapshot.RunningSession?.Id;
        var res = await _coordinator.CompleteTaskAsync(_selectedTask.Id, expected);
        if (!res.IsSuccess)
        {
            if (!res.WasIgnoredStaleCommand)
                SetStatus(res.ErrorMessage ?? "Không thể hoàn thành việc.", isError: true);
            return;
        }
        _triggerCompleteEffect();
        SetStatus($"Đã hoàn thành “{res.Value!.Task.Title}”.", isError: false);
        _announce($"Đã hoàn thành {res.Value!.Task.Title}.");
    }

    private async Task ArchiveSelectedAsync()
    {
        if (_selectedTask == null)
            return;

        var res = await _coordinator.ArchiveTaskAsync(_selectedTask.Id);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể lưu trữ việc.", isError: true);
            return;
        }
        SetStatus("Đã chuyển việc vào Lưu trữ. Thời gian đã ghi được giữ nguyên.", isError: false);
    }

    private async Task RestoreSelectedAsync()
    {
        if (_selectedTask == null)
            return;

        var res = await _coordinator.RestoreTaskAsync(_selectedTask.Id);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể khôi phục việc.", isError: true);
            return;
        }
        SetStatus("Đã khôi phục việc từ Lưu trữ.", isError: false);
    }

    private async Task ReopenSelectedAsync()
    {
        if (_selectedTask == null)
            return;

        var res = await _coordinator.ReopenTaskAsync(_selectedTask.Id);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể mở lại việc.", isError: true);
            return;
        }
        SetStatus("Đã mở lại việc (chưa ghim). Lịch sử giờ được giữ nguyên.", isError: false);
    }

    private async Task EditSessionAsync(SessionDetailRow row)
    {
        if (row.Record.IsRunning)
        {
            await _dialogs.ShowEditRunningEndAsync(row.TaskTitle, row.Record.StartMs, row.SessionId);
        }
        else
        {
            await _dialogs.ShowEditClosedSessionAsync(row.TaskTitle, row.Record);
        }
    }

    private async Task DeleteSessionAsync(SessionDetailRow row)
    {
        if (row.Record.IsRunning)
        {
            SetStatus("Hãy bấm Dừng trước khi xóa phiên đang chạy.", isError: true);
            return;
        }

        var confirmed = await _dialogs.ShowDeleteSessionConfirmAsync(row.TaskTitle, row.Record);
        if (!confirmed)
            return;

        var res = await _coordinator.DeleteClosedSessionAsync(row.SessionId);
        if (!res.IsSuccess)
        {
            SetStatus(res.ErrorMessage ?? "Không thể xóa phiên.", isError: true);
            return;
        }
        SetStatus("Đã xóa phiên đã chọn và cập nhật lại tổng thời gian.", isError: false);
    }

    private void RaiseDetailCommands()
    {
        SaveSelectedTaskCommand.RaiseCanExecuteChanged();
        TogglePinSelectedCommand.RaiseCanExecuteChanged();
        StartOrSwitchSelectedCommand.RaiseCanExecuteChanged();
        CompleteSelectedCommand.RaiseCanExecuteChanged();
        ArchiveSelectedCommand.RaiseCanExecuteChanged();
        RestoreSelectedCommand.RaiseCanExecuteChanged();
        ReopenSelectedCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(string msg, bool isError)
    {
        StatusMessage = msg;
        IsStatusError = isError;
    }
}
