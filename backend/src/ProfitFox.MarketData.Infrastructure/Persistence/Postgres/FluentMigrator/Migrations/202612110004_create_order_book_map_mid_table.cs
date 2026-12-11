using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612110004)]
public sealed class CreateOrderBookMapMidTableMigration : Migration
{
    // The columns of 15 minutes, an hour and four hours of the maps of the order books, told apart by interval, built from the columns of
    // five minutes once their period ended; a column as in order_book_map_5m. A retention policy drops a whole table, and these three
    // intervals are kept alike, for 90 days. Daily chunks, each compressed once it is 7 days old and dropped once it is 90 days old; a
    // segment per instrument and interval.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE order_book_map_mid (
                instrument_id uuid NOT NULL,
                interval text NOT NULL,
                time timestamp with time zone NOT NULL,
                samples integer NOT NULL,
                bid_from integer NOT NULL,
                bids real[] NOT NULL,
                ask_from integer NOT NULL,
                asks real[] NOT NULL,
                CONSTRAINT order_book_map_mid_pk PRIMARY KEY (instrument_id, interval, time),
                CONSTRAINT order_book_map_mid_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('order_book_map_mid', by_range('time', INTERVAL '1 day'));

            ALTER TABLE order_book_map_mid SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id, interval',
                timescaledb.compress_orderby = 'time'
            );

            SELECT add_compression_policy('order_book_map_mid', INTERVAL '7 days');

            SELECT add_retention_policy('order_book_map_mid', INTERVAL '90 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE order_book_map_mid;");
    }
}