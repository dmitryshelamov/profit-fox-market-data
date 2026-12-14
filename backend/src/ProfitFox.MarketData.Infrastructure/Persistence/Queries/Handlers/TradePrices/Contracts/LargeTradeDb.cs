namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;

/// <summary>
///     A row of <c>large_trades</c> as a read takes it.
/// </summary>
internal sealed record LargeTradeDb
{
    public DateTimeOffset Time { get; init; }

    public string Side { get; init; } = "";

    public decimal Price { get; init; }

    public decimal Volume { get; init; }

    public decimal Turnover { get; init; }

    public int Fills { get; init; }
}