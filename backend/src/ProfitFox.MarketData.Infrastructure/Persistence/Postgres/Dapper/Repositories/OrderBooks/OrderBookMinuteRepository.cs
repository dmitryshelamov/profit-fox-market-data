using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

/// <summary>
///     Works on the connection of the scope.
/// </summary>
internal sealed class OrderBookMinuteRepository(NpgsqlConnection connection) : IOrderBookMinuteRepository
{
    public Task SaveAsync(IReadOnlyCollection<OrderBookMinute> minutes, CancellationToken cancellationToken)
    {
        _ = connection;

        throw new NotImplementedException();
    }
}