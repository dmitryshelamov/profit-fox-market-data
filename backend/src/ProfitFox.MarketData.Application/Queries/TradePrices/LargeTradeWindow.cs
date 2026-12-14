using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     What a read of large orders asks for: the orders of a turnover of <see cref="MinTurnover" /> or more, of <see cref="Side" /> or of
///     both, in <c>[From, To)</c> where given. A page goes from the newest back, before <see cref="Before" /> when the read goes on; with
///     <see cref="After" /> it gives the orders after it, oldest first, as a live feed does; with <see cref="Top" /> the orders of the
///     period with the largest turnover, largest first. At most <see cref="Limit" /> an answer.
/// </summary>
public sealed record LargeTradeWindow
{
    public const int DefaultLimit = 100;

    public const int MaxLimit = 1000;

    public const int MaxTop = 2000;

    public decimal MinTurnover { get; }

    public TradeSide? Side { get; }

    public DateTimeOffset? From { get; }

    public DateTimeOffset? To { get; }

    public LargeTradeCursor? Before { get; }

    public LargeTradeCursor? After { get; }

    public int Limit { get; }

    public int? Top { get; }

    /// <exception cref="ArgumentException">A value is out of its range, or the window asks for two ways of reading at once.</exception>
    public LargeTradeWindow(
        decimal minTurnover,
        TradeSide? side,
        DateTimeOffset? from,
        DateTimeOffset? to,
        LargeTradeCursor? before,
        LargeTradeCursor? after,
        int? limit,
        int? top)
    {
        if (minTurnover <= 0)
        {
            throw new ArgumentException("The least turnover must be above zero.");
        }

        if (from is not null && to is not null && to <= from)
        {
            throw new ArgumentException("The period must end after it starts.");
        }

        if (before is not null && after is not null)
        {
            throw new ArgumentException("A read goes either before a cursor or after one.");
        }

        if (top is not null && (before is not null || after is not null || limit is not null))
        {
            throw new ArgumentException("The largest orders of a period are read without a cursor and a limit.");
        }

        if (top is not null && (from is null || to is null))
        {
            throw new ArgumentException("The largest orders are read of a period with its start and end.");
        }

        if (top is < 1 or > MaxTop)
        {
            throw new ArgumentException($"The number of the largest orders must be from 1 to {MaxTop}.");
        }

        if (limit is < 1 or > MaxLimit)
        {
            throw new ArgumentException($"The limit must be from 1 to {MaxLimit}.");
        }

        MinTurnover = minTurnover;
        Side = side;
        From = from;
        To = to;
        Before = before;
        After = after;
        Limit = top ?? limit ?? DefaultLimit;
        Top = top;
    }
}