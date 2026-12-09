using Dapper;

using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.Liquidations.Queries;

internal static class GetLiquidationsQueries
{
    private const string MinutesSql = """
                                      SELECT time AS "Time",
                                             long_volume AS "LongVolume",
                                             long_turnover AS "LongTurnover",
                                             long_count AS "LongCount",
                                             short_volume AS "ShortVolume",
                                             short_turnover AS "ShortTurnover",
                                             short_count AS "ShortCount",
                                             is_valid AS "IsValid"
                                      FROM liquidations
                                      WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                      ORDER BY time
                                      LIMIT @Limit
                                      """;

    // The stored minutes of the window summed in intervals of the interval, in UTC, an interval a row at its start. An interval is valid
    // only when every its stored minute is: a minute without a row was heard and had no liquidation. An interval without stored
    // minutes has no row. time_bucket keeps the order of time, so the chunks are read in order and the read stops at the limit.
    private const string IntervalsSql = """
                                        SELECT time_bucket(@BucketSeconds * interval '1 second', time) AS "Time",
                                               sum(long_volume) AS "LongVolume",
                                               sum(long_turnover) AS "LongTurnover",
                                               sum(long_count)::integer AS "LongCount",
                                               sum(short_volume) AS "ShortVolume",
                                               sum(short_turnover) AS "ShortTurnover",
                                               sum(short_count)::integer AS "ShortCount",
                                               bool_and(is_valid) AS "IsValid"
                                        FROM liquidations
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

    public static CommandDefinition Minutes(Guid instrumentId, PointWindow window, int limit, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            MinutesSql,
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