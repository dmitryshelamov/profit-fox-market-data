using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

internal static class GetLargeTradeSumsQueries
{
    // The stored orders of the candles of the window, a row a candle with an order.
    private const string CandlesSql = """
                                      SELECT time_bucket(@Bucket, time) AS "Time",
                                             coalesce(sum(turnover) FILTER (WHERE side = 'Buy'), 0) AS "BuyTurnover",
                                             coalesce(sum(turnover) FILTER (WHERE side = 'Sell'), 0) AS "SellTurnover",
                                             count(*) FILTER (WHERE side = 'Buy') AS "BuyCount",
                                             count(*) FILTER (WHERE side = 'Sell') AS "SellCount"
                                      FROM large_trades
                                      WHERE instrument_id = @InstrumentId AND turnover >= @MinTurnover AND time >= @From AND time < @To
                                      GROUP BY 1
                                      """;

    // The stored orders of each window back from now, but those memory tells as they are now.
    private const string WindowsSql = """
                                      SELECT window_.seconds AS "Seconds",
                                             coalesce(sum(trade.turnover) FILTER (WHERE trade.side = 'Buy'), 0) AS "BuyTurnover",
                                             coalesce(sum(trade.turnover) FILTER (WHERE trade.side = 'Sell'), 0) AS "SellTurnover",
                                             count(trade.time) FILTER (WHERE trade.side = 'Buy') AS "BuyCount",
                                             count(trade.time) FILTER (WHERE trade.side = 'Sell') AS "SellCount"
                                      FROM unnest(@Windows::integer[]) AS window_ (seconds)
                                      LEFT JOIN large_trades AS trade
                                          ON trade.instrument_id = @InstrumentId
                                          AND trade.turnover >= @MinTurnover
                                          AND trade.time >= @Now - make_interval(secs => window_.seconds)
                                          AND trade.time <= @Now
                                          AND NOT EXISTS (
                                              SELECT
                                              FROM unnest(@MemoryTimes::timestamptz[], @MemorySides::text[]) AS memory (time, side)
                                              WHERE memory.time = trade.time AND memory.side = trade.side)
                                      GROUP BY window_.seconds
                                      ORDER BY window_.seconds
                                      """;

    public static CommandDefinition Candles(
        Guid instrumentId,
        decimal minTurnover,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeSpan bucket,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            CandlesSql,
            new { InstrumentId = instrumentId, MinTurnover = minTurnover, From = from.ToUniversalTime(), To = to.ToUniversalTime(), Bucket = bucket },
            cancellationToken: cancellationToken);
    }

    public static CommandDefinition Windows(
        Guid instrumentId,
        decimal minTurnover,
        DateTimeOffset now,
        IReadOnlyCollection<int> windows,
        IReadOnlyCollection<LargeTrade> memory,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            WindowsSql,
            new
            {
                InstrumentId = instrumentId,
                MinTurnover = minTurnover,
                Now = now.ToUniversalTime(),
                Windows = windows.ToArray(),
                MemoryTimes = memory.Select(trade => trade.Time.ToUniversalTime()).ToArray(),
                MemorySides = memory.Select(trade => trade.Side.ToString()).ToArray()
            },
            cancellationToken: cancellationToken);
    }
}