using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

/// <summary>
///     Works on the connection of the scope; Dapper opens a closed connection itself. The rows of the minutes are rows of the hypertable
///     <c>trade_price_minutes</c>, and a save is one statement, so it is whole without a transaction.
/// </summary>
internal sealed class TradePriceMinuteRepository(NpgsqlConnection connection) : ITradePriceMinuteRepository
{
    public async Task SaveAsync(IReadOnlyCollection<TradePriceMinute> minutes, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(TradePriceMinuteRepositoryQueries.Save(minutes, transaction: null, cancellationToken));
    }
}