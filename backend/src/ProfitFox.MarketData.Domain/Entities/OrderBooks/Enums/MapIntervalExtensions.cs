namespace ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

public static class MapIntervalExtensions
{
    public static TimeSpan Length(this MapInterval interval)
    {
        return interval switch
        {
            MapInterval.FiveMinutes => TimeSpan.FromMinutes(5),
            MapInterval.FifteenMinutes => TimeSpan.FromMinutes(15),
            MapInterval.OneHour => TimeSpan.FromHours(1),
            MapInterval.FourHours => TimeSpan.FromHours(4),
            MapInterval.OneDay => TimeSpan.FromDays(1),
            _ => throw new ArgumentOutOfRangeException(nameof(interval), interval, "The map has no columns of this interval.")
        };
    }

    /// <summary>
    ///     The start of the period of the interval <paramref name="time" /> is in: the periods start at whole multiples of the interval
    ///     from the Unix epoch, a midnight.
    /// </summary>
    public static DateTimeOffset StartOf(this MapInterval interval, DateTimeOffset time)
    {
        long ticks = time.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks;

        return new DateTimeOffset(time.UtcTicks - ticks % interval.Length().Ticks, TimeSpan.Zero);
    }
}