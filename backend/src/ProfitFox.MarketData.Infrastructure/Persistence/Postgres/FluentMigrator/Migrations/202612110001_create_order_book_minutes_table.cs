using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612110001)]
public sealed class CreateOrderBookMinutesTableMigration : Migration
{
    // The order book of every collected contract by the minute: how many samples of the collected book the minute has, up to 60, and
    // the mean of each value over the samples it was in, null when it was in none: the spread, the slippage of a buy and of a sell of
    // 1000 of the quote asset, the reach of each side when it is not visible whole, and the depth of each side in the bands of 0.25, 0.5,
    // 1, 2 and 5 % from the mid. Means, not sums of the exchange: double precision is enough and half as long as numeric. A minute
    // without samples has no row. Daily chunks, each compressed once it is 7 days old; a segment per instrument, so a read of one
    // instrument unpacks only its own. Kept for good, as the candles.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE order_book_minutes (
                instrument_id uuid NOT NULL,
                time timestamp with time zone NOT NULL,
                samples smallint NOT NULL,
                spread double precision NULL,
                buy_slippage double precision NULL,
                sell_slippage double precision NULL,
                bid_reach double precision NULL,
                ask_reach double precision NULL,
                bid_025 double precision NULL,
                bid_050 double precision NULL,
                bid_100 double precision NULL,
                bid_200 double precision NULL,
                bid_500 double precision NULL,
                ask_025 double precision NULL,
                ask_050 double precision NULL,
                ask_100 double precision NULL,
                ask_200 double precision NULL,
                ask_500 double precision NULL,
                CONSTRAINT order_book_minutes_pk PRIMARY KEY (instrument_id, time),
                CONSTRAINT order_book_minutes_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('order_book_minutes', by_range('time', INTERVAL '1 day'));

            ALTER TABLE order_book_minutes SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'time'
            );

            SELECT add_compression_policy('order_book_minutes', INTERVAL '7 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE order_book_minutes;");
    }
}