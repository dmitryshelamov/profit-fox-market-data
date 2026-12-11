using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

/// <summary>
///     Reads the stored columns of the window, oldest first, and cuts the answer at <see cref="OrderBookMapWindow.MaxColumns" />; the
///     values go as whole units of the quote asset.
/// </summary>
internal sealed class GetOrderBookMapQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection)
    : IRequestHandler<GetOrderBookMapQuery, OrderBookMapInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    public async Task<OrderBookMapInternal> Handle(GetOrderBookMapQuery request, CancellationToken cancellationToken)
    {
        // One column over the limit tells that the window holds more, and is where the rest starts.
        OrderBookMapColumnDb[] rows =
        [
            .. await connection.QueryAsync<OrderBookMapColumnDb>(
                GetOrderBookMapQueries.Columns(request.InstrumentId, request.Window, OrderBookMapWindow.MaxColumns + 1, cancellationToken))
        ];

        // Only an instrument of the catalog has columns, so the catalog is asked only when none came.
        if (rows.Length == 0 && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        return new OrderBookMapInternal(
            OrderBookMapGrid.Step,
            [.. rows.Take(OrderBookMapWindow.MaxColumns).Select(ToInternal)],
            rows.Length > OrderBookMapWindow.MaxColumns ? rows[^1].Time : null);
    }

    private static OrderBookMapColumnInternal ToInternal(OrderBookMapColumnDb row)
    {
        return new OrderBookMapColumnInternal(row.Time, row.Samples, row.BidFrom, Whole(row.Bids), row.AskFrom, Whole(row.Asks));
    }

    private static long[] Whole(float[] values)
    {
        return [.. values.Select(value => (long)Math.Round(value, MidpointRounding.AwayFromZero))];
    }
}