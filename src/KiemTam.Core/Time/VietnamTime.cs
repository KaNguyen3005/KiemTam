using System.Globalization;

namespace KiemTam.Core.Time;

public static class VietnamTime
{
    public const string TimeZoneId = "Asia/Ho_Chi_Minh";
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);
    public const long MsPerSecond = 1_000L;
    public const long MsPerMinute = 60_000L;
    public const long MsPerHour = 3_600_000L;
    public const long MsPerDay = 86_400_000L;

    public static DateTimeOffset ToVietnamDateTimeOffset(long unixMs)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(unixMs).ToOffset(Offset);
    }

    public static DateOnly ToVietnamDate(long unixMs)
    {
        var dto = ToVietnamDateTimeOffset(unixMs);
        return new DateOnly(dto.Year, dto.Month, dto.Day);
    }

    public static (long StartMs, long EndMs) GetDayBoundsMs(DateOnly date)
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, Offset);
        var startMs = start.ToUnixTimeMilliseconds();
        return (startMs, startMs + MsPerDay);
    }

    public static long ToUnixMs(DateOnly date, int hour, int minute, int second, int millisecond = 0)
    {
        var dto = new DateTimeOffset(date.Year, date.Month, date.Day, hour, minute, second, millisecond, Offset);
        return dto.ToUnixTimeMilliseconds();
    }

    public static long ToUnixMs(DateTime localDateTime)
    {
        var dto = new DateTimeOffset(
            localDateTime.Year,
            localDateTime.Month,
            localDateTime.Day,
            localDateTime.Hour,
            localDateTime.Minute,
            localDateTime.Second,
            localDateTime.Millisecond,
            Offset);
        return dto.ToUnixTimeMilliseconds();
    }

    public static string FormatDateTimeSeconds(long unixMs)
    {
        return ToVietnamDateTimeOffset(unixMs).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
    }

    public static string FormatTimeSeconds(long unixMs)
    {
        return ToVietnamDateTimeOffset(unixMs).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }

    public static string FormatTimeMinutes(long unixMs)
    {
        return ToVietnamDateTimeOffset(unixMs).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public static string FormatDate(DateOnly date)
    {
        return date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    public static string FormatDateTimeInput(long unixMs)
    {
        return ToVietnamDateTimeOffset(unixMs).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
    }

    public static bool TryParseDateTimeInput(string? text, out DateTime parsedLocal)
    {
        parsedLocal = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        string[] formats =
        [
            "dd/MM/yyyy HH:mm:ss",
            "d/M/yyyy HH:mm:ss",
            "dd/MM/yyyy H:mm:ss",
            "d/M/yyyy H:mm:ss",
            "yyyy-MM-dd HH:mm:ss",
            "dd/MM/yyyy HH:mm",
            "d/M/yyyy HH:mm",
            "yyyy-MM-dd HH:mm"
        ];

        return DateTime.TryParseExact(
            trimmed,
            formats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsedLocal);
    }

    public static long TruncateToSeconds(long unixMs)
    {
        var rem = unixMs % MsPerSecond;
        return rem >= 0 ? unixMs - rem : unixMs - rem - MsPerSecond;
    }

    public static int DayOfWeekMondayIndex(DateOnly date)
    {
        return date.DayOfWeek switch
        {
            DayOfWeek.Monday => 0,
            DayOfWeek.Tuesday => 1,
            DayOfWeek.Wednesday => 2,
            DayOfWeek.Thursday => 3,
            DayOfWeek.Friday => 4,
            DayOfWeek.Saturday => 5,
            DayOfWeek.Sunday => 6,
            _ => 0
        };
    }

    public static string DayOfWeekShortVietnamese(DateOnly date)
    {
        return date.DayOfWeek switch
        {
            DayOfWeek.Monday => "T2",
            DayOfWeek.Tuesday => "T3",
            DayOfWeek.Wednesday => "T4",
            DayOfWeek.Thursday => "T5",
            DayOfWeek.Friday => "T6",
            DayOfWeek.Saturday => "T7",
            DayOfWeek.Sunday => "CN",
            _ => ""
        };
    }

    public static long OverlapMs(long startMs, long endMs, long windowStartMs, long windowEndMs)
    {
        if (endMs <= startMs)
            return 0L;

        var s = Math.Max(startMs, windowStartMs);
        var e = Math.Min(endMs, windowEndMs);
        return e > s ? e - s : 0L;
    }
}
