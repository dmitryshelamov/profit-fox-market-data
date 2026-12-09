using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Application.Queries;

/// <summary>
///     What a read of a series of points asks for, the open interest, the funding rates, the funding payments, the minutes of
///     liquidations and the long/short ratio alike: the stored points in <c>[From, To)</c>, at most <see cref="MaxPoints" /> of them
///     an answer. With an <see cref="Interval" /> the read gives a row an interval of the window instead, and
///     <see cref="MaxPoints" /> counts the intervals.
/// </summary>
public sealed record PointWindow
{
    public const int MaxPoints = 1000;

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    /// <summary>
    ///     The interval the points are gathered into, in UTC; null when the points are given as they are stored.
    /// </summary>
    public CandleInterval? Interval { get; }

    /// <exception cref="ArgumentException">
    ///     The window does not end after it starts, the interval is a minute, or an end is not where an interval starts.
    /// </exception>
    public PointWindow(DateTimeOffset from, DateTimeOffset to, CandleInterval? interval = null)
    {
        if (to <= from)
        {
            throw new ArgumentException("The window must end after it starts.");
        }

        if (interval == CandleInterval.OneMinute)
        {
            throw new ArgumentException("A minute is not an interval to gather points into: read them without an interval.");
        }

        if (interval is { } value && (!value.StartsAt(from) || !value.StartsAt(to)))
        {
            throw new ArgumentException("The window must start and end where intervals start, in UTC.");
        }

        From = from;
        To = to;
        Interval = interval;
    }
}