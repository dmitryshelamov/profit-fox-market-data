using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Transactions;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

/// <summary>
///     Works on the connection of the scope. A day replaced deletes all the stream left of it and writes what its archive gave, with its
///     hours and itself built anew, its coverage and its mark, in one transaction, so a read sees the day of the stream or the day of the
///     archive and never a part of each.
/// </summary>
internal sealed class TradePriceArchiveRepository(
    NpgsqlConnection connection,
    PostgresTransactionAccessor transactions,
    PostgresTransactionExecutor transactionExecutor,
    ITradePriceCoverageRepository coverage) : ITradePriceArchiveRepository
{
    public async Task<IReadOnlySet<DateOnly>> GetMarkedDaysAsync(
        Guid instrumentId,
        DateOnly from,
        DateTimeOffset unreadableSince,
        CancellationToken cancellationToken)
    {
        IEnumerable<DateTime> days =
            await connection.QueryAsync<DateTime>(TradePriceArchiveRepositoryQueries.Marked(instrumentId, from, unreadableSince, cancellationToken));

        return days.Select(DateOnly.FromDateTime).ToHashSet();
    }

    public async Task MarkAsync(Guid instrumentId, DateOnly day, ArchiveDayState state, DateTimeOffset checkedAt, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(TradePriceArchiveRepositoryQueries.Mark(instrumentId, day, state, checkedAt, transaction: null, cancellationToken));
    }

    public async Task ReplaceDayAsync(
        Guid instrumentId,
        DateOnly day,
        IReadOnlyCollection<TradePriceMinute> minutes,
        IReadOnlyCollection<LargeTrade> trades,
        DateTimeOffset checkedAt,
        CancellationToken cancellationToken)
    {
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        await transactionExecutor.ExecuteAsync(
            async () =>
            {
                await connection.ExecuteAsync(TradePriceArchiveRepositoryQueries.DeleteDay(instrumentId, start, transactions.Current, cancellationToken));
                await connection.ExecuteAsync(TradePriceMinuteRepositoryQueries.Save(minutes, transactions.Current, cancellationToken));
                await connection.ExecuteAsync(LargeTradeRepositoryQueries.Save(trades, transactions.Current, cancellationToken));
                await connection.ExecuteAsync(TradePriceArchiveRepositoryQueries.BuildDay(instrumentId, start, transactions.Current, cancellationToken));
                await coverage.AddAsync([new CoveredMinutes(instrumentId, start, start.AddDays(1))], cancellationToken);
                await connection.ExecuteAsync(
                    TradePriceArchiveRepositoryQueries.Mark(instrumentId, day, ArchiveDayState.Rebuilt, checkedAt, transactions.Current, cancellationToken));
            },
            cancellationToken);
    }
}