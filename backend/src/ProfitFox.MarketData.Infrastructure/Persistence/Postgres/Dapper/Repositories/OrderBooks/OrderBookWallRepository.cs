using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

/// <summary>
///     Works on the connection of the scope.
/// </summary>
internal sealed class OrderBookWallRepository(NpgsqlConnection connection) : IOrderBookWallRepository
{
    public Task SaveAsync(IReadOnlyCollection<Wall> walls, DateTimeOffset savedAt, CancellationToken cancellationToken)
    {
        _ = connection;

        throw new NotImplementedException();
    }

    public Task<IReadOnlyList<StoredWall>> GetOpenAsync(CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
}