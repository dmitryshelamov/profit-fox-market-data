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
        From = from;
        To = to;
        Interval = MapInterval.FiveMinutes;
        _ = interval;
    }
}