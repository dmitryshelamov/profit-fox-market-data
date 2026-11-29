namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     What a read of the trading schedule did: the <see cref="Venue" /> it read and how many listed shares of the catalog are on it and on
///     other venues, and how many <see cref="Days" /> it saved. <see cref="NoVenue" /> when there was no venue to read: none was set and the
///     catalog had no listed share with one.
/// </summary>
public sealed record SyncTInvestTradingScheduleResult(string? Venue, int SharesOnVenue, int SharesElsewhere, int Days)
{
    public static readonly SyncTInvestTradingScheduleResult NoVenue = new SyncTInvestTradingScheduleResult(Venue: null, SharesOnVenue: 0, SharesElsewhere: 0, Days: 0);
}