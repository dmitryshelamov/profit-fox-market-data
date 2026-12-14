using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612140002)]
public sealed class CreateTradePriceHoursTableMigration : Migration
{
    // The trades of every collected instrument by an hour of UTC and by price, summed from its minutes once it ended, so a read of a longer
    // candle does not go over every minute: the same columns as trade_price_minutes, hour the start of the period. Daily chunks, each
    // compressed once it is 3 days old and dropped once it is 90 days old; a segment per instrument.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE trade_price_hours (
                instrument_id uuid NOT NULL,
                hour timestamp with time zone NOT NULL,
                price numeric NOT NULL,
                buy_volume numeric NOT NULL,
                sell_volume numeric NOT NULL,
                buy_count integer NOT NULL,
                sell_count integer NOT NULL,
                CONSTRAINT trade_price_hours_pk PRIMARY KEY (instrument_id, hour, price),
                CONSTRAINT trade_price_hours_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('trade_price_hours', by_range('hour', INTERVAL '1 day'));

            ALTER TABLE trade_price_hours SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'hour, price'
            );

            SELECT add_compression_policy('trade_price_hours', INTERVAL '3 days');

            SELECT add_retention_policy('trade_price_hours', INTERVAL '90 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE trade_price_hours;");
    }
}