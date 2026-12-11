using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

/// <summary>
///     Works on the connection of the scope; Dapper opens a closed connection itself. The walls are rows of the hypertable
///     <c>order_book_walls</c>, and a save is one statement, so it is whole without a transaction. Storage keeps what the trades filled,
///     not all they summed: a wall read back counts what was filled as its trades.
/// </summary>
internal sealed class OrderBookWallRepository(NpgsqlConnection connection) : IOrderBookWallRepository
{
    public async Task SaveAsync(IReadOnlyCollection<Wall> walls, DateTimeOffset savedAt, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(OrderBookWallRepositoryQueries.Save(walls, savedAt, cancellationToken));
    }

    public async Task<IReadOnlyList<StoredWall>> GetOpenAsync(CancellationToken cancellationToken)
    {
        IEnumerable<StoredWallDb> rows = await connection.QueryAsync<StoredWallDb>(OrderBookWallRepositoryQueries.Open(cancellationToken));

        return [.. rows.Select(ToDomain)];
    }

    private static StoredWall ToDomain(StoredWallDb row)
    {
        return new StoredWall(
            new Wall(
                row.InstrumentId,
                Enum.Parse<OrderBookSide>(row.Side),
                row.Price,
                row.StartedAt,
                endedAt: null,
                end: null,
                row.Placed,
                row.Remaining,
                row.Filled,
                row.Fills,
                row.Threshold),
            row.SavedAt);
    }
}