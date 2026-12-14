namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Contracts;

/// <summary>
///     A range of <c>trade_price_coverage</c> as an addition reads it.
/// </summary>
internal sealed record CoveredMinutesDb
{
    public Guid InstrumentId { get; init; }

    public DateTimeOffset FromTime { get; init; }

    public DateTimeOffset ToTime { get; init; }
}