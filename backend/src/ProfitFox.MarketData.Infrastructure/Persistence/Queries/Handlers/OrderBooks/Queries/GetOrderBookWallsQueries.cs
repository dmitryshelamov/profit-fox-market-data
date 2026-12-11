using Dapper;

using ProfitFox.MarketData.Application.Queries.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

internal static class GetOrderBookWallsQueries
{
    /// <summary>
    ///     How far before the window the history is read for walls that ended in it: the chunks of the history are by the start, so a read
    ///     with no lower end would unpack every chunk of the instrument. The walls that stand come from the open walls whatever their start.
    /// </summary>
    public static readonly TimeSpan LongestEndedWall = TimeSpan.FromDays(7);

    // The walls that stood in the window, the latest start first; the start, side and price are the key, so a cursor goes on after one
    // wall exactly. A wall started before the end of the window and did not end before its start; an open one stood until now. The
    // history gives the walls that started from a week before the window on, the open walls the ones that stand since earlier.
    private const string WallsSql = """
                                    SELECT side AS "Side",
                                           price AS "Price",
                                           started_at AS "StartedAt",
                                           ended_at AS "EndedAt",
                                           "end" AS "End",
                                           placed AS "Placed",
                                           remaining AS "Remaining",
                                           filled AS "Filled",
                                           fills AS "Fills",
                                           threshold AS "Threshold"
                                    FROM (
                                        SELECT side, price, started_at, ended_at, "end", placed, remaining, filled, fills, threshold
                                        FROM order_book_walls
                                        WHERE instrument_id = @InstrumentId
                                          AND started_at >= @Oldest
                                          AND started_at < @To
                                          AND (ended_at IS NULL OR ended_at >= @From)
                                        UNION ALL
                                        SELECT side, price, started_at, NULL, NULL, placed, remaining, filled, fills, threshold
                                        FROM order_book_open_walls
                                        WHERE instrument_id = @InstrumentId AND started_at < @Oldest
                                    ) AS w
                                    WHERE (@MinTurnover::numeric IS NULL OR placed * price >= @MinTurnover)
                                      AND (@MinSeconds::integer IS NULL OR coalesce(ended_at, @Now) - started_at >= @MinSeconds * interval '1 second')
                                      AND (@AfterStartedAt::timestamptz IS NULL OR (started_at, side, price) < (@AfterStartedAt, @AfterSide, @AfterPrice))
                                    ORDER BY started_at DESC, side DESC, price DESC
                                    LIMIT @Limit
                                    """;

    // A week before the window, or the first day of the calendar for a window that starts in its first week.
    private static DateTimeOffset Oldest(DateTimeOffset from)
    {
        return from - DateTimeOffset.MinValue < LongestEndedWall ? DateTimeOffset.MinValue : from - LongestEndedWall;
    }

    public static CommandDefinition Walls(Guid instrumentId, WallWindow window, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            WallsSql,
            new
            {
                InstrumentId = instrumentId,
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                Oldest = Oldest(window.From).ToUniversalTime(),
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