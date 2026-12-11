using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

/// <summary>
///     Works on the connection of the scope; Dapper opens a closed connection itself. The minutes are rows of the hypertable
///     <c>order_book_minutes</c>, and a save is one statement, so it is whole without a transaction.
/// </summary>
internal sealed class OrderBookMinuteRepository(NpgsqlConnection connection) : IOrderBookMinuteRepository
{
    public async Task SaveAsync(IReadOnlyCollection<OrderBookMinute> minutes, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(OrderBookMinuteRepositoryQueries.Save(minutes, cancellationToken));
    }
}