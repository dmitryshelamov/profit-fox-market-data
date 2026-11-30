using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     The days of the period by date: those T-Invest told in the schedule of the venue of <see cref="TInvestScheduleVenue" /> for
///     <see cref="Venue" />, the setting, and for each past day it did not, the day of <see cref="Calendar" />; a past day is one before the
///     day of Moscow at <see cref="Now" />.
/// </summary>
public sealed record GetTInvestTradingScheduleQuery(TradingSchedulePeriod Period, TInvestTradingCalendar Calendar, DateTimeOffset Now, string? Venue)
    : IRequest<IReadOnlyList<TradingDayInternal>>;