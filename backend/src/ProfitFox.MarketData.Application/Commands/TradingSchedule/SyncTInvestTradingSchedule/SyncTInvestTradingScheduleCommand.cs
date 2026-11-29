using MediatR;

using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     Reads the trading schedule of T-Invest in <c>[From, To]</c> at <see cref="RequestedAt" /> and saves its days: of
///     <see cref="Venue" /> when it is given, else of the venue of most listed shares of the catalog. A <see cref="DryRun" /> only reads: it
///     gives what T-Invest told and whether a read would save it, and saves nothing, so a try of another venue or of the past changes no
///     stored day. A read that <see cref="ReadsAhead" /> needs only today and the next day from T-Invest, which may tell fewer days ahead
///     than asked; any other read needs every day it names. A <see cref="Force" /> read replaces a stored main session that has started
///     with the day T-Invest names, even one without a session: the way to mend a day stored wrong, never taken by the background.
/// </summary>
public sealed record SyncTInvestTradingScheduleCommand(
    DateTimeOffset From,
    DateTimeOffset To,
    string? Venue,
    DateTimeOffset RequestedAt,
    bool DryRun = false,
    bool ReadsAhead = false,
    bool Force = false) : IRequest<SyncTInvestTradingScheduleResult>
{
    /// <summary>
    ///     The read ahead, from <paramref name="now" /> on for <paramref name="days" /> days: a period from the start of the day would ask for
    ///     a moment past, which T-Invest may refuse.
    /// </summary>
    public static SyncTInvestTradingScheduleCommand Ahead(DateTimeOffset now, int days, string? venue)
    {
        return new SyncTInvestTradingScheduleCommand(now, now.AddDays(days), venue, now, ReadsAhead: true);
    }
    /// <summary>
    ///     The read of the named days, from the start of the first to the end of the last, the midnights of Moscow: the day of the trading of
    ///     TQBR is the day of Moscow. A period that starts today in Moscow starts at <paramref name="now" />, so the usual read of today and
    ///     some days ahead asks for no moment past. A period that starts earlier goes as it is: that is a try of the past.
    /// </summary>
    public static SyncTInvestTradingScheduleCommand ForDays(TradingSchedulePeriod period, DateTimeOffset now, string? venue)
    {
        DateTimeOffset from = period.From == TInvestTradingCalendar.DateOf(now) ? now : TInvestTradingCalendar.StartOf(period.From);

        return new SyncTInvestTradingScheduleCommand(from, TInvestTradingCalendar.StartOf(period.To.AddDays(1)), venue, now);
    }
}