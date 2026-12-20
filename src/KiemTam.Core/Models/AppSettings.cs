using KiemTam.Core.Time;

namespace KiemTam.Core.Models;

public sealed record AppSettings(
    string TimeZone = VietnamTime.TimeZoneId,
    bool ReduceMotion = false)
{
    public static AppSettings Default => new(VietnamTime.TimeZoneId, false);
}
