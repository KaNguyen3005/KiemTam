using System.Windows;
using KiemTam.Core.Models;
using KiemTam.Core.Time;

namespace KiemTam.App.Views.Dialogs;

public partial class DeleteSessionDialog : Window
{
    public bool Confirmed { get; private set; }

    public DeleteSessionDialog(string taskTitle, SessionRecord session)
    {
        InitializeComponent();
        TaskTitleText.Text = taskTitle;
        var date = VietnamTime.FormatDate(VietnamTime.ToVietnamDate(session.StartMs));
        var endText = session.EndMs.HasValue ? VietnamTime.FormatTimeSeconds(session.EndMs.Value) : "đang chạy";
        DateRangeText.Text = $"Ngày {date} · {VietnamTime.FormatTimeSeconds(session.StartMs)} – {endText}";
        var durMs = session.EndMs.HasValue ? Math.Max(0, session.EndMs.Value - session.StartMs) : 0;
        DurationText.Text = $"Thời lượng: {DurationFormatter.FormatDetail(durMs)}";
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
