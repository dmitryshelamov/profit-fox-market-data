using Dapper;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

/// <summary>
///     Works on the connection of the scope; Dapper opens a closed connection itself. The columns are rows of three hypertables, one for
///     each time they are kept: <c>order_book_map_5m</c>, <c>order_book_map_mid</c> for 15 minutes to 4 hours and <c>order_book_map_1d</c>.
///     A save is one statement over the three, so it is whole without a transaction.
/// </summary>
internal sealed class OrderBookMapRepository(NpgsqlConnection connection) : IOrderBookMapRepository
{
    public async Task SaveAsync(IReadOnlyCollection<OrderBookMapColumn> columns, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(OrderBookMapRepositoryQueries.Save(columns, cancellationToken));
    }

    public async Task<IReadOnlyList<Guid>> GetInstrumentsWithFiveMinutesAsync(DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        return [.. await connection.QueryAsync<Guid>(OrderBookMapRepositoryQueries.Instruments(from, until, cancellationToken))];
    }

    public async Task<IReadOnlyList<OrderBookMapColumn>> GetFiveMinutesAsync(
        Guid instrumentId,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        IEnumerable<OrderBookMapColumnDb> rows = await connection.QueryAsync<OrderBookMapColumnDb>(
            OrderBookMapRepositoryQueries.FiveMinutes(instrumentId, from, until, cancellationToken));

        return [.. rows.Select(ToDomain)];
    }

    private static OrderBookMapColumn ToDomain(OrderBookMapColumnDb row)
    {
        return new OrderBookMapColumn(
            row.InstrumentId,
            MapInterval.FiveMinutes,
            row.Time,
            row.Samples,
            row.BidFrom,
            [.. row.Bids.Select(value => (double)value)],
            row.AskFrom,
            [.. row.Asks.Select(value => (double)value)]);
    }
}