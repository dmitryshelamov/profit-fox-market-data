using MediatR;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     Reads one schedule, taken for the schedule of every share of the catalog: the main session of TQBR is one. Its venue is
///     <see cref="TInvestScheduleVenue" />, and its days are saved as the days of that venue. The period asks for the days of the trading by
///     the dates of Moscow it touches; the last one, when the period ends inside it, need not be told, every other must, and a day outside
///     the period is not saved. An answer that misses a day it must tell is a failed read and saves nothing, and so is one with five weekdays
///     or more in the period and no main session on any weekday of the answer: a venue that tells its sessions by other types would make
///     every day one without trading. The longest run of weekdays without trading on MOEX is three (31 December, 1 and 2 January), and a
///     read of seven days ahead always holds five. A read made once a stored main session has started never takes it away: T-Invest may cut
///     the intervals by the moment it is asked, and a day whose session went on or is going on would read as one without trading. A dry
///     run saves nothing and gives the answer with the reason a read would not save it.
/// </summary>
internal sealed class SyncTInvestTradingScheduleCommandHandler(
    ITInvestTradingScheduleClient schedule,
    IInstrumentRepository instruments,
    ITInvestTradingDayRepository days) : IRequestHandler<SyncTInvestTradingScheduleCommand, SyncTInvestTradingScheduleResult>
{
    private const int WeekdaysThatMustTrade = 5;

    public async Task<SyncTInvestTradingScheduleResult> Handle(SyncTInvestTradingScheduleCommand request, CancellationToken cancellationToken)
    {
        IReadOnlyList<Instrument> shares = await instruments.GetByExchangeAsync(Exchange.TInvest, cancellationToken);
        var venue = TInvestScheduleVenue.Of(shares, request.Venue);

        if (venue is null)
        {
            return SyncTInvestTradingScheduleResult.NoVenue;
        }

        TInvestTradingSchedule answer = await schedule.ReadAsync(venue.Name, request.From, request.To, cancellationToken);
        DateOnly first = TInvestTradingCalendar.DateOf(request.From);
        DateOnly last = TInvestTradingCalendar.DateOf(request.To.AddTicks(-1));
        string? rejection = RejectionOf(answer, venue.Name, request, first, last);

        if (request.DryRun)
        {
            return new SyncTInvestTradingScheduleResult(venue.Name, venue.SharesOnVenue, venue.SharesElsewhere, Days: 0, answer, rejection);
        }

        if (rejection is not null)
        {
            throw new ExchangeAnswerUnusableException(rejection);
        }

        IReadOnlyList<TInvestTradingDay> stored = await days.GetAsync(venue.Name, first, last, cancellationToken);
        var started = stored
            .Where(day => day.MainSession is { } session && session.Start <= request.RequestedAt)
            .Select(day => day.Date)
            .ToHashSet();
        DateOnly[] kept = [.. answer.Days.Where(day => day.MainSession is null && started.Contains(day.Date)).Select(day => day.Date)];
        TInvestTradingDay[] saved = [.. answer.Days.Where(day => day.Date >= first && day.Date <= last && !kept.Contains(day.Date))];

        await days.SaveAsync(venue.Name, saved, request.RequestedAt, cancellationToken);

        return new SyncTInvestTradingScheduleResult(venue.Name, venue.SharesOnVenue, venue.SharesElsewhere, saved.Length, answer, KeptSessions: kept);
    }

    // Why the answer is not a schedule to save, or null when it is. The days from first to last are those the period touches; the last one is
    // not a day the answer must tell when the period ends inside it.
    private static string? RejectionOf(TInvestTradingSchedule answer, string venue, SyncTInvestTradingScheduleCommand request, DateOnly first, DateOnly last)
    {
        DateOnly mustTell = TInvestTradingCalendar.DateOf(request.To) == last ? last.AddDays(-1) : last;
        DateOnly[] period = [.. Enumerable.Range(start: 0, mustTell.DayNumber - first.DayNumber + 1).Select(first.AddDays)];
        var told = answer.Days.Select(day => day.Date).ToHashSet();
        DateOnly[] missing = [.. period.Where(date => !told.Contains(date))];

        if (missing.Length > 0)
        {
            return $"T-Invest told no day {string.Join(", ", missing.Select(date => date.ToString("O")))} of {venue} from {request.From:O} to {request.To:O}.";
        }

        int weekdays = period.Count(IsWeekday);

        if (weekdays >= WeekdaysThatMustTrade && !answer.Days.Any(day => IsWeekday(day.Date) && day.MainSession is not null))
        {
            return $"T-Invest named no main session on any of the {weekdays} weekdays of {venue} from {request.From:O} to {request.To:O}; "
                   + $"the types of its intervals: {(answer.IntervalTypes.Count == 0 ? "none" : string.Join(", ", answer.IntervalTypes))}.";
        }

        return null;
    }

    private static bool IsWeekday(DateOnly date)
    {
        return date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
    }
}