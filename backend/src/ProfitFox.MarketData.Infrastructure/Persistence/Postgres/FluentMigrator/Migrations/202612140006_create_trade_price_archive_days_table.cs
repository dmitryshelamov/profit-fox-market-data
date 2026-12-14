using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612140006)]
public sealed class CreateTradePriceArchiveDaysTableMigration : Migration
{
    // The days of every collected instrument the archive of trades of Bybit settled: Rebuilt, when its file rebuilt the day, or
    // NoArchive, when there was still none two days after the day ended; when it was checked. A day without a row is still to read. A
    // plain table: a job of the database cuts it to the last 90 days of UTC once a day, whatever the time zone of its session, as the days
    // it marks are dropped from the tables of trades by price.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE trade_price_archive_days (
                instrument_id uuid NOT NULL,
                day date NOT NULL,
                state text NOT NULL,
                checked_at timestamp with time zone NOT NULL,
                CONSTRAINT trade_price_archive_days_pk PRIMARY KEY (instrument_id, day),
                CONSTRAINT trade_price_archive_days_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            CREATE PROCEDURE trim_trade_price_archive_days(job_id integer, config jsonb)
            LANGUAGE plpgsql
            AS $$
            BEGIN
                DELETE FROM trade_price_archive_days WHERE day < ((now() AT TIME ZONE 'UTC') - INTERVAL '90 days')::date;
            END
            $$;

            SELECT add_job('trim_trade_price_archive_days', INTERVAL '1 day', config => '{"table": "trade_price_archive_days"}');
            """);
    }

    public override void Down()
    {
        Execute.Sql(
            """
            SELECT delete_job(job_id) FROM timescaledb_information.jobs WHERE proc_name = 'trim_trade_price_archive_days';
            DROP PROCEDURE trim_trade_price_archive_days(integer, jsonb);
            DROP TABLE trade_price_archive_days;
            """);
    }
}