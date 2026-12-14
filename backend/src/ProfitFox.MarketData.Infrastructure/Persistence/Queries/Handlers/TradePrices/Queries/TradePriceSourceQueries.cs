using Dapper;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

/// <summary>
///     What the reads of trades by price share: the rows of a period from the shortest source that holds them whole, and the coverage of
///     the period.
/// </summary>
internal static class TradePriceSourceQueries
{
    private const string CoverageSql = """
                                       SELECT from_time AS "From", to_time AS "To"
                                       FROM trade_price_coverage
                                       WHERE instrument_id = @InstrumentId AND from_time < @To AND to_time > @From
                                       """;

    /// <summary>
    ///     The common table <c>source</c> of the rows by price of <c>[@From, @To)</c> of <c>@InstrumentId</c>, each with the start of the
    ///     period it sums in <c>time</c>: a whole day built from <c>trade_price_days</c> when <paramref name="days" />, a whole hour built
    ///     from <c>trade_price_hours</c> when <paramref name="hours" /> and its day is not read whole, the rest from the minutes but those
    ///     in <c>@Unsaved</c>, which the read takes from the memory of the collection, even when their save is stored already. A period is
    ///     built when it has a row: the stream and the archive build an hour and a day once their minutes are stored, and they never change
    ///     after but by the archive, which builds them anew.
    /// </summary>
    public static string Source(bool days, bool hours)
    {
        return $"""
                WITH days AS (
                    SELECT day AS time, price, buy_volume, sell_volume, buy_count, sell_count
                    FROM trade_price_days
                    WHERE {days.ToString().ToLowerInvariant()} AND instrument_id = @InstrumentId AND day >= @From AND day + INTERVAL '1 day' <= @To
                ),
                built_days AS (
                    SELECT DISTINCT time FROM days
                ),
                hours AS (
                    SELECT hour AS time, price, buy_volume, sell_volume, buy_count, sell_count
                    FROM trade_price_hours
                    WHERE {hours.ToString().ToLowerInvariant()} AND instrument_id = @InstrumentId AND hour >= @From AND hour + INTERVAL '1 hour' <= @To
                        AND date_trunc('day', hour, 'UTC') NOT IN (SELECT time FROM built_days)
                ),
                built_hours AS (
                    SELECT DISTINCT time FROM hours
                ),
                minutes AS (
                    SELECT minute AS time, price, buy_volume, sell_volume, buy_count, sell_count
                    FROM trade_price_minutes
                    WHERE instrument_id = @InstrumentId AND minute >= @From AND minute < @To AND minute <> ALL (@Unsaved::timestamptz[])
                        AND date_trunc('hour', minute, 'UTC') NOT IN (SELECT time FROM built_hours)
                        AND date_trunc('day', minute, 'UTC') NOT IN (SELECT time FROM built_days)
                ),
                source AS (
                    SELECT * FROM days
                    UNION ALL
                    SELECT * FROM hours
                    UNION ALL
                    SELECT * FROM minutes
                )
                """;
    }

    public static CommandDefinition Coverage(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            CoverageSql,
            new { InstrumentId = instrumentId, From = from.ToUniversalTime(), To = to.ToUniversalTime() },
            cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     The rows by price of the period summed by the candle of <paramref name="bucket" /> they fall in, or all in one at the start of
    ///     the period without a bucket, and, with a
    ///     <paramref name="step" />, by the row of prices of that step: a row starts at a whole multiple of the step. When a candle has
    ///     more than <paramref name="maxRows" /> rows, the read gives one row with no candle instead. The minutes in
    ///     <paramref name="unsaved" /> are left out.
    /// </summary>
    public static CommandDefinition Rows(
        Guid instrumentId,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeSpan? bucket,
        decimal? step,
        bool days,
        bool hours,
        int maxRows,
        IReadOnlyCollection<DateTimeOffset> unsaved,
        CancellationToken cancellationToken)
    {
        string candle = bucket is null ? "@From::timestamptz" : "time_bucket(@Bucket, time)";
        string sql = step is null
            ? $"""
               {Source(days, hours)}
               SELECT {candle} AS "Time", NULL::numeric AS "Price", sum(buy_volume) AS "BuyVolume", sum(sell_volume) AS "SellVolume",
                      sum(buy_count) AS "BuyCount", sum(sell_count) AS "SellCount"
               FROM source
               GROUP BY 1
               """
            : $"""
               {Source(days, hours)},
               rows AS MATERIALIZED (
                   SELECT {candle} AS candle, floor(price / @Step) * @Step AS price, sum(buy_volume) AS buy_volume,
                          sum(sell_volume) AS sell_volume, sum(buy_count) AS buy_count, sum(sell_count) AS sell_count
                   FROM source
                   GROUP BY 1, 2
               ),
               too_many AS (
                   SELECT FROM rows GROUP BY candle HAVING count(*) > @MaxRows LIMIT 1
               )
               SELECT candle AS "Time", price AS "Price", buy_volume AS "BuyVolume", sell_volume AS "SellVolume", buy_count AS "BuyCount",
                      sell_count AS "SellCount"
               FROM rows
               WHERE NOT EXISTS (SELECT FROM too_many)
               UNION ALL
               SELECT NULL, NULL, 0, 0, 0, 0 FROM too_many
               """;

        return new CommandDefinition(
            sql,
            new
            {
                InstrumentId = instrumentId,
                From = from.ToUniversalTime(),
                To = to.ToUniversalTime(),
                Bucket = bucket,
                Step = step,
                MaxRows = maxRows,
                Unsaved = unsaved.Select(minute => minute.ToUniversalTime()).ToArray()
            },
            cancellationToken: cancellationToken);
    }
}