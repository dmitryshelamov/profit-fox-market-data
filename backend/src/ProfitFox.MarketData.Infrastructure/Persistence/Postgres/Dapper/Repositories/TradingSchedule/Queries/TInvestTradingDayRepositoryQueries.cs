using System.Data;

using Dapper;

using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Contracts;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Queries;

internal static class TInvestTradingDayRepositoryQueries
{
    private const string PeriodSql = """
                                     SELECT date, main_starts_at AS "MainStartsAt", main_ends_at AS "MainEndsAt",
                                            closing_auction_ends_at AS "ClosingAuctionEndsAt"
                                     FROM tinvest_trading_days
                                     WHERE venue = @Venue AND date BETWEEN @From::date AND @To::date
                                     ORDER BY date
                                     """;

    // Only a venue with a main session stored somewhere counts: one whose intervals are of other types has days without one only.
    private const string EveryVenueSql = """
                                         SELECT DISTINCT ON (date) venue, date, main_starts_at AS "MainStartsAt", main_ends_at AS "MainEndsAt",
                                                closing_auction_ends_at AS "ClosingAuctionEndsAt"
                                         FROM tinvest_trading_days
                                         WHERE date BETWEEN @From::date AND @To::date
                                           AND venue IN (SELECT venue FROM tinvest_trading_days WHERE main_starts_at IS NOT NULL)
                                         ORDER BY date, read_at DESC, venue
                                         """;

    private const string LastReadVenueSql = """
                                            SELECT venue
                                            FROM tinvest_trading_days
                                            ORDER BY read_at DESC, venue
                                            LIMIT 1
                                            """;

    // The days go as one array per column, so an answer is one statement; the dates go as text, which Postgres reads as dates. A stored
    // day of the same venue and date takes every value of the saved one.
    private const string UpsertSql = """
                                     INSERT INTO tinvest_trading_days (venue, date, main_starts_at, main_ends_at, closing_auction_ends_at, read_at)
                                     SELECT @Venue, day.date, day.main_starts_at, day.main_ends_at, day.closing_auction_ends_at, @ReadAt
                                     FROM unnest(@Dates::date[], @MainStartsAts::timestamptz[], @MainEndsAts::timestamptz[], @ClosingAuctionEndsAts::timestamptz[])
                                         AS day (date, main_starts_at, main_ends_at, closing_auction_ends_at)
                                     ON CONFLICT (venue, date) DO UPDATE SET
                                         main_starts_at = EXCLUDED.main_starts_at,
                                         main_ends_at = EXCLUDED.main_ends_at,
                                         closing_auction_ends_at = EXCLUDED.closing_auction_ends_at,
                                         read_at = EXCLUDED.read_at
                                     """;

    public static CommandDefinition Period(string venue, DateOnly from, DateOnly to, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(PeriodSql, new { Venue = venue, From = Text(from), To = Text(to) }, transaction, cancellationToken: cancellationToken);
    }

    public static CommandDefinition EveryVenue(DateOnly from, DateOnly to, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(EveryVenueSql, new { From = Text(from), To = Text(to) }, transaction, cancellationToken: cancellationToken);
    }

    public static CommandDefinition LastReadVenue(IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(LastReadVenueSql, transaction: transaction, cancellationToken: cancellationToken);
    }

    public static CommandDefinition Upsert(
        string venue,
        IReadOnlyCollection<TInvestTradingDayDb> rows,
        DateTimeOffset readAt,
        IDbTransaction? transaction,
        CancellationToken cancellationToken)
    {
        var columns = new
        {
            Venue = venue,
            Dates = rows.Select(row => Text(DateOnly.FromDateTime(row.Date))).ToArray(),
            MainStartsAts = rows.Select(row => row.MainStartsAt?.ToUniversalTime()).ToArray(),
            MainEndsAts = rows.Select(row => row.MainEndsAt?.ToUniversalTime()).ToArray(),
            ClosingAuctionEndsAts = rows.Select(row => row.ClosingAuctionEndsAt?.ToUniversalTime()).ToArray(),
            ReadAt = readAt.ToUniversalTime()
        };

        return new CommandDefinition(UpsertSql, columns, transaction, cancellationToken: cancellationToken);
    }

    private static string Text(DateOnly date)
    {
        return date.ToString("O");
    }
}