using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612140001)]
public sealed class CreateTradePriceMinutesTableMigration : Migration
{
    // The trades of every collected instrument by the minute and by the price they were made at, as the exchange told it: the volume of
    // the base asset in trades the buyer started and in trades the seller started, and how many trades of each side. A price without a
    // trade in the minute has no row. Daily chunks, each compressed once it is 3 days old, after the archive rebuilt its day, and dropped
    // once it is 90 days old; a segment per instrument, so a read of one instrument unpacks only its own.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE trade_price_minutes (
                instrument_id uuid NOT NULL,
                minute timestamp with time zone NOT NULL,
                price numeric NOT NULL,
                buy_volume numeric NOT NULL,
                sell_volume numeric NOT NULL,
                buy_count integer NOT NULL,
                sell_count integer NOT NULL,
                CONSTRAINT trade_price_minutes_pk PRIMARY KEY (instrument_id, minute, price),
                CONSTRAINT trade_price_minutes_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('trade_price_minutes', by_range('minute', INTERVAL '1 day'));

            ALTER TABLE trade_price_minutes SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'minute, price'
            );

            SELECT add_compression_policy('trade_price_minutes', INTERVAL '3 days');

            SELECT add_retention_policy('trade_price_minutes', INTERVAL '90 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE trade_price_minutes;");
    }
}