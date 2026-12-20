namespace KiemTam.Core.Models;

public sealed record WindowPlacement(
    double Left,
    double Top,
    double Width,
    double Height,
    bool IsMaximized,
    bool HasSeenTrayCloseHint)
{
    public static WindowPlacement Default => new(double.NaN, double.NaN, 1280, 800, false, false);
}
