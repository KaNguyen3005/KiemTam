namespace KiemTam.Core.Time;

public static class DurationFormatter
{
    public static string FormatClock(long durationMs)
    {
        var clampedMs = durationMs < 0 ? 0L : durationMs;
        var totalSeconds = clampedMs / VietnamTime.MsPerSecond;
        var hours = totalSeconds / 3600L;
        var minutes = (totalSeconds % 3600L) / 60L;
        var seconds = totalSeconds % 60L;
        return $"{hours:D2}:{minutes:D2}:{seconds:D2}";
    }

    public static string FormatCompact(long totalMs)
    {
        if (totalMs <= 0)
            return "0 phút";

        if (totalMs < VietnamTime.MsPerMinute)
            return "< 1 phút";

        var totalMinutes = totalMs / VietnamTime.MsPerMinute;
        var hours = totalMinutes / 60L;
        var minutes = totalMinutes % 60L;

        if (hours == 0)
            return $"{minutes} phút";

        return $"{hours} giờ {minutes:D2} phút";
    }

    public static string FormatDetail(long totalMs)
    {
        if (totalMs <= 0)
            return "0 giây";

        var totalSeconds = totalMs / VietnamTime.MsPerSecond;
        if (totalSeconds == 0)
            return "< 1 giây";

        var hours = totalSeconds / 3600L;
        var minutes = (totalSeconds % 3600L) / 60L;
        var seconds = totalSeconds % 60L;

        if (hours > 0)
            return $"{hours} giờ {minutes:D2} phút {seconds:D2} giây";
        if (minutes > 0)
            return seconds > 0 ? $"{minutes} phút {seconds:D2} giây" : $"{minutes} phút";
        return $"{seconds} giây";
    }

    public static int GetHeatmapLevel(long totalMs)
    {
        if (totalMs <= 0)
            return 0;
        if (totalMs < 30L * VietnamTime.MsPerMinute)
            return 1;
        if (totalMs < 60L * VietnamTime.MsPerMinute)
            return 2;
        if (totalMs < 120L * VietnamTime.MsPerMinute)
            return 3;
        return 4;
    }
}
