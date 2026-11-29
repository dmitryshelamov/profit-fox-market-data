using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202611290002)]
public sealed class CreateTInvestTradingDaysTableMigration : Migration
{
    // A row a day T-Invest told in the schedule of a venue: the bounds of its main session, all three empty on a day without one, and when
    // it was read. A day T-Invest never told has no row; the same date of two venues is two rows, so a read of one never overwrites the other.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE tinvest_trading_days (
                venue text NOT NULL,
                date date NOT NULL,
                main_starts_at timestamptz NULL,
                main_ends_at timestamptz NULL,
                closing_auction_ends_at timestamptz NULL,
                read_at timestamptz NOT NULL,
                CONSTRAINT tinvest_trading_days_pk PRIMARY KEY (venue, date),
                CONSTRAINT tinvest_trading_days_main_session_check CHECK (
                    (main_starts_at IS NULL AND main_ends_at IS NULL AND closing_auction_ends_at IS NULL)
                    OR (main_starts_at IS NOT NULL AND main_ends_at IS NOT NULL AND closing_auction_ends_at IS NOT NULL))
            );
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE tinvest_trading_days;");
    }
}