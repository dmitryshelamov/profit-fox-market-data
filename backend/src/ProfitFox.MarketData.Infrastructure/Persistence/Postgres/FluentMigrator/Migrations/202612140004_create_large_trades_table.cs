using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612140004)]
public sealed class CreateLargeTradesTableMigration : Migration
{
    // The taker orders of every collected instrument from the turnover of the settings up, each on its own: the trades of one side made
    // at one millisecond, the side of the taker, the mean price, the volume of the base asset, the turnover in the quote asset and how
    // many trades it took. Daily chunks, each compressed once it is 3 days old and dropped once it is 90 days old; a segment per
    // instrument.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE large_trades (
                instrument_id uuid NOT NULL,
                time timestamp with time zone NOT NULL,
                side text NOT NULL,
                price numeric NOT NULL,
                volume numeric NOT NULL,
                turnover numeric NOT NULL,
                fills integer NOT NULL,
                CONSTRAINT large_trades_pk PRIMARY KEY (instrument_id, time, side),
                CONSTRAINT large_trades_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );

            SELECT create_hypertable('large_trades', by_range('time', INTERVAL '1 day'));

            ALTER TABLE large_trades SET (
                timescaledb.compress,
                timescaledb.compress_segmentby = 'instrument_id',
                timescaledb.compress_orderby = 'time, side'
            );

            SELECT add_compression_policy('large_trades', INTERVAL '3 days');

            SELECT add_retention_policy('large_trades', INTERVAL '90 days');
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE large_trades;");
    }
}