using Dapper;

using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

internal static class GetLargeTradesQueries
{
    private const string Columns = """
                                   SELECT time AS "Time", side AS "Side", price AS "Price", volume AS "Volume", turnover AS "Turnover", fills AS "Fills"
                                   FROM large_trades
                                   WHERE instrument_id = @InstrumentId AND turnover >= @MinTurnover
                                       AND (@Side::text IS NULL OR side = @Side)
                                       AND (@From::timestamptz IS NULL OR time >= @From)
                                       AND (@To::timestamptz IS NULL OR time < @To)
                                   """;

    // The orders are ordered by time and then by side, a buy before a sell, as the key of an order and the cursor go.
    private const string BeforeSql = $"""
                                      {Columns}
                                          AND (@CursorTime::timestamptz IS NULL OR (time, side) < (@CursorTime, @CursorSide))
                                      ORDER BY time DESC, side DESC
                                      LIMIT @Limit
                                      """;

    private const string AfterSql = $"""
                                     {Columns}
                                         AND (time, side) > (@CursorTime, @CursorSide)
                                     ORDER BY time, side
                                     LIMIT @Limit
                                     """;

    private const string TopSql = $"""
                                   {Columns}
                                   ORDER BY turnover DESC, time DESC, side DESC
                                   LIMIT @Limit
                                   """;

    /// <summary>
    ///     The orders of the window: before its cursor from the newest back, after it from the oldest on, or the largest; at most
    ///     <paramref name="limit" />.
    /// </summary>
    public static CommandDefinition Trades(Guid instrumentId, LargeTradeWindow window, int limit, CancellationToken cancellationToken)
    {
        LargeTradeCursor? cursor = window.After ?? window.Before;
        string sql = window.Top is not null ? TopSql : window.After is not null ? AfterSql : BeforeSql;

        return new CommandDefinition(
            sql,
            new
            {
                InstrumentId = instrumentId,
                window.MinTurnover,
                Side = window.Side?.ToString(),
                From = window.From?.ToUniversalTime(),
                To = window.To?.ToUniversalTime(),
                CursorTime = cursor?.Time.ToUniversalTime(),
                CursorSide = cursor?.Side.ToString(),
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }
}