namespace KiemTam.Core.Clock;

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();

    public long UtcNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
