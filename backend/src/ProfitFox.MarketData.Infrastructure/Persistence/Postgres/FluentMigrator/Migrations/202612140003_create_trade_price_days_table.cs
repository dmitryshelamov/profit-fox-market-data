using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612140003)]
public sealed class CreateTradePriceDaysTableMigration : Migration
{
    // The trades of every collected instrument by a day of UTC and by price, summed from its hours once it ended, so a read of a longer
    // candle does not go over every minute: the same columns as trade_price_minutes, day the start of the period. Daily chunks, each
    // compressed once it is 3 days old and dropped once it is 90 days old; a segment per instrument.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE trade_price_days (
                instrument_id uuid NOT NULL,
                day timestamp with time zone NOT NULL,
                price numeric NOT NULL,
                buy_volume numeric NOT NULL,
                sell_volume numeric NOT NULL,
                buy_count integer NOT NULL,
                sell_count integer NOT NULL,
                CONSTRAINT trade_price_days_pk PRIMARY KEY (instrument_id, day, price),
                CONSTRAINT trade_price_days_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('trade_price_days', by_range('day', INTERVAL '1 day'));

            ALTER TABLE trade_price_days SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'day, price'
            );

            SELECT add_compression_policy('trade_price_days', INTERVAL '3 days');

            SELECT add_retention_policy('trade_price_days', INTERVAL '90 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE trade_price_days;");
    }
}