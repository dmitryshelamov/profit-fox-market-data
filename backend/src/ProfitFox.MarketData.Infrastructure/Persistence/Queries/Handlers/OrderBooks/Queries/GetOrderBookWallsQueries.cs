using Dapper;

using ProfitFox.MarketData.Application.Queries.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

internal static class GetOrderBookWallsQueries
{
    // The walls that stood in the window, the latest start first; the start, side and price are the key, so a cursor goes on after one
    // wall exactly. A wall started before the end of the window and did not end before its start; an open one stood until now.
    private const string WallsSql = """
                                    SELECT side AS "Side",
                                           price AS "Price",
                                           started_at AS "StartedAt",
                                           ended_at AS "EndedAt",
                                           "end" AS "End",
                                           placed AS "Placed",
                                           remaining AS "Remaining",
                                           filled AS "Filled",
                                           fills AS "Fills"
                                    FROM order_book_walls
                                    WHERE instrument_id = @InstrumentId
                                      AND started_at < @To
                                      AND (ended_at IS NULL OR ended_at >= @From)
                                      AND (@MinTurnover::numeric IS NULL OR placed * price >= @MinTurnover)
                                      AND (@MinSeconds::integer IS NULL OR coalesce(ended_at, @Now) - started_at >= @MinSeconds * interval '1 second')
                                      AND (@AfterStartedAt::timestamptz IS NULL OR (started_at, side, price) < (@AfterStartedAt, @AfterSide, @AfterPrice))
                                    ORDER BY started_at DESC, side DESC, price DESC
                                    LIMIT @Limit
                                    """;

    public static CommandDefinition Walls(Guid instrumentId, WallWindow window, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            WallsSql,
            new
            {
                InstrumentId = instrumentId,
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                window.MinTurnover,
                window.MinSeconds,
                Now = now.ToUniversalTime(),
                AfterStartedAt = window.After?.StartedAt.ToUniversalTime(),
                AfterSide = window.After?.Side.ToString(),
                AfterPrice = window.After?.Price,
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }
}