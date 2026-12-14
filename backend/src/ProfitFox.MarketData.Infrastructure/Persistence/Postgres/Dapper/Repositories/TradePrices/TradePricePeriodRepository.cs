using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Transactions;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

/// <summary>
///     Works on the connection of the scope. A build deletes the rows of the period and inserts them anew in one transaction, so a read
///     sees the old rows or the new ones and never none.
/// </summary>
internal sealed class TradePricePeriodRepository(
    NpgsqlConnection connection,
    PostgresTransactionAccessor transactions,
    PostgresTransactionExecutor transactionExecutor) : ITradePricePeriodRepository
{
    public async Task BuildAsync(TradePricePeriod period, DateTimeOffset time, CancellationToken cancellationToken)
    {
        await transactionExecutor.ExecuteAsync(
            async () =>
            {
                await connection.ExecuteAsync(TradePricePeriodRepositoryQueries.Delete(period, time, transactions.Current, cancellationToken));
                await connection.ExecuteAsync(TradePricePeriodRepositoryQueries.Build(period, time, transactions.Current, cancellationToken));
            },
            cancellationToken);
    }
}