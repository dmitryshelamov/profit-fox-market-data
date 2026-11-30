namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     The days of the trading from <see cref="From" /> to <see cref="To" />, both included, at most <see cref="MaxDays" /> of them: a year
///     of the history of candles and a week ahead in one request.
/// </summary>
public sealed record TradingSchedulePeriod
{
    public const int MaxDays = 366;

    public DateOnly From { get; }

    public DateOnly To { get; }

    /// <exception cref="ArgumentException">The period ends before it starts or holds more than <see cref="MaxDays" /> days.</exception>
    public TradingSchedulePeriod(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new ArgumentException("The period must not end before it starts.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            throw new ArgumentException($"A period holds at most {MaxDays} days.");
        }

        From = from;
        To = to;
    }
}