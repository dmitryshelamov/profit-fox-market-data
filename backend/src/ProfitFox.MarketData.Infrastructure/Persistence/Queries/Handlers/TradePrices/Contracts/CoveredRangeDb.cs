namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;

/// <summary>
///     A range of <c>trade_price_coverage</c> as a read takes it.
/// </summary>
internal sealed record CoveredRangeDb
{
    public DateTimeOffset From { get; init; }

    public DateTimeOffset To { get; init; }
}