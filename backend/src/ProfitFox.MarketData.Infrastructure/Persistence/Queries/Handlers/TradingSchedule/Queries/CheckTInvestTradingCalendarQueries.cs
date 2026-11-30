using Dapper;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradingSchedule.Queries;

internal static class CheckTInvestTradingCalendarQueries
{
    // The hours of every day go as one array per column, so a check is one statement; the dates go as text, which Postgres reads as dates.
    private const string CandlesSql = """
                                      SELECT day.date AS "Date", count(c.open_time) AS "Candles"
                                      FROM unnest(@Dates::date[], @Froms::timestamptz[], @Untils::timestamptz[]) AS day (date, from_time, until_time)
                                      LEFT JOIN candles c
                                          ON c.instrument_id = @InstrumentId AND c.open_time >= day.from_time AND c.open_time < day.until_time
                                      GROUP BY day.date
                                      ORDER BY day.date
                                      """;

    public static CommandDefinition Candles(
        Guid instrumentId,
        IReadOnlyCollection<(DateOnly Date, DateTimeOffset From, DateTimeOffset Until)> days,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            CandlesSql,
            new
            {
                InstrumentId = instrumentId,
                Dates = days.Select(day => day.Date.ToString("O")).ToArray(),
                Froms = days.Select(day => day.From.ToUniversalTime()).ToArray(),
                Untils = days.Select(day => day.Until.ToUniversalTime()).ToArray()
            },
            cancellationToken: cancellationToken);
    }
}