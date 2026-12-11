using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

/// <summary>
///     Reads the stored minutes of the window as they are, oldest first, or, when the window has an interval, their means by the
///     interval weighted by their samples; it cuts the answer at <see cref="PointWindow.MaxPoints" /> rows.
/// </summary>
internal sealed class GetOrderBookMinutesQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection)
    : IRequestHandler<GetOrderBookMinutesQuery, OrderBookMinutesInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    public async Task<OrderBookMinutesInternal> Handle(GetOrderBookMinutesQuery request, CancellationToken cancellationToken)
    {
        // One row over the limit tells that the window holds more, and is where the rest starts.
        CommandDefinition query = request.Window.Interval is { } interval
            ? GetOrderBookMinutesQueries.Intervals(request.InstrumentId, request.Window, interval, PointWindow.MaxPoints + 1, cancellationToken)
            : GetOrderBookMinutesQueries.Minutes(request.InstrumentId, request.Window, PointWindow.MaxPoints + 1, cancellationToken);
        OrderBookMinuteDb[] rows = [.. await connection.QueryAsync<OrderBookMinuteDb>(query)];

        // Only an instrument of the catalog has minutes, so the catalog is asked only when none came.
        if (rows.Length == 0 && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        return new OrderBookMinutesInternal(
            [.. rows.Take(PointWindow.MaxPoints).Select(ToInternal)],
            rows.Length > PointWindow.MaxPoints ? rows[^1].Time : null);
    }

    private static OrderBookMinuteInternal ToInternal(OrderBookMinuteDb row)
    {
        double?[] bids = [row.Bid0, row.Bid1, row.Bid2, row.Bid3, row.Bid4];
        double?[] asks = [row.Ask0, row.Ask1, row.Ask2, row.Ask3, row.Ask4];

        return new OrderBookMinuteInternal(
            row.Time,
            row.Samples,
            row.Spread,
            row.BuySlippage,
            row.SellSlippage,
            row.BidReach,
            row.AskReach,
            [.. OrderBookSample.BandPercents.Select((percent, band) => new OrderBookBandInternal(percent, bids[band], asks[band]))]);
    }
}