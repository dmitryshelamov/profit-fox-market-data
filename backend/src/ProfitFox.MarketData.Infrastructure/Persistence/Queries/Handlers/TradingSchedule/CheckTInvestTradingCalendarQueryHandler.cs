using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Domain.Entities.Candles;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradingSchedule.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradingSchedule.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradingSchedule;

/// <summary>
///     Counts the stored minute candles of each past day the calendar knows in the hours of the main session of its period: the continuous
///     trading, from its start to its end, where a liquid share trades every minute. A day whose hours storage does not wholly cover is not
///     counted: a gap of loading would read as a day without trading.
/// </summary>
internal sealed class CheckTInvestTradingCalendarQueryHandler(IInstrumentRepository instruments, ICandleSeriesRepository series, NpgsqlConnection connection)
    : IRequestHandler<CheckTInvestTradingCalendarQuery, TradingCalendarCheckInternal>
{
    public async Task<TradingCalendarCheckInternal> Handle(CheckTInvestTradingCalendarQuery request, CancellationToken cancellationToken)
    {
        _ = await instruments.GetAsync(request.InstrumentId, cancellationToken) ?? throw new InstrumentNotFoundException(request.InstrumentId);
        CandleSeries? stored = await series.GetAsync(request.InstrumentId, cancellationToken);
        DateOnly today = TInvestTradingCalendar.DateOf(request.Now);
        var known = new List<(TInvestTradingDay Day, TInvestMainSession Hours)>();

        for (DateOnly date = request.Period.From; date <= request.Period.To && date < today; date = date.AddDays(1))
        {
            if (request.Calendar.DayOf(date) is { } day && request.Calendar.HoursOf(date) is { } hours)
            {
                known.Add((day, hours));
            }
        }

        DateOnly[] notCovered =
        [
            .. known.Where(day => stored is null || stored.Uncovered(new MinuteRange(day.Hours.Start, day.Hours.End)).Count > 0).Select(day => day.Day.Date)
        ];
        (DateOnly Date, DateTimeOffset From, DateTimeOffset Until)[] covered =
        [
            .. known.Where(day => !notCovered.Contains(day.Day.Date)).Select(day => (day.Day.Date, day.Hours.Start, day.Hours.End))
        ];
        IEnumerable<CalendarDayCandlesDb> counted = covered.Length == 0
            ? []
            : await connection.QueryAsync<CalendarDayCandlesDb>(CheckTInvestTradingCalendarQueries.Candles(request.InstrumentId, covered, cancellationToken));
        var candles = counted.ToDictionary(day => DateOnly.FromDateTime(day.Date), day => (int)day.Candles);
        var sessions = known.Where(day => day.Day.MainSession is not null).Select(day => day.Day.Date).ToHashSet();

        return new TradingCalendarCheckInternal(
            [.. candles.Where(day => sessions.Contains(day.Key) && day.Value == 0).Select(day => day.Key).Order()],
            [.. candles.Where(day => !sessions.Contains(day.Key) && day.Value > 0).OrderBy(day => day.Key).Select(day => new CalendarDayCandlesInternal(day.Key, day.Value))],
            notCovered);
    }
}