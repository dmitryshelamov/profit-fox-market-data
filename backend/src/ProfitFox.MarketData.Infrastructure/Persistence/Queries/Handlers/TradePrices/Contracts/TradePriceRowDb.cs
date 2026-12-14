namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;

/// <summary>
///     A row of a read of trades by price: the candle it is of, its row of prices, null when the read asked for no rows, and its sums. A
///     row with no candle tells that a candle would have more rows than a read may give.
/// </summary>
internal sealed record TradePriceRowDb
{
    public DateTimeOffset? Time { get; init; }

    public decimal? Price { get; init; }

    public decimal BuyVolume { get; init; }

    public decimal SellVolume { get; init; }

    public long BuyCount { get; init; }

    public long SellCount { get; init; }
}