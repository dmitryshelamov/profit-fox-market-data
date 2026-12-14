using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Transactions;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

/// <summary>
///     Works on the connection of the scope. An addition reads the stored ranges the new ones touch, locked, deletes them and stores the
///     ranges merged, in one transaction.
/// </summary>
internal sealed class TradePriceCoverageRepository(
    NpgsqlConnection connection,
    PostgresTransactionAccessor transactions,
    PostgresTransactionExecutor transactionExecutor) : ITradePriceCoverageRepository
{
    public async Task AddAsync(IReadOnlyCollection<CoveredMinutes> covered, CancellationToken cancellationToken)
    {
        if (covered.Count == 0)
        {
            return;
        }

        await transactionExecutor.ExecuteAsync(
            async () =>
            {
                IEnumerable<CoveredMinutesDb> touched = await connection.QueryAsync<CoveredMinutesDb>(
                    TradePriceCoverageRepositoryQueries.Touched(covered, transactions.Current, cancellationToken));
                CoveredMinutes[] stored = [.. touched.Select(ToDomain)];
                await connection.ExecuteAsync(TradePriceCoverageRepositoryQueries.Delete(stored, transactions.Current, cancellationToken));
                await connection.ExecuteAsync(
                    TradePriceCoverageRepositoryQueries.Insert(CoveredMinutes.Merge(covered.Concat(stored)), transactions.Current, cancellationToken));
            },
            cancellationToken);
    }

    private static CoveredMinutes ToDomain(CoveredMinutesDb row)
    {
        return new CoveredMinutes(row.InstrumentId, row.FromTime, row.ToTime);
    }
}