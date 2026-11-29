using MediatR;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     Reads one schedule, taken for the schedule of every share of the catalog: the main session of TQBR is one. Its venue is
///     <see cref="TInvestScheduleVenue" />, and its days are saved as the days of that venue. The days of a read are the days of Moscow from
///     the one its period starts in to the last one it holds to the end: the day it ends inside is neither needed nor saved, since T-Invest
///     may cut its intervals by the end asked. A read of named days needs every one of them; a read ahead needs only today and the next day,
///     and a day after the last one T-Invest told is not told yet, not a failure, since T-Invest may tell fewer days ahead than asked; a day
///     missing before one it told is a failure still. A day outside the days of the read is not saved. An answer that misses a day it must
///     tell is a failed read and saves nothing, and so is one with five weekdays or more and no main session on any: a venue that tells its
///     sessions by other types would make every day one without trading. The longest run of weekdays without trading on MOEX is three (31
///     December, 1 and 2 January), so five weekdays without a session cannot be holidays. Fewer cannot tell holidays from other types by
///     themselves, so the venue must have traded lately: with a stored main session in the <see cref="RecentTradingDays" /> days before the
///     read or on its days, they are saved as told, so a holiday announced after a session was stored replaces it, and named in the result
///     for a warning; without one the read fails, since a venue that tells its sessions by other types never stores one. A read made once a stored main session has started never takes it away,
///     unless it is forced: T-Invest may cut the intervals by the moment it is asked, and a day whose session went on or is going on would
///     read as one without trading. A dry run saves nothing and gives the answer with the reason a read would not save it.
/// </summary>
internal sealed class SyncTInvestTradingScheduleCommandHandler(
    ITInvestTradingScheduleClient schedule,
    IInstrumentRepository instruments,
    ITInvestTradingDayRepository days) : IRequestHandler<SyncTInvestTradingScheduleCommand, SyncTInvestTradingScheduleResult>
{
    private const int WeekdaysThatMustTrade = 5;

    /// <summary>
    ///     How many days before a read a venue must have a stored main session for weekdays without one to be saved when too few came to
    ///     tell holidays from intervals of other types: two weeks, longer than any run of holidays of MOEX.
    /// </summary>
    public const int RecentTradingDays = 14;

    public async Task<SyncTInvestTradingScheduleResult> Handle(SyncTInvestTradingScheduleCommand request, CancellationToken cancellationToken)
    {
        TInvestScheduleVenue? venue = await TInvestScheduleVenue.SelectAsync(instruments, days, request.Venue, cancellationToken);

        if (venue is null)
        {
            return SyncTInvestTradingScheduleResult.NoVenue;
        }

        TInvestTradingSchedule answer = await schedule.ReadAsync(venue.Name, request.From, request.To, cancellationToken);
        DateOnly first = TInvestTradingCalendar.DateOf(request.From);
        DateOnly last = TInvestTradingCalendar.DateOf(request.To).AddDays(-1);
        TInvestTradingDay[] answered = [.. answer.Days.Where(day => day.Date >= first && day.Date <= last)];
        Check check = CheckOf(answer, answered, venue.Name, request, first, last);
        string? rejection = check.Rejection ?? await UntradedRejectionAsync(check, answer, venue.Name, request, first, last, cancellationToken);

        if (request.DryRun)
        {
            return new SyncTInvestTradingScheduleResult(venue.Name, venue.SharesOnVenue, venue.SharesElsewhere, Days: 0, answer, rejection);
        }

        if (rejection is not null)
        {
            throw new ExchangeAnswerUnusableException(rejection);
        }

        DateOnly[] kept = request.Force ? [] : await KeptAsync(venue.Name, answered, request.RequestedAt, first, last, cancellationToken);
        TInvestTradingDay[] saved = [.. answered.Where(day => !kept.Contains(day.Date))];

        await days.SaveAsync(venue.Name, saved, request.RequestedAt, cancellationToken);

        return new SyncTInvestTradingScheduleResult(
            venue.Name,
            venue.SharesOnVenue,
            venue.SharesElsewhere,
            saved.Length,
            answer,
            KeptSessions: kept,
            Untold: check.Untold,
            UncheckedWeekdays: check.UncheckedWeekdays);
    }

    // Why weekdays without a main session too few to judge are not saved: the venue has no stored main session lately, as a venue that
    // tells its sessions by other types never has. Null when there are none of them or the venue traded lately.
    private async Task<string?> UntradedRejectionAsync(
        Check check,
        TInvestTradingSchedule answer,
        string venue,
        SyncTInvestTradingScheduleCommand request,
        DateOnly first,
        DateOnly last,
        CancellationToken cancellationToken)
    {
        if (check.UncheckedWeekdays.Length == 0)
        {
            return null;
        }

        IReadOnlyList<TInvestTradingDay> recent = await days.GetAsync(venue, first.AddDays(-RecentTradingDays), last, cancellationToken);

        return recent.Any(day => day.MainSession is not null)
            ? null
            : $"T-Invest named no main session on the weekdays {string.Join(", ", check.UncheckedWeekdays.Select(date => date.ToString("O")))} of {venue} "
              + $"from {request.From:O} to {request.To:O}, too few to tell holidays, and the venue has no main session stored in the {RecentTradingDays} "
              + $"days before; the types of its intervals: {TypesOf(answer)}.";
    }

    // The days T-Invest named without a main session whose stored one had started when the read was made.
    private async Task<DateOnly[]> KeptAsync(
        string venue,
        TInvestTradingDay[] answered,
        DateTimeOffset readAt,
        DateOnly first,
        DateOnly last,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<TInvestTradingDay> stored = await days.GetAsync(venue, first, last, cancellationToken);
        var started = stored
            .Where(day => day.MainSession is { } session && session.Start <= readAt)
            .Select(day => day.Date)
            .ToHashSet();

        return [.. answered.Where(day => day.MainSession is null && started.Contains(day.Date)).Select(day => day.Date)];
    }

    // Why the answer is not a schedule to save, or null when it is, with the days of a read ahead not told yet and the weekdays no check
    // could judge. The days from first to last are the days of the read.
    private static Check CheckOf(
        TInvestTradingSchedule answer,
        TInvestTradingDay[] answered,
        string venue,
        SyncTInvestTradingScheduleCommand request,
        DateOnly first,
        DateOnly last)
    {
        DateOnly[] period = [.. Enumerable.Range(start: 0, Math.Max(last.DayNumber - first.DayNumber + 1, val2: 0)).Select(first.AddDays)];
        var told = answered.Select(day => day.Date).ToHashSet();
        DateOnly[] missing = [.. period.Where(date => !told.Contains(date))];
        DateOnly lastTold = told.Count == 0 ? DateOnly.MinValue : told.Max();
        DateOnly[] untold = request.ReadsAhead ? [.. missing.Where(date => date > first.AddDays(1) && date > lastTold)] : [];
        DateOnly[] needed = [.. missing.Except(untold)];

        if (needed.Length > 0)
        {
            return new Check(
                $"T-Invest told no day {string.Join(", ", needed.Select(date => date.ToString("O")))} of {venue} from {request.From:O} to {request.To:O}.",
                untold,
                []);
        }

        TInvestTradingDay[] weekdays = [.. answered.Where(day => IsWeekday(day.Date))];

        if (weekdays.Any(day => day.MainSession is not null))
        {
            return new Check(Rejection: null, untold, []);
        }

        if (weekdays.Length >= WeekdaysThatMustTrade)
        {
            return new Check(
                $"T-Invest named no main session on any of the {weekdays.Length} weekdays of {venue} from {request.From:O} to {request.To:O}; "
                + $"the types of its intervals: {TypesOf(answer)}.",
                untold,
                []);
        }

        return new Check(Rejection: null, untold, [.. weekdays.Select(day => day.Date)]);
    }

    private static string TypesOf(TInvestTradingSchedule answer)
    {
        return answer.IntervalTypes.Count == 0 ? "none" : string.Join(", ", answer.IntervalTypes);
    }

    private static bool IsWeekday(DateOnly date)
    {
        return date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
    }

    private sealed record Check(string? Rejection, DateOnly[] Untold, DateOnly[] UncheckedWeekdays);
}