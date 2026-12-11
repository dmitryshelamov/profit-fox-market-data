using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612110005)]
public sealed class CreateOrderBookMap1dTableMigration : Migration
{
    // The columns of a day of the maps of the order books, built from the columns of five minutes once the day ended; a column as in
    // order_book_map_5m. A column a day for each instrument, kept for 730 days: chunks of 30 days, each compressed once it is 60 days old
    // and dropped once it is 730 days old; a segment per instrument.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE order_book_map_1d (
                instrument_id uuid NOT NULL,
                time timestamp with time zone NOT NULL,
                samples integer NOT NULL,
                bid_from integer NOT NULL,
                bids real[] NOT NULL,
                ask_from integer NOT NULL,
                asks real[] NOT NULL,
                CONSTRAINT order_book_map_1d_pk PRIMARY KEY (instrument_id, time),
                CONSTRAINT order_book_map_1d_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('order_book_map_1d', by_range('time', INTERVAL '30 days'));

            ALTER TABLE order_book_map_1d SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'time'
            );

            SELECT add_compression_policy('order_book_map_1d', INTERVAL '60 days');

            SELECT add_retention_policy('order_book_map_1d', INTERVAL '730 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE order_book_map_1d;");
    }
}