using System.Windows;
using KiemTam.Core.Clock;
using KiemTam.Core.Services;

namespace KiemTam.App.Views.Dialogs;

public partial class ExitConfirmDialog : Window
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;
    private readonly string _sessionId;
    private long? _capturedConfirmTimestampMs;

    public bool CanExitNow { get; private set; }

    public ExitConfirmDialog(ISessionCoordinator coordinator, IClock clock, string taskTitle, string sessionId)
    {
        InitializeComponent();
        _coordinator = coordinator;
        _clock = clock;
        _sessionId = sessionId;
        TaskInfoText.Text = $"Việc đang chạy: “{taskTitle}”.";
    }

    private async void OnStopAndExitClick(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;
        ErrorText.Text = string.Empty;

        // Capture timestamp at first confirmation click so retries reuse the same timestamp (SRS §05, FR-31)
        _capturedConfirmTimestampMs ??= _clock.UtcNowMs;

        StopAndExitButton.IsEnabled = false;
        try
        {
            var res = await _coordinator.StopAsync(_sessionId, _capturedConfirmTimestampMs);
            if (!res.IsSuccess && !res.WasIgnoredStaleCommand)
            {
                ErrorText.Text = res.ErrorMessage ?? "Không thể lưu phiên. Vui lòng thử lại.";
                ErrorBanner.Visibility = Visibility.Visible;
                StopAndExitButton.Content = "Thử lại dừng và thoát";
                return;
            }

            CanExitNow = true;
            DialogResult = true;
            Close();
        }
        finally
        {
            StopAndExitButton.IsEnabled = true;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        CanExitNow = false;
        DialogResult = false;
        Close();
    }
}
