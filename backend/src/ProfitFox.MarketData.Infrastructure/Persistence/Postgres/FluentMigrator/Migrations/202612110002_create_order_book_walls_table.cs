using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612110002)]
public sealed class CreateOrderBookWallsTableMigration : Migration
{
    // The walls of the order books that stood long enough to be kept: one level of a side, from its start to its end, null while it
    // stands, and how it ended. The sizes are in the base asset, as Bybit gave them, so unconstrained numeric keeps them exactly: what was
    // placed, what remains, what the trades filled and what was cancelled, and how many trades filled it. saved_at is the time of the
    // last save, the end of a wall a restart finds gone. A wall is saved again as it changes, under the same key. Daily chunks by the start,
    // each compressed once it is 7 days old and dropped once it is 90 days old; a segment per instrument. The open walls of every
    // instrument are read at the start of the collection, so they have an index of their own.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE order_book_walls (
                instrument_id uuid NOT NULL,
                side text NOT NULL,
                price numeric NOT NULL,
                started_at timestamp with time zone NOT NULL,
                ended_at timestamp with time zone NULL,
                "end" text NULL,
                placed numeric NOT NULL,
                remaining numeric NOT NULL,
                filled numeric NOT NULL,
                cancelled numeric NOT NULL,
                fills integer NOT NULL,
                saved_at timestamp with time zone NOT NULL,
                CONSTRAINT order_book_walls_pk PRIMARY KEY (instrument_id, started_at, side, price),
                CONSTRAINT order_book_walls_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            CREATE INDEX order_book_walls_open_idx ON order_book_walls (instrument_id) WHERE ended_at IS NULL;

            SELECT create_hypertable('order_book_walls', by_range('started_at', INTERVAL '1 day'));

            ALTER TABLE order_book_walls SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'started_at, side, price'
            );

            SELECT add_compression_policy('order_book_walls', INTERVAL '7 days');

            SELECT add_retention_policy('order_book_walls', INTERVAL '90 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE order_book_walls;");
    }
}