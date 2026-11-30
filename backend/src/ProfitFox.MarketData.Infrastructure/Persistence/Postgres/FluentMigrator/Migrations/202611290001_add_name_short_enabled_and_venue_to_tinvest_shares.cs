using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202611290001)]
public sealed class AddNameShortEnabledAndVenueToTInvestSharesMigration : Migration
{
    // The name of the company, whether T-Invest lets the share be sold short and the venue whose trading schedule it keeps. Stored rows
    // have no name, no short selling and no venue until the next sync of the shares: short selling is not offered until T-Invest says.
    public override void Up()
    {
        Execute.Sql(
            """
            ALTER TABLE tinvest_shares
                ADD COLUMN name text NOT NULL DEFAULT '',
                ADD COLUMN short_enabled boolean NOT NULL DEFAULT false,
                ADD COLUMN venue text NOT NULL DEFAULT '';
            """);
    }

    public override void Down()
    {
        Execute.Sql("ALTER TABLE tinvest_shares DROP COLUMN name, DROP COLUMN short_enabled, DROP COLUMN venue;");
    }
}