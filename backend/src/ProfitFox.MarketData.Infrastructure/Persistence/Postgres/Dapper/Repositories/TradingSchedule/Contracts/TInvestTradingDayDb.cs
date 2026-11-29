namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Contracts;

/// <summary>
///     A row of <c>tinvest_trading_days</c>: the bounds of the main session are all three empty on a day without one.
/// </summary>
internal sealed record TInvestTradingDayDb
{
    public DateTime Date { get; init; }

    public DateTimeOffset? MainStartsAt { get; init; }

    public DateTimeOffset? MainEndsAt { get; init; }

    public DateTimeOffset? ClosingAuctionEndsAt { get; init; }
}