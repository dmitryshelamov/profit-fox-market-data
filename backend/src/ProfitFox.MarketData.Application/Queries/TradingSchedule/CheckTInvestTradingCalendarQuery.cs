using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     Checks <see cref="Calendar" /> against the stored minute candles of the instrument on the past days of the period, those before the
///     day of Moscow at <see cref="Now" /> that the calendar knows: a day it gives a main session should have candles in the continuous
///     trading, a day it gives none should have none in the hours of its period. It reads only what storage holds and loads nothing.
/// </summary>
public sealed record CheckTInvestTradingCalendarQuery(Guid InstrumentId, TradingSchedulePeriod Period, TInvestTradingCalendar Calendar, DateTimeOffset Now)
    : IRequest<TradingCalendarCheckInternal>;