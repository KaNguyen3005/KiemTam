using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using KiemTam.Core.Models;

namespace KiemTam.App.Infrastructure;

public static class WindowPlacementService
{
    public const double MinWidthDip = 720;
    public const double MinHeightDip = 480;
    public const double DefaultWidthDip = 1280;
    public const double DefaultHeightDip = 800;

    public static Rect ResolveVisibleBounds(
        WindowPlacement saved,
        IReadOnlyList<Rect> screenWorkAreas,
        Rect primaryWorkArea)
    {
        var width = double.IsNaN(saved.Width) || saved.Width < MinWidthDip ? DefaultWidthDip : saved.Width;
        var height = double.IsNaN(saved.Height) || saved.Height < MinHeightDip ? DefaultHeightDip : saved.Height;

        width = Math.Min(width, Math.Max(MinWidthDip, primaryWorkArea.Width));
        height = Math.Min(height, Math.Max(MinHeightDip, primaryWorkArea.Height));

        if (double.IsNaN(saved.Left) || double.IsNaN(saved.Top) || screenWorkAreas.Count == 0)
        {
            return CenterOn(primaryWorkArea, width, height);
        }

        var candidate = new Rect(saved.Left, saved.Top, width, height);
        const double minVisibleEdge = 80;

        foreach (var area in screenWorkAreas)
        {
            var intersection = Rect.Intersect(candidate, area);
            if (!intersection.IsEmpty && intersection.Width >= minVisibleEdge && intersection.Height >= minVisibleEdge)
            {
                // Clamp slightly if partially off-screen horizontally/vertically
                var adjustedWidth = Math.Min(width, Math.Max(MinWidthDip, area.Width));
                var adjustedHeight = Math.Min(height, Math.Max(MinHeightDip, area.Height));
                var left = Math.Clamp(candidate.Left, area.Left, Math.Max(area.Left, area.Right - adjustedWidth));
                var top = Math.Clamp(candidate.Top, area.Top, Math.Max(area.Top, area.Bottom - adjustedHeight));
                return new Rect(left, top, adjustedWidth, adjustedHeight);
            }
        }

        // Old monitor disconnected -> bring window back to primary visible work area (FR-23, TC-19)
        return CenterOn(primaryWorkArea, width, height);
    }

    public static void ApplyToWindow(Window window, WindowPlacement saved)
    {
        var (areas, primary) = GetScreenWorkAreasDip(window);
        var bounds = ResolveVisibleBounds(saved, areas, primary);

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = bounds.Left;
        window.Top = bounds.Top;
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        window.WindowState = saved.IsMaximized ? WindowState.Maximized : WindowState.Normal;
    }

    public static WindowPlacement CaptureFromWindow(Window window, bool hasSeenTrayCloseHint)
    {
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.Width, window.Height)
            : window.RestoreBounds;

        var width = double.IsNaN(bounds.Width) || bounds.Width < MinWidthDip ? DefaultWidthDip : bounds.Width;
        var height = double.IsNaN(bounds.Height) || bounds.Height < MinHeightDip ? DefaultHeightDip : bounds.Height;

        return new WindowPlacement(
            Left: bounds.Left,
            Top: bounds.Top,
            Width: width,
            Height: height,
            IsMaximized: window.WindowState == WindowState.Maximized,
            HasSeenTrayCloseHint: hasSeenTrayCloseHint);
    }

    private static Rect CenterOn(Rect area, double width, double height)
    {
        var left = area.Left + Math.Max(0, (area.Width - width) / 2.0);
        var top = area.Top + Math.Max(0, (area.Height - height) / 2.0);
        return new Rect(left, top, width, height);
    }

    private static (IReadOnlyList<Rect> Areas, Rect Primary) GetScreenWorkAreasDip(Window window)
    {
        double scaleX = 1.0;
        double scaleY = 1.0;

        try
        {
            var source = PresentationSource.FromVisual(window);
            if (source?.CompositionTarget != null)
            {
                scaleX = source.CompositionTarget.TransformToDevice.M11;
                scaleY = source.CompositionTarget.TransformToDevice.M22;
            }
            else
            {
                var dpi = VisualTreeHelper.GetDpi(window);
                scaleX = dpi.DpiScaleX;
                scaleY = dpi.DpiScaleY;
            }
        }
        catch
        {
            scaleX = 1.0;
            scaleY = 1.0;
        }

        if (scaleX <= 0) scaleX = 1.0;
        if (scaleY <= 0) scaleY = 1.0;

        var list = new List<Rect>();
        Rect primary = SystemParameters.WorkArea;

        foreach (var screen in Screen.AllScreens)
        {
            var wa = screen.WorkingArea;
            var rectDip = new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
            list.Add(rectDip);
            if (screen.Primary)
                primary = rectDip;
        }

        return (list, primary);
    }
}
