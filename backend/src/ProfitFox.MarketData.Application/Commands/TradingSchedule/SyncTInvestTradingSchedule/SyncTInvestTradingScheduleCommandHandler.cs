using MediatR;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;

/// <summary>
///     Reads one schedule, taken for the schedule of every share of the catalog: the main session of TQBR is one. Its venue is the one the
///     command names, else the one of most listed shares of the catalog, the first by name on a tie; a share without a venue does not
///     count. An answer that names no main session on any of five weekdays or more is a failed read and saves nothing: a venue that tells
///     its sessions by other types would make every day one without trading. The longest run of weekdays without trading on MOEX is three
///     (31 December, 1 and 2 January), and a read of seven days ahead always holds five.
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
        string[] venues =
        [
            .. shares
                .Where(share => share.DelistedAt is null)
                .Select(share => ((TInvestListedShare)share.Listing).Venue)
                .Where(venue => !string.IsNullOrWhiteSpace(venue))
        ];

        string? venue = string.IsNullOrWhiteSpace(request.Venue)
            ? venues.GroupBy(name => name).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).FirstOrDefault()?.Key
            : request.Venue;

        if (venue is null)
        {
            return SyncTInvestTradingScheduleResult.NoVenue;
        }

        TInvestTradingSchedule answer = await schedule.ReadAsync(venue, request.From, request.To, cancellationToken);
        int weekdays = answer.Days.Count(day => day.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));

        if (weekdays >= WeekdaysThatMustTrade && answer.Days.All(day => day.MainSession is null))
        {
            throw new ExchangeAnswerUnusableException(
                $"T-Invest named no main session on any of the {weekdays} weekdays of {venue} from {request.From:O} to {request.To:O}; "
                + $"the types of its intervals: {(answer.IntervalTypes.Count == 0 ? "none" : string.Join(", ", answer.IntervalTypes))}.");
        }

        await days.SaveAsync(answer.Days, request.RequestedAt, cancellationToken);

        int onVenue = venues.Count(name => name == venue);

        return new SyncTInvestTradingScheduleResult(venue, onVenue, venues.Length - onVenue, answer.Days.Count);
    }
}