using System.Windows.Controls;
using KiemTam.App.ViewModels;

namespace KiemTam.App.Views.Pages;

public partial class JournalView : UserControl
{
    private JournalViewModel? _vm;

    public JournalView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        HeatmapControl.DateSelected += (_, date) => _vm?.SelectDate(date);
    }

    private void OnDataContextChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        if (_vm != null)
            _vm.CalendarUpdated -= OnCalendarUpdated;

        _vm = e.NewValue as JournalViewModel;
        if (_vm != null)
        {
            _vm.CalendarUpdated += OnCalendarUpdated;
            if (_vm.Calendar != null)
                HeatmapControl.Render(_vm.Calendar, _vm.SelectedDate);
        }
    }

    private void OnCalendarUpdated(object? sender, KiemTam.Core.Services.ContributionCalendar calendar)
    {
        if (_vm == null)
            return;
        HeatmapControl.Render(calendar, _vm.SelectedDate);
    }
}
