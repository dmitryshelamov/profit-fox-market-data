using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     What a read of the footprint asks for: the candles of <see cref="Interval" /> that open before <see cref="Before" />, or, without
///     it, the candle that goes on and those before it, at most <see cref="Limit" /> from the newest back; their rows <see cref="Step" />
///     wide, or none without a step.
/// </summary>
public sealed record FootprintWindow
{
    public const int DefaultLimit = 100;

    public const int MaxLimit = 300;

    /// <summary>
    ///     The most rows a candle may give; a step that would give more is refused.
    /// </summary>
    public const int MaxRows = 2000;

    /// <summary>
    ///     The least step: a smaller one would put a price over the step beyond what a decimal holds, and no tick of an exchange is finer.
    /// </summary>
    public const decimal MinStep = 0.0000000001m;

    public CandleInterval Interval { get; }

    public decimal? Step { get; }

    public DateTimeOffset? Before { get; }

    public int Limit { get; }

    /// <exception cref="ArgumentException">The interval is the minute, the step is below the least one, or the limit is out of its range.</exception>
    public FootprintWindow(CandleInterval interval, decimal? step, DateTimeOffset? before, int? limit)
    {
        if (interval == CandleInterval.OneMinute)
        {
            throw new ArgumentException("The footprint has candles of 5m, 15m, 1h, 4h and 1d.");
        }

        if (step < MinStep)
        {
            throw new ArgumentException($"The step must be {MinStep} or more.");
        }

        if (limit is < 1 or > MaxLimit)
        {
            throw new ArgumentException($"The limit must be from 1 to {MaxLimit}.");
        }

        Interval = interval;
        Step = step;
        Before = before;
        Limit = limit ?? DefaultLimit;
    }
}