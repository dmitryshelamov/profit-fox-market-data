using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Application.Contracts.TradingSchedule.Converters;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     A day T-Invest told wins over the calendar; today and the days ahead come only from T-Invest in the schedule of the venue read now,
///     so a day it has not told yet is left out. A past day the venue read now has no day of is the day another venue told last, if one
///     did, with that venue, and else the day of the calendar: after the venue read changes, the days the exchange told stay, and the
///     calendar, which no exchange checked, takes over only where no venue told.
/// </summary>
internal sealed class GetTInvestTradingScheduleQueryHandler(IInstrumentRepository instruments, ITInvestTradingDayRepository days)
    : IRequestHandler<GetTInvestTradingScheduleQuery, IReadOnlyList<TradingDayInternal>>
{
    public async Task<IReadOnlyList<TradingDayInternal>> Handle(GetTInvestTradingScheduleQuery request, CancellationToken cancellationToken)
    {
        TInvestScheduleVenue? venue = await TInvestScheduleVenue.SelectAsync(instruments, days, request.Venue, cancellationToken);
        IReadOnlyList<TInvestTradingDay> stored = venue is null ? [] : await days.GetAsync(venue.Name, request.Period.From, request.Period.To, cancellationToken);
        var told = stored.ToDictionary(day => day.Date);
        DateOnly today = TInvestTradingCalendar.DateOf(request.Now);
        Dictionary<DateOnly, TInvestVenueTradingDay> elsewhere = await PastOfEveryVenueAsync(request.Period, today, cancellationToken);
        var schedule = new List<TradingDayInternal>();

        for (DateOnly date = request.Period.From; date <= request.Period.To; date = date.AddDays(1))
        {
            if (told.TryGetValue(date, out TInvestTradingDay? day))
            {
                schedule.Add(day.ToInternal(venue!.Name));
            }
            else if (date < today && elsewhere.TryGetValue(date, out TInvestVenueTradingDay? other))
            {
                schedule.Add(other.Day.ToInternal(other.Venue));
            }
            else if (date < today && request.Calendar.DayOf(date) is { } past)
            {
                schedule.Add(past.ToCalendarInternal());
            }
        }

        return schedule;
    }

    // The past days of the period by the venue that told each last; none when the period holds no past day.
    private async Task<Dictionary<DateOnly, TInvestVenueTradingDay>> PastOfEveryVenueAsync(TradingSchedulePeriod period, DateOnly today, CancellationToken cancellationToken)
    {
        DateOnly lastPast = period.To < today ? period.To : today.AddDays(-1);

        if (lastPast < period.From)
        {
            return [];
        }

        IReadOnlyList<TInvestVenueTradingDay> past = await days.GetOfEveryVenueAsync(period.From, lastPast, cancellationToken);

        return past.ToDictionary(day => day.Day.Date);
    }
}