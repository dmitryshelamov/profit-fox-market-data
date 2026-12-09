using Dapper;

using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.Funding.Queries;

internal static class GetFundingRatesQueries
{
    private const string PointsSql = """
                                     SELECT time AS "Time", rate AS "Rate"
                                     FROM funding_rates
                                     WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                     ORDER BY time
                                     LIMIT @Limit
                                     """;

    // The rate of the last stored point of each interval of the window, in UTC, an interval a row at its start. An interval without
    // points has no row. time_bucket keeps the order of time, so the chunks are read in order and the read stops at the limit.
    private const string IntervalsSql = """
                                        SELECT time_bucket(@BucketSeconds * interval '1 second', time) AS "Time", last(rate, time) AS "Rate"
                                        FROM funding_rates
                                        WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                        GROUP BY 1
                                        ORDER BY 1
                                        LIMIT @Limit
                                        """;

    public static CommandDefinition Intervals(
        Guid instrumentId,
        PointWindow window,
        CandleInterval interval,
        int limit,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            IntervalsSql,
            new
            {
                InstrumentId = instrumentId,
                BucketSeconds = (int)interval.Length().TotalSeconds,
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }

    public static CommandDefinition Points(Guid instrumentId, PointWindow window, int limit, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            PointsSql,
            new
            {
                InstrumentId = instrumentId,
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }
}