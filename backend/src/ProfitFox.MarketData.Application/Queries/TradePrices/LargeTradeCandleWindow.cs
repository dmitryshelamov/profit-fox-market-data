using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     What a read of the large orders by candles asks for: the candles of <see cref="Interval" /> that open before <see cref="Before" />,
///     or, without it, the candle that goes on and those before it, at most <see cref="Limit" /> from the newest back, summing the orders
///     of a turnover of <see cref="MinTurnover" /> or more.
/// </summary>
public sealed record LargeTradeCandleWindow
{
    public const int DefaultLimit = 300;

    public const int MaxLimit = 1000;

    public CandleInterval Interval { get; }

    public decimal MinTurnover { get; }

    public DateTimeOffset? Before { get; }

    public int Limit { get; }

    /// <exception cref="ArgumentException">The interval is the minute, or a value is out of its range.</exception>
    public LargeTradeCandleWindow(CandleInterval interval, decimal minTurnover, DateTimeOffset? before, int? limit)
    {
        if (interval == CandleInterval.OneMinute)
        {
            throw new ArgumentException("The large orders are summed by candles of 5m, 15m, 1h, 4h and 1d.");
        }

        if (minTurnover <= 0)
        {
            throw new ArgumentException("The least turnover must be above zero.");
        }

        if (limit is < 1 or > MaxLimit)
        {
            throw new ArgumentException($"The limit must be from 1 to {MaxLimit}.");
        }

        Interval = interval;
        MinTurnover = minTurnover;
        Before = before;
        Limit = limit ?? DefaultLimit;
    }
}