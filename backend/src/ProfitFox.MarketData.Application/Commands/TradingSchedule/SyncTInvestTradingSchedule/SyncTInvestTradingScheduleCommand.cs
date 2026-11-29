using MediatR;

using ProfitFox.MarketData.Application.Queries.TradingSchedule;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     Reads the trading schedule of T-Invest in <c>[From, To]</c> at <see cref="RequestedAt" /> and saves its days: of
///     <see cref="Venue" /> when it is given, else of the venue of most listed shares of the catalog. A <see cref="DryRun" /> only reads: it
///     gives what T-Invest told and whether a read would save it, and saves nothing, so a try of another venue or of the past changes no
///     stored day.
/// </summary>
public sealed record SyncTInvestTradingScheduleCommand(DateTimeOffset From, DateTimeOffset To, string? Venue, DateTimeOffset RequestedAt, bool DryRun = false)
    : IRequest<SyncTInvestTradingScheduleResult>
{
    /// <summary>
    ///     The read ahead, from <paramref name="now" /> on for <paramref name="days" /> days: a period from the start of the day would ask for
    ///     a moment past, which T-Invest may refuse.
    /// </summary>
    public static SyncTInvestTradingScheduleCommand Ahead(DateTimeOffset now, int days, string? venue)
    {
        return new SyncTInvestTradingScheduleCommand(now, now.AddDays(days), venue, now);
    }

    /// <summary>
    ///     The read of the named days, from the start of the first to the end of the last in UTC; a period that starts today starts at
    ///     <paramref name="now" />, so the usual read of today and some days ahead asks for no moment past. A period that starts earlier
    ///     goes as it is: that is a try of the past.
    /// </summary>
    public static SyncTInvestTradingScheduleCommand ForDays(TradingSchedulePeriod period, DateTimeOffset now, string? venue)
    {
        DateTimeOffset from = period.From == DateOnly.FromDateTime(now.UtcDateTime) ? now : StartOf(period.From);

        return new SyncTInvestTradingScheduleCommand(from, StartOf(period.To.AddDays(1)), venue, now);
    }

    private static DateTimeOffset StartOf(DateOnly day)
    {
        return new DateTimeOffset(day, TimeOnly.MinValue, TimeSpan.Zero);
    }
}