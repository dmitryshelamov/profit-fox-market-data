using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202611290003)]
public sealed class AddVenueToTInvestTradingDaysMigration : Migration
{
    // A day is a day of the venue whose schedule told it, and the same date of two venues is two rows, so a read of one never overwrites
    // the other. A day stored before was read of the venue of most shares of the catalog, moex_mrng_evng_e_wknd_dlr by what is known of
    // T-Invest; a wrong guess only leaves those days to another venue. The default fills them and goes, so every new day names its venue.
    // Every step holds on a table that has the venue already, in its key or not: a stand ran an edit of the migration before this one that
    // made the venue part of the key in place, and the service must start there too.
    public override void Up()
    {
        Execute.Sql(
            """
            ALTER TABLE tinvest_trading_days ADD COLUMN IF NOT EXISTS venue text NOT NULL DEFAULT 'moex_mrng_evng_e_wknd_dlr';
            UPDATE tinvest_trading_days SET venue = 'moex_mrng_evng_e_wknd_dlr' WHERE venue IS NULL;
            ALTER TABLE tinvest_trading_days ALTER COLUMN venue SET NOT NULL;
            ALTER TABLE tinvest_trading_days ALTER COLUMN venue DROP DEFAULT;
            ALTER TABLE tinvest_trading_days DROP CONSTRAINT IF EXISTS tinvest_trading_days_pk;
            ALTER TABLE tinvest_trading_days ADD CONSTRAINT tinvest_trading_days_pk PRIMARY KEY (venue, date);
            """);
    }

    // A date keeps one row: the day of the venue that told it last, the first by name of those read at the same moment.
    public override void Down()
    {
        Execute.Sql(
            """
            DELETE FROM tinvest_trading_days AS day
            USING tinvest_trading_days AS later
            WHERE later.date = day.date AND (later.read_at, day.venue) > (day.read_at, later.venue);
            ALTER TABLE tinvest_trading_days DROP CONSTRAINT tinvest_trading_days_pk;
            ALTER TABLE tinvest_trading_days DROP COLUMN venue;
            ALTER TABLE tinvest_trading_days ADD CONSTRAINT tinvest_trading_days_pk PRIMARY KEY (date);
            """);
    }
}