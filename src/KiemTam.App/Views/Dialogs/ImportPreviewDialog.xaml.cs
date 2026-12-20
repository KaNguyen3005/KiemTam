using System.Windows;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.Views.Dialogs;

public partial class ImportPreviewDialog : Window
{
    private readonly Func<Task<bool>> _saveCurrentFirst;

    public bool Confirmed { get; private set; }

    public ImportPreviewDialog(BackupPreview preview, Func<Task<bool>> saveCurrentFirst)
    {
        InitializeComponent();
        _saveCurrentFirst = saveCurrentFirst;

        CountsText.Text = $"{preview.TaskCount} việc · {preview.SessionCount} phiên đã đóng";
        if (preview.EarliestDate.HasValue && preview.LatestDate.HasValue)
        {
            DateRangeText.Text = $"Khoảng ngày: {VietnamTime.FormatDate(preview.EarliestDate.Value)} – {VietnamTime.FormatDate(preview.LatestDate.Value)}";
        }
        else
        {
            DateRangeText.Text = "Khoảng ngày: Bản sao trống (không có phiên hoặc việc).";
        }
    }

    private async void OnSaveCurrentFirstClick(object sender, RoutedEventArgs e)
    {
        SaveCurrentButton.IsEnabled = false;
        try
        {
            var saved = await _saveCurrentFirst();
            BackupStatusText.Text = saved
                ? "Đã lưu bản sao hiện tại. Bạn có thể bấm Khôi phục."
                : "Chưa lưu bản sao hiện tại.";
            BackupStatusText.Visibility = Visibility.Visible;
        }
        finally
        {
            SaveCurrentButton.IsEnabled = true;
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        DialogResult = false;
        Close();
    }
}
