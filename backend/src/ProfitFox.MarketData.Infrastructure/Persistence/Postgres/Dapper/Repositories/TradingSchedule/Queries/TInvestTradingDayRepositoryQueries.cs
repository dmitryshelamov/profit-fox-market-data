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