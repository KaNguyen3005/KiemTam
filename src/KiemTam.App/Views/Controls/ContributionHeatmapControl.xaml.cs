using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.Views.Controls;

public partial class ContributionHeatmapControl : UserControl
{
    private const double CellSize = 13;
    private const double CellGap = 3;
    private const double Step = CellSize + CellGap;

    private ContributionCalendar? _calendar;
    private DateOnly _selectedDate;

    public event EventHandler<DateOnly>? DateSelected;

    public ContributionHeatmapControl()
    {
        InitializeComponent();
        Loaded += (_, _) => ScrollToLatestWeek();
    }

    public void Render(ContributionCalendar calendar, DateOnly selectedDate)
    {
        _calendar = calendar;
        _selectedDate = selectedDate;

        HeatmapCanvas.Children.Clear();
        HeatmapCanvas.Width = calendar.WeekCount * Step + 4;
        HeatmapCanvas.Height = 7 * Step + 2;

        var heatBrushes = new[]
        {
            (Brush)FindResource("BrushHeat0"),
            (Brush)FindResource("BrushHeat1"),
            (Brush)FindResource("BrushHeat2"),
            (Brush)FindResource("BrushHeat3"),
            (Brush)FindResource("BrushHeat4")
        };
        var jadeBrush = (Brush)FindResource("BrushJade");
        var goldBrush = (Brush)FindResource("BrushGold");
        var focusStyle = (Style)FindResource("KiemTamFocusVisual");

        foreach (var cell in calendar.Cells)
        {
            var x = cell.WeekColumnIndex * Step + 1;
            var y = cell.DayRowIndex * Step + 1;

            if (cell.IsFuture)
            {
                // FR-20: future days remain blank and non-selectable
                var blank = new Border
                {
                    Width = CellSize,
                    Height = CellSize,
                    CornerRadius = new CornerRadius(2.5),
                    Background = Brushes.Transparent,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(blank, x);
                Canvas.SetTop(blank, y);
                HeatmapCanvas.Children.Add(blank);
                continue;
            }

            var btn = new Button
            {
                Width = CellSize,
                Height = CellSize,
                Cursor = Cursors.Hand,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                FocusVisualStyle = focusStyle,
                Tag = cell.Date
            };

            var label = $"{VietnamTime.FormatDate(cell.Date)}: {DurationFormatter.FormatCompact(cell.TotalMs)}, {cell.CompletedCount} việc xong";
            btn.ToolTip = label;
            AutomationProperties.SetName(btn, label);

            var grid = new Grid { Width = CellSize, Height = CellSize };
            var isSelected = cell.Date == selectedDate;

            var border = new Border
            {
                Width = CellSize,
                Height = CellSize,
                CornerRadius = new CornerRadius(2.5),
                Background = heatBrushes[Math.Clamp(cell.Level, 0, 4)],
                BorderBrush = isSelected ? goldBrush : (cell.IsToday ? jadeBrush : Brushes.Transparent),
                BorderThickness = new Thickness(isSelected ? 1.8 : (cell.IsToday ? 1.4 : 0))
            };
            grid.Children.Add(border);

            if (cell.HasCompletedTasks)
            {
                // Independent completion dot (SRS §06)
                var dot = new Ellipse
                {
                    Width = 4,
                    Height = 4,
                    Fill = goldBrush,
                    Stroke = new SolidColorBrush(Color.FromRgb(8, 24, 35)),
                    StrokeThickness = 0.6,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 1.5, 1.5, 0)
                };
                grid.Children.Add(dot);
            }

            btn.Content = grid;
            btn.Template = BuildCleanButtonTemplate();
            btn.Click += (_, _) =>
            {
                if (btn.Tag is DateOnly d)
                    DateSelected?.Invoke(this, d);
            };

            Canvas.SetLeft(btn, x);
            Canvas.SetTop(btn, y);
            HeatmapCanvas.Children.Add(btn);
        }

        ScrollToLatestWeek();
    }

    public void ScrollToLatestWeek()
    {
        if (HeatmapScrollViewer == null)
            return;
        Dispatcher.BeginInvoke(() => HeatmapScrollViewer.ScrollToRightEnd(),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static ControlTemplate BuildCleanButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        template.VisualTree = presenter;
        return template;
    }
}
