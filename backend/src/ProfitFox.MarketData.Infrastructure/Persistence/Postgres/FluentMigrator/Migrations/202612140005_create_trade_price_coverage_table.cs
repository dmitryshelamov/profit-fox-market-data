using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612140005)]
public sealed class CreateTradePriceCoverageTableMigration : Migration
{
    // The minutes of every collected instrument whose trades by price were collected whole, as ranges from from_time to to_time, not
    // included; ranges of an instrument that touch are merged, so they never touch. A plain table: a job of the database cuts it to the
    // last 90 days once a day, as the retention of the tables of trades by price drops their rows.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE trade_price_coverage (
                instrument_id uuid NOT NULL,
                from_time timestamp with time zone NOT NULL,
                to_time timestamp with time zone NOT NULL,
                CONSTRAINT trade_price_coverage_pk PRIMARY KEY (instrument_id, from_time),
                CONSTRAINT trade_price_coverage_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            CREATE PROCEDURE trim_trade_price_coverage(job_id integer, config jsonb)
            LANGUAGE plpgsql
            AS $$
            BEGIN
                DELETE FROM trade_price_coverage WHERE to_time <= now() - INTERVAL '90 days';
                UPDATE trade_price_coverage
                SET from_time = date_trunc('minute', now() - INTERVAL '90 days', 'UTC')
                WHERE from_time < date_trunc('minute', now() - INTERVAL '90 days', 'UTC');
            END
            $$;

            SELECT add_job('trim_trade_price_coverage', INTERVAL '1 day', config => '{"table": "trade_price_coverage"}');
            """);
    }

    public override void Down()
    {
        Execute.Sql(
            """
            SELECT delete_job(job_id) FROM timescaledb_information.jobs WHERE proc_name = 'trim_trade_price_coverage';
            DROP PROCEDURE trim_trade_price_coverage(integer, jsonb);
            DROP TABLE trade_price_coverage;
            """);
    }
}