using System.Diagnostics;
using System.IO;
using KiemTam.App.Infrastructure;
using KiemTam.Core.Clock;
using KiemTam.Core.Data;
using KiemTam.Core.Services;

namespace KiemTam.App.ViewModels;

public interface IFilePickerService
{
    string? PickSaveJsonPath(string defaultFileName);
    string? PickOpenJsonPath();
    Task<bool> ShowImportPreviewAsync(BackupPreview preview, Func<Task<bool>> saveCurrentFirst);
}

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;
    private readonly KiemTamPaths _paths;
    private readonly BackupService _backupService;
    private readonly IFilePickerService _filePicker;
    private readonly Action _requestExit;
    private readonly IAppUpdateService _updateService;
    private readonly Action _requestExitForUpdate;

    private bool _reduceMotion;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;
    private bool _suppressSave;

    private AppUpdateInfo? _availableUpdate;
    private string _updateStatusText = "Ứng dụng chạy hoàn toàn ngoại tuyến. Khi có mạng, bạn có thể kiểm tra bản mới tại đây.";
    private bool _isCheckingUpdate;
    private bool _isDownloadingUpdate;
    private int _updateDownloadPercent;
    private bool _updateBannerDismissed;

    public SettingsViewModel(
        ISessionCoordinator coordinator,
        IClock clock,
        KiemTamPaths paths,
        BackupService backupService,
        IFilePickerService filePicker,
        Action requestExit,
        IAppUpdateService? updateService = null,
        Action? requestExitForUpdate = null)
    {
        _coordinator = coordinator;
        _clock = clock;
        _paths = paths;
        _backupService = backupService;
        _filePicker = filePicker;
        _requestExit = requestExit;
        _updateService = updateService ?? new AppUpdateService(paths);
        _requestExitForUpdate = requestExitForUpdate ?? requestExit;

        DataDirectoryPath = paths.DataDirectory;
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        ExportBackupCommand = new AsyncRelayCommand(ExportBackupAsync);
        ImportBackupCommand = new AsyncRelayCommand(ImportBackupAsync);
        ExitAppCommand = new RelayCommand(_requestExit);
        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesManualAsync, () => !IsCheckingUpdate && !IsDownloadingUpdate);
        InstallUpdateCommand = new AsyncRelayCommand(InstallUpdateAsync, () => HasAvailableUpdate && !IsDownloadingUpdate);
        DismissUpdateBannerCommand = new RelayCommand(() =>
        {
            _updateBannerDismissed = true;
            OnPropertyChanged(nameof(ShowUpdateBanner));
        });
    }

    public string DataDirectoryPath { get; }
    public string AppVersionText => $"Phiên bản {_updateService.CurrentVersion} · Múi giờ Asia/Ho_Chi_Minh (UTC+7)";

    public RelayCommand OpenDataFolderCommand { get; }
    public AsyncRelayCommand ExportBackupCommand { get; }
    public AsyncRelayCommand ImportBackupCommand { get; }
    public RelayCommand ExitAppCommand { get; }
    public AsyncRelayCommand CheckForUpdatesCommand { get; }
    public AsyncRelayCommand InstallUpdateCommand { get; }
    public RelayCommand DismissUpdateBannerCommand { get; }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    public bool IsCheckingUpdate
    {
        get => _isCheckingUpdate;
        private set
        {
            if (SetProperty(ref _isCheckingUpdate, value))
                CheckForUpdatesCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsDownloadingUpdate
    {
        get => _isDownloadingUpdate;
        private set
        {
            if (SetProperty(ref _isDownloadingUpdate, value))
            {
                CheckForUpdatesCommand.RaiseCanExecuteChanged();
                InstallUpdateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int UpdateDownloadPercent
    {
        get => _updateDownloadPercent;
        private set => SetProperty(ref _updateDownloadPercent, value);
    }

    public bool HasAvailableUpdate => _availableUpdate is { IsUpdateAvailable: true };

    public string AvailableUpdateVersion => _availableUpdate?.LatestVersion ?? string.Empty;

    public string UpdateBannerText => HasAvailableUpdate
        ? $"Có phiên bản Kiếm Tâm {AvailableUpdateVersion} mới — dữ liệu cá nhân được giữ nguyên khi cập nhật."
        : string.Empty;

    public bool ShowUpdateBanner => HasAvailableUpdate && !_updateBannerDismissed;

    public bool ReduceMotion
    {
        get => _reduceMotion;
        set
        {
            if (SetProperty(ref _reduceMotion, value) && !_suppressSave)
            {
                _ = SaveReduceMotionAsync(value);
            }
        }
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

    public void RefreshFromSnapshot()
    {
        _suppressSave = true;
        try
        {
            ReduceMotion = _coordinator.CurrentSnapshot.Settings.ReduceMotion;
        }
        finally
        {
            _suppressSave = false;
        }
    }

    private async Task SaveReduceMotionAsync(bool value)
    {
        var res = await _coordinator.SetReduceMotionAsync(value);
        if (!res.IsSuccess)
            SetStatus(res.ErrorMessage ?? "Không thể lưu cài đặt.", isError: true);
        else
            SetStatus(value ? "Đã bật chế độ Giảm chuyển động." : "Đã tắt chế độ Giảm chuyển động.", isError: false);
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(_paths.DataDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _paths.DataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            SetStatus($"Không thể mở thư mục dữ liệu: {ex.Message}", isError: true);
        }
    }

    private async Task ExportBackupAsync()
    {
        var snap = _coordinator.CurrentSnapshot;
        if (snap.RunningSession != null)
        {
            SetStatus("Đang có phiên bấm giờ chạy. Vui lòng bấm Dừng trước khi xuất bản sao dữ liệu.", isError: true);
            return;
        }

        var defaultName = $"kiem-tam-backup-{DateTime.Now:yyyyMMdd-HHmm}.json";
        var path = _filePicker.PickSaveJsonPath(defaultName);
        if (string.IsNullOrEmpty(path))
            return; // Cancel does not modify anything

        var res = await Task.Run(() => _backupService.ExportToFile(path, snap, _clock.UtcNowMs));
        if (!res.IsSuccess)
            SetStatus(res.ErrorMessage ?? "Không thể xuất bản sao.", isError: true);
        else
            SetStatus($"Đã xuất bản sao JSON thành công tới {path}.", isError: false);
    }

    private async Task ImportBackupAsync()
    {
        var snap = _coordinator.CurrentSnapshot;
        if (snap.RunningSession != null)
        {
            SetStatus("Đang có phiên bấm giờ chạy. Vui lòng bấm Dừng trước khi khôi phục dữ liệu.", isError: true);
            return;
        }

        var path = _filePicker.PickOpenJsonPath();
        if (string.IsNullOrEmpty(path))
            return;

        var preview = await Task.Run(() => _backupService.ValidateFile(path, _clock.UtcNowMs));
        if (!preview.IsValid || preview.Payload == null)
        {
            var reason = preview.Errors.Count > 0
                ? string.Join("\n• ", preview.Errors)
                : "Tệp bản sao không hợp lệ.";
            SetStatus($"Không thể nhập bản sao:\n• {reason}", isError: true);
            return;
        }

        var confirmed = await _filePicker.ShowImportPreviewAsync(preview, () =>
        {
            var currentSnap = _coordinator.CurrentSnapshot;
            if (currentSnap.RunningSession != null)
                return Task.FromResult(false);
            var savePath = _filePicker.PickSaveJsonPath($"kiem-tam-truoc-khoi-phuc-{DateTime.Now:yyyyMMdd-HHmm}.json");
            if (string.IsNullOrEmpty(savePath))
                return Task.FromResult(false);
            var saveRes = _backupService.ExportToFile(savePath, currentSnap, _clock.UtcNowMs);
            return Task.FromResult(saveRes.IsSuccess);
        });

        if (!confirmed)
        {
            SetStatus("Đã hủy khôi phục. Dữ liệu hiện tại được giữ nguyên.", isError: false);
            return;
        }

        var p = preview.Payload;
        var restoreRes = await _coordinator.RestoreFromBackupAsync(p.Tasks, p.Sessions, p.Settings);
        if (!restoreRes.IsSuccess)
        {
            SetStatus(restoreRes.ErrorMessage ?? "Không thể khôi phục bản sao. Dữ liệu cũ vẫn nguyên vẹn.", isError: true);
            return;
        }

        SetStatus($"Đã khôi phục thành công {preview.TaskCount} việc và {preview.SessionCount} phiên.", isError: false);
    }

    public async Task CheckForUpdatesSilentlyAsync(CancellationToken ct = default)
    {
        if (IsCheckingUpdate || IsDownloadingUpdate)
            return;

        try
        {
            var res = await _updateService.CheckForUpdatesAsync(ct);
            if (!res.IsSuccess || res.Info == null || !res.Info.IsUpdateAvailable)
                return;

            ApplyAvailableUpdate(res.Info);
        }
        catch
        {
            // Offline-first: never surface background network errors.
        }
    }

    public async Task CheckForUpdatesManualAsync()
    {
        if (IsCheckingUpdate || IsDownloadingUpdate)
            return;

        IsCheckingUpdate = true;
        UpdateStatusText = "Đang kiểm tra phiên bản mới từ GitHub Releases...";
        try
        {
            var res = await _updateService.CheckForUpdatesAsync();
            if (!res.IsSuccess || res.Info == null)
            {
                UpdateStatusText = res.ErrorMessage ?? "Không thể kiểm tra cập nhật lúc này.";
                SetStatus(UpdateStatusText, isError: true);
                return;
            }

            if (res.Info.IsUpdateAvailable)
            {
                ApplyAvailableUpdate(res.Info);
                SetStatus(UpdateStatusText, isError: false);
            }
            else
            {
                _availableUpdate = null;
                NotifyUpdateProperties();
                UpdateStatusText = $"Bạn đang dùng phiên bản mới nhất ({_updateService.CurrentVersion}).";
                SetStatus(UpdateStatusText, isError: false);
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    public async Task InstallUpdateAsync()
    {
        if (_availableUpdate is not { IsUpdateAvailable: true } info || IsDownloadingUpdate)
            return;

        if (_coordinator.CurrentSnapshot.RunningSession != null)
        {
            var msg = "Đang có phiên bấm giờ chạy. Vui lòng bấm Dừng trước khi cập nhật Kiếm Tâm.";
            UpdateStatusText = msg;
            SetStatus(msg, isError: true);
            return;
        }

        IsDownloadingUpdate = true;
        UpdateDownloadPercent = 0;
        UpdateStatusText = $"Đang tải Kiếm Tâm {info.LatestVersion}... 0%";

        try
        {
            var progress = new Progress<int>(pct =>
            {
                UpdateDownloadPercent = pct;
                UpdateStatusText = pct < 100
                    ? $"Đang tải Kiếm Tâm {info.LatestVersion}... {pct}%"
                    : $"Đang xác thực tệp cài đặt Kiếm Tâm {info.LatestVersion}...";
            });

            var dl = await _updateService.DownloadAndVerifyAsync(info, progress);
            if (!dl.IsSuccess || string.IsNullOrWhiteSpace(dl.InstallerPath))
            {
                var err = dl.ErrorMessage ?? "Không thể tải bản cập nhật.";
                UpdateStatusText = err;
                SetStatus(err, isError: true);
                return;
            }

            UpdateStatusText = $"Đang cài đặt Kiếm Tâm {info.LatestVersion} và tự mở lại...";
            _updateService.LaunchInstaller(dl.InstallerPath);
            _requestExitForUpdate();
        }
        catch (Exception ex)
        {
            var err = $"Không thể khởi chạy bộ cài cập nhật: {ex.Message}";
            UpdateStatusText = err;
            SetStatus(err, isError: true);
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    private void ApplyAvailableUpdate(AppUpdateInfo info)
    {
        _availableUpdate = info;
        _updateBannerDismissed = false;
        var sizePart = info.InstallerSizeBytes is > 0
            ? $" ({info.InstallerSizeBytes.Value / (1024.0 * 1024.0):0.0} MB)"
            : string.Empty;
        UpdateStatusText = $"Có phiên bản mới {info.LatestVersion}{sizePart}. Bấm Cập nhật ngay để tự tải và cài đè (giữ nguyên dữ liệu).";
        NotifyUpdateProperties();
    }

    private void NotifyUpdateProperties()
    {
        OnPropertyChanged(nameof(HasAvailableUpdate));
        OnPropertyChanged(nameof(AvailableUpdateVersion));
        OnPropertyChanged(nameof(UpdateBannerText));
        OnPropertyChanged(nameof(ShowUpdateBanner));
        InstallUpdateCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(string msg, bool isError)
    {
        StatusMessage = msg;
        IsStatusError = isError;
    }
}
