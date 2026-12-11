using System.Globalization;

using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Queries;

internal static class OrderBookMapRepositoryQueries
{
    // The columns go as one array per field, the values of a side as the text of an array of their own, since the columns are not of
    // one length; each interval goes to its table, all in one statement. A stored column is replaced.
    private const string SaveSql = """
                                   WITH columns AS (
                                       SELECT *
                                       FROM unnest(
                                           @InstrumentIds::uuid[],
                                           @Intervals::text[],
                                           @Times::timestamptz[],
                                           @Samples::integer[],
                                           @BidFroms::integer[],
                                           @Bids::text[],
                                           @AskFroms::integer[],
                                           @Asks::text[]) AS c(instrument_id, interval, time, samples, bid_from, bids, ask_from, asks)
                                   ),
                                   five AS (
                                       INSERT INTO order_book_map_5m (instrument_id, time, samples, bid_from, bids, ask_from, asks)
                                       SELECT instrument_id, time, samples, bid_from, bids::real[], ask_from, asks::real[]
                                       FROM columns
                                       WHERE interval = 'FiveMinutes'
                                       ON CONFLICT (instrument_id, time) DO UPDATE SET
                                           samples = EXCLUDED.samples, bid_from = EXCLUDED.bid_from, bids = EXCLUDED.bids,
                                           ask_from = EXCLUDED.ask_from, asks = EXCLUDED.asks
                                   ),
                                   mid AS (
                                       INSERT INTO order_book_map_mid (instrument_id, interval, time, samples, bid_from, bids, ask_from, asks)
                                       SELECT instrument_id, interval, time, samples, bid_from, bids::real[], ask_from, asks::real[]
                                       FROM columns
                                       WHERE interval IN ('FifteenMinutes', 'OneHour', 'FourHours')
                                       ON CONFLICT (instrument_id, interval, time) DO UPDATE SET
                                           samples = EXCLUDED.samples, bid_from = EXCLUDED.bid_from, bids = EXCLUDED.bids,
                                           ask_from = EXCLUDED.ask_from, asks = EXCLUDED.asks
                                   )
                                   INSERT INTO order_book_map_1d (instrument_id, time, samples, bid_from, bids, ask_from, asks)
                                   SELECT instrument_id, time, samples, bid_from, bids::real[], ask_from, asks::real[]
                                   FROM columns
                                   WHERE interval = 'OneDay'
                                   ON CONFLICT (instrument_id, time) DO UPDATE SET
                                       samples = EXCLUDED.samples, bid_from = EXCLUDED.bid_from, bids = EXCLUDED.bids,
                                       ask_from = EXCLUDED.ask_from, asks = EXCLUDED.asks
                                   """;

    private const string InstrumentsSql = """
                                          SELECT DISTINCT instrument_id
                                          FROM order_book_map_5m
                                          WHERE time >= @From AND time < @Until
                                          """;

    private const string FiveMinutesSql = """
                                          SELECT instrument_id AS "InstrumentId",
                                                 time AS "Time",
                                                 samples AS "Samples",
                                                 bid_from AS "BidFrom",
                                                 bids AS "Bids",
                                                 ask_from AS "AskFrom",
                                                 asks AS "Asks"
                                          FROM order_book_map_5m
                                          WHERE instrument_id = @InstrumentId AND time >= @From AND time < @Until
                                          ORDER BY time
                                          """;

    public static CommandDefinition Save(IReadOnlyCollection<OrderBookMapColumn> columns, CancellationToken cancellationToken)
    {
        var fields = new
        {
            InstrumentIds = columns.Select(column => column.InstrumentId).ToArray(),
            Intervals = columns.Select(column => column.Interval.ToString()).ToArray(),
            Times = columns.Select(column => column.Time.ToUniversalTime()).ToArray(),
            Samples = columns.Select(column => column.Samples).ToArray(),
            BidFroms = columns.Select(column => column.BidFrom).ToArray(),
            Bids = columns.Select(column => Array(column.Bids)).ToArray(),
            AskFroms = columns.Select(column => column.AskFrom).ToArray(),
            Asks = columns.Select(column => Array(column.Asks)).ToArray()
        };

        return new CommandDefinition(SaveSql, fields, cancellationToken: cancellationToken);
    }

    public static CommandDefinition Instruments(DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        return new CommandDefinition(InstrumentsSql, new { From = from.ToUniversalTime(), Until = until.ToUniversalTime() }, cancellationToken: cancellationToken);
    }

    public static CommandDefinition FiveMinutes(Guid instrumentId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            FiveMinutesSql,
            new { InstrumentId = instrumentId, From = from.ToUniversalTime(), Until = until.ToUniversalTime() },
            cancellationToken: cancellationToken);
    }

    // The text of an array of real, as {1000,0,80000.5}.
    private static string Array(IReadOnlyList<double> values)
    {
        return $"{{{string.Join(",", values.Select(value => ((float)value).ToString("R", CultureInfo.InvariantCulture)))}}}";
    }
}