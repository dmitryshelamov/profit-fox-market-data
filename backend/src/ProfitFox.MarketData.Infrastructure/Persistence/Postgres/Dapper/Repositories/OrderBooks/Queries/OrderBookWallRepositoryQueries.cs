using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Queries;

internal static class OrderBookWallRepositoryQueries
{
    // The walls go as one array per column, so the walls of the whole market are one statement: the history takes every wall, a stored
    // one replaced; the open walls take the ones that stand and lose the ones that ended.
    private const string SaveSql = """
                                   WITH walls AS (
                                       SELECT *
                                       FROM unnest(
                                           @InstrumentIds::uuid[],
                                           @Sides::text[],
                                           @Prices::numeric[],
                                           @StartedAts::timestamptz[],
                                           @EndedAts::timestamptz[],
                                           @Ends::text[],
                                           @Placed::numeric[],
                                           @Remaining::numeric[],
                                           @Filled::numeric[],
                                           @Cancelled::numeric[],
                                           @Fills::integer[],
                                           @Thresholds::numeric[])
                                           AS w(instrument_id, side, price, started_at, ended_at, "end", placed, remaining, filled, cancelled, fills, threshold)
                                   ),
                                   history AS (
                                       INSERT INTO order_book_walls (
                                           instrument_id, side, price, started_at, ended_at, "end", placed, remaining, filled, cancelled, fills, threshold,
                                           saved_at)
                                       SELECT w.*, @SavedAt
                                       FROM walls w
                                       ON CONFLICT (instrument_id, started_at, side, price) DO UPDATE SET
                                           ended_at = EXCLUDED.ended_at,
                                           "end" = EXCLUDED."end",
                                           placed = EXCLUDED.placed,
                                           remaining = EXCLUDED.remaining,
                                           filled = EXCLUDED.filled,
                                           cancelled = EXCLUDED.cancelled,
                                           fills = EXCLUDED.fills,
                                           threshold = EXCLUDED.threshold,
                                           saved_at = EXCLUDED.saved_at
                                   ),
                                   standing AS (
                                       INSERT INTO order_book_open_walls (
                                           instrument_id, side, price, started_at, placed, remaining, filled, cancelled, fills, threshold, saved_at)
                                       SELECT instrument_id, side, price, started_at, placed, remaining, filled, cancelled, fills, threshold, @SavedAt
                                       FROM walls
                                       WHERE ended_at IS NULL
                                       ON CONFLICT (instrument_id, started_at, side, price) DO UPDATE SET
                                           placed = EXCLUDED.placed,
                                           remaining = EXCLUDED.remaining,
                                           filled = EXCLUDED.filled,
                                           cancelled = EXCLUDED.cancelled,
                                           fills = EXCLUDED.fills,
                                           threshold = EXCLUDED.threshold,
                                           saved_at = EXCLUDED.saved_at
                                   )
                                   DELETE FROM order_book_open_walls o
                                   USING walls w
                                   WHERE w.ended_at IS NOT NULL
                                     AND o.instrument_id = w.instrument_id AND o.started_at = w.started_at AND o.side = w.side AND o.price = w.price
                                   """;

    private const string OpenSql = """
                                   SELECT instrument_id AS "InstrumentId",
                                          side AS "Side",
                                          price AS "Price",
                                          started_at AS "StartedAt",
                                          placed AS "Placed",
                                          remaining AS "Remaining",
                                          filled AS "Filled",
                                          fills AS "Fills",
                                          threshold AS "Threshold",
                                          saved_at AS "SavedAt"
                                   FROM order_book_open_walls
                                   """;

    public static CommandDefinition Save(IReadOnlyCollection<Wall> walls, DateTimeOffset savedAt, CancellationToken cancellationToken)
    {
        var columns = new
        {
            InstrumentIds = walls.Select(wall => wall.InstrumentId).ToArray(),
            Sides = walls.Select(wall => wall.Side.ToString()).ToArray(),
            Prices = walls.Select(wall => wall.Price).ToArray(),
            StartedAts = walls.Select(wall => wall.StartedAt.ToUniversalTime()).ToArray(),
            EndedAts = walls.Select(wall => wall.EndedAt?.ToUniversalTime()).ToArray(),
            Ends = walls.Select(wall => wall.End?.ToString()).ToArray(),
            Placed = walls.Select(wall => wall.Placed).ToArray(),
            Remaining = walls.Select(wall => wall.Remaining).ToArray(),
            Filled = walls.Select(wall => wall.Filled).ToArray(),
            Cancelled = walls.Select(wall => wall.Cancelled).ToArray(),
            Fills = walls.Select(wall => wall.Fills).ToArray(),
            Thresholds = walls.Select(wall => wall.Threshold).ToArray(),
            SavedAt = savedAt.ToUniversalTime()
        };

        return new CommandDefinition(SaveSql, columns, cancellationToken: cancellationToken);
    }

    public static CommandDefinition Open(CancellationToken cancellationToken)
    {
        return new CommandDefinition(OpenSql, cancellationToken: cancellationToken);
    }
}