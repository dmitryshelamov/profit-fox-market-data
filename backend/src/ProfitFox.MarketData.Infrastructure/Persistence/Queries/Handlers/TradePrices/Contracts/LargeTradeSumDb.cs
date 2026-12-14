namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;

/// <summary>
///     The large orders of a candle, or of a window back from a moment, as a read sums them.
/// </summary>
internal sealed record LargeTradeSumDb
{
    public DateTimeOffset Time { get; init; }

    public int Seconds { get; init; }

    public decimal BuyTurnover { get; init; }

    public decimal SellTurnover { get; init; }

    public long BuyCount { get; init; }

    public long SellCount { get; init; }
}