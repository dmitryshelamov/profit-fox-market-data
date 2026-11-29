using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Converters;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Queries;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Transactions;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule;

/// <summary>
///     Works on the connection of the scope; the days of an answer are saved by one statement, whole or not at all.
/// </summary>
internal sealed class TInvestTradingDayRepository(NpgsqlConnection connection, PostgresTransactionAccessor transactions) : ITInvestTradingDayRepository
{
    public async Task<IReadOnlyList<TInvestTradingDay>> GetAsync(string venue, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        IEnumerable<TInvestTradingDayDb> rows = await connection.QueryAsync<TInvestTradingDayDb>(
            TInvestTradingDayRepositoryQueries.Period(venue, from, to, transactions.Current, cancellationToken));

        return [.. rows.Select(TInvestTradingDayDbConverter.ToDomain)];
    }

    public async Task<IReadOnlyList<TInvestVenueTradingDay>> GetOfEveryVenueAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        IEnumerable<TInvestTradingDayDb> rows = await connection.QueryAsync<TInvestTradingDayDb>(
            TInvestTradingDayRepositoryQueries.EveryVenue(from, to, transactions.Current, cancellationToken));

        return [.. rows.Select(row => new TInvestVenueTradingDay(row.Venue, TInvestTradingDayDbConverter.ToDomain(row)))];
    }

    public async Task<string?> GetLastReadVenueAsync(CancellationToken cancellationToken)
    {
        return await connection.QuerySingleOrDefaultAsync<string?>(TInvestTradingDayRepositoryQueries.LastReadVenue(transactions.Current, cancellationToken));
    }

    public async Task SaveAsync(string venue, IReadOnlyCollection<TInvestTradingDay> days, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        if (days.Count == 0)
        {
            return;
        }

        List<TInvestTradingDayDb> rows = [.. days.Select(TInvestTradingDayDbConverter.FromDomain)];

        await connection.ExecuteAsync(TInvestTradingDayRepositoryQueries.Upsert(venue, rows, readAt, transactions.Current, cancellationToken));
    }
}