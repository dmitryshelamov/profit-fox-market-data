namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradingSchedule.Contracts;

/// <summary>
///     How many stored minute candles open in the hours of a day.
/// </summary>
internal sealed record CalendarDayCandlesDb
{
    public DateTime Date { get; init; }

    public long Candles { get; init; }
}