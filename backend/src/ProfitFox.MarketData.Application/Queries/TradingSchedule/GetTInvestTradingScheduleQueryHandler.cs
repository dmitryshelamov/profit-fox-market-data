using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Application.Contracts.TradingSchedule.Converters;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     A day T-Invest told wins over the calendar; today and the days ahead come only from T-Invest, so a day T-Invest has not told yet is
///     left out. Only the days of the venue read now count: those of a venue read before, or tried by a setting, stand for no share.
/// </summary>
internal sealed class GetTInvestTradingScheduleQueryHandler(IInstrumentRepository instruments, ITInvestTradingDayRepository days)
    : IRequestHandler<GetTInvestTradingScheduleQuery, IReadOnlyList<TradingDayInternal>>
{
    public async Task<IReadOnlyList<TradingDayInternal>> Handle(GetTInvestTradingScheduleQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<Instrument> shares = await instruments.GetByExchangeAsync(Exchange.TInvest, cancellationToken);
        var venue = TInvestScheduleVenue.Of(shares, request.Venue);
        IReadOnlyList<TInvestTradingDay> stored = venue is null ? [] : await days.GetAsync(venue.Name, request.Period.From, request.Period.To, cancellationToken);
        var told = stored.ToDictionary(day => day.Date);
        DateOnly today = TInvestTradingCalendar.DateOf(request.Now);
        var schedule = new List<TradingDayInternal>();

        for (DateOnly date = request.Period.From; date <= request.Period.To; date = date.AddDays(1))
        {
            if (told.TryGetValue(date, out TInvestTradingDay? day))
            {
                schedule.Add(day.ToInternal(TradingDaySource.Exchange));
            }
            else if (date < today && request.Calendar.DayOf(date) is { } past)
            {
                schedule.Add(past.ToInternal(TradingDaySource.Calendar));
            }
        }

        return schedule;
    }
}