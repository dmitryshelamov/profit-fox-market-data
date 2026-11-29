using MediatR;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     Reads one schedule, taken for the schedule of every share of the catalog: the main session of TQBR is one. Its venue is
///     <see cref="TInvestScheduleVenue" />, and its days are saved as the days of that venue. An answer that names no main session on any of
///     five weekdays or more is a failed read and saves nothing: a venue that tells its sessions by other types would make every day one
///     without trading. The longest run of weekdays without trading on MOEX is three (31 December, 1 and 2 January), and a read of seven days
///     ahead always holds five. A dry run saves nothing and gives the answer with the reason a read would not save it.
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
        string? rejection = RejectionOf(answer, venue.Name, request);

        if (request.DryRun)
        {
            return new SyncTInvestTradingScheduleResult(venue.Name, venue.SharesOnVenue, venue.SharesElsewhere, Days: 0, answer, rejection);
        }

        if (rejection is not null)
        {
            throw new ExchangeAnswerUnusableException(rejection);
        }

        await days.SaveAsync(venue.Name, answer.Days, request.RequestedAt, cancellationToken);

        return new SyncTInvestTradingScheduleResult(venue.Name, venue.SharesOnVenue, venue.SharesElsewhere, answer.Days.Count, answer);
    }

    // Why the answer is not a schedule to save, or null when it is.
    private static string? RejectionOf(TInvestTradingSchedule answer, string venue, SyncTInvestTradingScheduleCommand request)
    {
        int weekdays = answer.Days.Count(day => day.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));

        if (weekdays >= WeekdaysThatMustTrade && answer.Days.All(day => day.MainSession is null))
        {
            return $"T-Invest named no main session on any of the {weekdays} weekdays of {venue} from {request.From:O} to {request.To:O}; "
                   + $"the types of its intervals: {(answer.IntervalTypes.Count == 0 ? "none" : string.Join(", ", answer.IntervalTypes))}.";
        }

        return null;
    }
}