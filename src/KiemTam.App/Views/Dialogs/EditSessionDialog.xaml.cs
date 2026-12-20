using System.Windows;
using KiemTam.Core.Clock;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.Views.Dialogs;

public partial class EditSessionDialog : Window
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;
    private readonly string _sessionId;
    private readonly bool _isRunningMode;
    private readonly long _originalStartMs;
    private readonly long? _originalEndMs;
    private readonly string _originalStartFormatted;
    private readonly string _originalEndFormatted;

    public bool DidSave { get; private set; }

    public EditSessionDialog(
        ISessionCoordinator coordinator,
        IClock clock,
        string taskTitle,
        string sessionId,
        long startMs,
        long? endMs,
        bool isRunningMode)
    {
        InitializeComponent();

        _coordinator = coordinator;
        _clock = clock;
        _sessionId = sessionId;
        _isRunningMode = isRunningMode;
        _originalStartMs = startMs;
        _originalEndMs = endMs;

        _originalStartFormatted = VietnamTime.FormatDateTimeInput(startMs);
        var defaultEndMs = endMs ?? Math.Max(startMs + VietnamTime.MsPerSecond, clock.UtcNowMs);
        _originalEndFormatted = VietnamTime.FormatDateTimeInput(defaultEndMs);

        DialogTitleText.Text = isRunningMode ? "Sửa giờ dừng phiên đang chạy" : "Sửa thời gian phiên";
        TaskNameText.Text = taskTitle;

        StartInput.Text = _originalStartFormatted;
        StartInput.IsEnabled = !isRunningMode;
        EndInput.Text = _originalEndFormatted;
        SaveButton.Content = isRunningMode ? "Chốt giờ dừng" : "Lưu thay đổi";

        var beforeMs = isRunningMode ? Math.Max(0, clock.UtcNowMs - startMs) : Math.Max(0, (endMs ?? startMs) - startMs);
        BeforeDurationText.Text = $"Trước khi sửa: {DurationFormatter.FormatDetail(beforeMs)}";
        UpdateAfterPreview();
    }

    private void OnInputChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!IsLoaded)
            return;
        ClearError();
        UpdateAfterPreview();
    }

    private void UpdateAfterPreview()
    {
        if (TryResolveTimestamps(out var newStartMs, out var newEndMs, out var _))
        {
            if (newEndMs > newStartMs)
            {
                AfterDurationText.Text = $"Sau khi sửa: {DurationFormatter.FormatDetail(newEndMs - newStartMs)}";
                return;
            }
        }
        AfterDurationText.Text = "Sau khi sửa: —";
    }

    private bool TryResolveTimestamps(out long newStartMs, out long newEndMs, out string error)
    {
        newStartMs = _originalStartMs;
        newEndMs = _originalEndMs ?? _clock.UtcNowMs;
        error = string.Empty;

        // Preserve exact original milliseconds if text is unchanged (SRS §05)
        if (!_isRunningMode)
        {
            if (string.Equals(StartInput.Text.Trim(), _originalStartFormatted, StringComparison.Ordinal))
            {
                newStartMs = _originalStartMs;
            }
            else if (VietnamTime.TryParseDateTimeInput(StartInput.Text, out var parsedStart))
            {
                newStartMs = VietnamTime.ToUnixMs(parsedStart);
            }
            else
            {
                error = "Giờ bắt đầu không đúng định dạng (dd/MM/yyyy HH:mm:ss).";
                return false;
            }
        }

        if (!_isRunningMode && _originalEndMs.HasValue && string.Equals(EndInput.Text.Trim(), _originalEndFormatted, StringComparison.Ordinal))
        {
            newEndMs = _originalEndMs.Value;
        }
        else if (VietnamTime.TryParseDateTimeInput(EndInput.Text, out var parsedEnd))
        {
            newEndMs = VietnamTime.ToUnixMs(parsedEnd);
        }
        else
        {
            error = "Giờ kết thúc không đúng định dạng (dd/MM/yyyy HH:mm:ss).";
            return false;
        }

        return true;
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ClearError();

        if (!TryResolveTimestamps(out var newStartMs, out var newEndMs, out var parseErr))
        {
            ShowError(parseErr);
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            if (_isRunningMode)
            {
                var res = await _coordinator.CloseRunningSessionAtAsync(_sessionId, newEndMs);
                if (!res.IsSuccess)
                {
                    ShowError(res.ErrorMessage ?? "Không thể chốt giờ dừng.");
                    return;
                }
            }
            else
            {
                var res = await _coordinator.EditClosedSessionAsync(
                    _sessionId,
                    _originalStartMs,
                    _originalEndMs!.Value,
                    newStartMs,
                    newEndMs);

                if (!res.IsSuccess)
                {
                    ShowError(res.ErrorMessage ?? "Không thể cập nhật phiên.");
                    return;
                }
            }

            DidSave = true;
            DialogResult = true;
            Close();
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DidSave = false;
        DialogResult = false;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }

    private void ClearError()
    {
        ErrorText.Text = string.Empty;
        ErrorBanner.Visibility = Visibility.Collapsed;
    }
}
