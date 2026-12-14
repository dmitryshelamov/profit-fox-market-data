using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

/// <summary>
///     Works on the connection of the scope; Dapper opens a closed connection itself. The orders are rows of the hypertable
///     <c>large_trades</c>, and a save is one statement, so it is whole without a transaction.
/// </summary>
internal sealed class LargeTradeRepository(NpgsqlConnection connection) : ILargeTradeRepository
{
    public async Task SaveAsync(IReadOnlyCollection<LargeTrade> trades, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(LargeTradeRepositoryQueries.Save(trades, transaction: null, cancellationToken));
    }
}