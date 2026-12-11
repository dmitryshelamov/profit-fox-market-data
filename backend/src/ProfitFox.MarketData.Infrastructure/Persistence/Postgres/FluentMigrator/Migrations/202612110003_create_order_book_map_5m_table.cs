using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612110003)]
public sealed class CreateOrderBookMap5mTableMigration : Migration
{
    // The columns of five minutes of the maps of the order books: over the period that starts at time, how many samples it had and, for
    // each side, the mean value of its levels in each row of 0.1 % of the price, the rows one after another from the first one. Means, so
    // real is enough. The longer columns are built from these, the day the last of them, so they are kept for 10 days and no longer. Daily
    // chunks, each compressed once it is 2 days old and dropped once it is 10 days old; a segment per instrument.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE order_book_map_5m (
                instrument_id uuid NOT NULL,
                time timestamp with time zone NOT NULL,
                samples integer NOT NULL,
                bid_from integer NOT NULL,
                bids real[] NOT NULL,
                ask_from integer NOT NULL,
                asks real[] NOT NULL,
                CONSTRAINT order_book_map_5m_pk PRIMARY KEY (instrument_id, time),
                CONSTRAINT order_book_map_5m_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('order_book_map_5m', by_range('time', INTERVAL '1 day'));

            ALTER TABLE order_book_map_5m SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'time'
            );

            SELECT add_compression_policy('order_book_map_5m', INTERVAL '2 days');

            SELECT add_retention_policy('order_book_map_5m', INTERVAL '10 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE order_book_map_5m;");
    }
}