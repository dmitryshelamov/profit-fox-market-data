using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

/// <summary>
///     Works on the connection of the scope.
/// </summary>
internal sealed class OrderBookMapRepository(NpgsqlConnection connection) : IOrderBookMapRepository
{
    public Task SaveAsync(IReadOnlyCollection<OrderBookMapColumn> columns, CancellationToken cancellationToken)
    {
        _ = connection;

        throw new NotImplementedException();
    }

    public Task<IReadOnlyList<Guid>> GetInstrumentsWithFiveMinutesAsync(DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    public Task<IReadOnlyList<OrderBookMapColumn>> GetFiveMinutesAsync(Guid instrumentId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
}