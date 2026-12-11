using FluentMigrator;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[Migration(202612110006)]
public sealed class CreateOrderBookOpenWallsTableMigration : Migration
{
    // The walls that stand now, as order_book_walls holds them, kept apart in a plain small table: the start of the collection reads all
    // of them, and in the compressed chunks of the hypertable no index finds the open ones. The save of a wall writes both tables in
    // one statement; a wall that ended leaves this one. A wall that stands longer than the history keeps it stays here.
    public override void Up()
    {
        Execute.Sql(
            """
            CREATE TABLE order_book_open_walls (
                instrument_id uuid NOT NULL,
                side text NOT NULL,
                price numeric NOT NULL,
                started_at timestamp with time zone NOT NULL,
                placed numeric NOT NULL,
                remaining numeric NOT NULL,
                filled numeric NOT NULL,
                cancelled numeric NOT NULL,
                fills integer NOT NULL,
                threshold numeric NOT NULL,
                saved_at timestamp with time zone NOT NULL,
                CONSTRAINT order_book_open_walls_pk PRIMARY KEY (instrument_id, started_at, side, price),
                CONSTRAINT order_book_open_walls_instrument_id_fk FOREIGN KEY (instrument_id) REFERENCES instruments (id)
            );
            """);
    }

    public override void Down()
    {
        Execute.Sql("DROP TABLE order_book_open_walls;");
    }
}