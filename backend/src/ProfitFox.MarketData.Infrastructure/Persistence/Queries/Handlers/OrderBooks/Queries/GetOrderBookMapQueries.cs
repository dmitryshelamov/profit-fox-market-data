using Dapper;

using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

internal static class GetOrderBookMapQueries
{
    private const string SelectSql = """
                                   SELECT time AS "Time",
                                          samples AS "Samples",
                                          bid_from AS "BidFrom",
                                          bids AS "Bids",
                                          ask_from AS "AskFrom",
                                          asks AS "Asks"
                                   """;

    private const string FiveMinutesSql = $"""
                                           {SelectSql}
                                           FROM order_book_map_5m
                                           WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                           ORDER BY time
                                           LIMIT @Limit
                                           """;

    private const string MidSql = $"""
                                   {SelectSql}
                                   FROM order_book_map_mid
                                   WHERE instrument_id = @InstrumentId AND interval = @Interval AND time >= @From AND time < @To
                                   ORDER BY time
                                   LIMIT @Limit
                                   """;

    private const string DaySql = $"""
                                   {SelectSql}
                                   FROM order_book_map_1d
                                   WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                   ORDER BY time
                                   LIMIT @Limit
                                   """;

    // The columns of each interval are in the table kept as long as them.
    public static CommandDefinition Columns(Guid instrumentId, OrderBookMapWindow window, int limit, CancellationToken cancellationToken)
    {
        string sql = window.Interval switch
        {
            MapInterval.FiveMinutes => FiveMinutesSql,
            MapInterval.OneDay => DaySql,
            _ => MidSql
        };

        return new CommandDefinition(
            sql,
            new
            {
                InstrumentId = instrumentId,
                Interval = window.Interval.ToString(),
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }
}