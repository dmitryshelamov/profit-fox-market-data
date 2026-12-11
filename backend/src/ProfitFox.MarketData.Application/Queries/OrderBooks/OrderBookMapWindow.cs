using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     What a read of the map of a book asks for: the columns of <see cref="Interval" /> in <c>[From, To)</c>, at most
///     <see cref="MaxColumns" /> of them an answer.
/// </summary>
public sealed record OrderBookMapWindow
{
    public const int MaxColumns = 200;

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public MapInterval Interval { get; }

    /// <exception cref="ArgumentException">
    ///     The window does not end after it starts, the interval is a minute, or an end is not where a period of the interval starts.
    /// </exception>
    public OrderBookMapWindow(DateTimeOffset from, DateTimeOffset to, CandleInterval interval)
    {
        if (to <= from)
        {
            throw new ArgumentException("The window must end after it starts.");
        }

        MapInterval columns = interval switch
        {
            CandleInterval.FiveMinutes => MapInterval.FiveMinutes,
            CandleInterval.FifteenMinutes => MapInterval.FifteenMinutes,
            CandleInterval.OneHour => MapInterval.OneHour,
            CandleInterval.FourHours => MapInterval.FourHours,
            CandleInterval.OneDay => MapInterval.OneDay,
            _ => throw new ArgumentException("The map has no columns of a minute.")
        };

        if (columns.StartOf(from) != from || columns.StartOf(to) != to)
        {
            throw new ArgumentException("The window must start and end where periods of the interval start, in UTC.");
        }

        From = from;
        To = to;
        Interval = columns;
    }
}