namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     What a read of the history of walls asks for: the walls that stood in <c>[From, To)</c>, those that started before its end and
///     did not end before its start, at most <see cref="MaxWalls" /> an answer from the latest start back, after <see cref="After" /> when
///     the read goes on. <see cref="MinTurnover" /> leaves out the walls whose placed size times price is less, <see cref="MinSeconds" />
///     the ones that stood shorter, an open wall counted up to the moment of the read.
/// </summary>
public sealed record WallWindow
{
    public const int MaxWalls = 1000;

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public decimal? MinTurnover { get; }

    public int? MinSeconds { get; }

    public WallCursor? After { get; }

    /// <exception cref="ArgumentException">The window does not end after it starts, or a least value is below zero.</exception>
    public WallWindow(DateTimeOffset from, DateTimeOffset to, decimal? minTurnover = null, int? minSeconds = null, WallCursor? after = null)
    {
        if (to <= from)
        {
            throw new ArgumentException("The window must end after it starts.");
        }

        if (minTurnover < 0 || minSeconds < 0)
        {
            throw new ArgumentException("The least value and the least time of a wall must not be below zero.");
        }

        From = from;
        To = to;
        MinTurnover = minTurnover;
        MinSeconds = minSeconds;
        After = after;
    }
}