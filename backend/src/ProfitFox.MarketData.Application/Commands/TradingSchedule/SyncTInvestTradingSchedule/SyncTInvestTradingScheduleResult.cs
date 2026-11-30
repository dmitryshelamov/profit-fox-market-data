using ProfitFox.MarketData.Application.Ports.TradingSchedule;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     What a read of the trading schedule did: the <see cref="Venue" /> it read and how many listed shares of the catalog are on it and on
///     other venues, and how many <see cref="Days" /> it saved, none on a dry run. <see cref="Answer" /> is what T-Invest told, and
///     <see cref="Rejection" /> why a read would not save it, null when it would; a read that is not a dry run fails instead.
///     <see cref="KeptSessions" /> are the days T-Invest named without a main session after their stored one had started, which kept it.
///     <see cref="Untold" /> are the last days of a read ahead T-Invest did not tell yet, and <see cref="UncheckedWeekdays" /> the weekdays
///     saved without a main session that no check could tell from a venue whose intervals are of other types: fewer than five weekdays were
///     answered, none with a session. <see cref="NoVenue" /> when there was no venue to read: none was set and the catalog had no listed
///     share with one.
/// </summary>
public sealed record SyncTInvestTradingScheduleResult(
    string? Venue,
    int SharesOnVenue,
    int SharesElsewhere,
    int Days,
    TInvestTradingSchedule? Answer = null,
    string? Rejection = null,
    IReadOnlyList<DateOnly>? KeptSessions = null,
    IReadOnlyList<DateOnly>? Untold = null,
    IReadOnlyList<DateOnly>? UncheckedWeekdays = null)
{
    public static readonly SyncTInvestTradingScheduleResult NoVenue = new SyncTInvestTradingScheduleResult(Venue: null, SharesOnVenue: 0, SharesElsewhere: 0, Days: 0);
}