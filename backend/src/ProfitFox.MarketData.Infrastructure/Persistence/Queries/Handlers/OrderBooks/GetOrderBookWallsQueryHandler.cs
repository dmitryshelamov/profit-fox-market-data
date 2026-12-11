using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Contracts.OrderBooks.Converters;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

/// <summary>
///     Reads the stored walls that stood in the window, from the latest start back, and cuts the answer at
///     <see cref="WallWindow.MaxWalls" />, with the cursor of the last one given when more are left. The duration of an open wall counts
///     up to the clock of the app.
/// </summary>
internal sealed class GetOrderBookWallsQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection, TimeProvider time)
    : IRequestHandler<GetOrderBookWallsQuery, OrderBookWallsInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    public async Task<OrderBookWallsInternal> Handle(GetOrderBookWallsQuery request, CancellationToken cancellationToken)
    {
        // One row over the limit tells that the window holds more.
        WallDb[] rows =
        [
            .. await connection.QueryAsync<WallDb>(
                GetOrderBookWallsQueries.Walls(request.InstrumentId, request.Window, time.GetUtcNow(), WallWindow.MaxWalls + 1, cancellationToken))
        ];

        // Only an instrument of the catalog has walls, so the catalog is asked only when none came.
        if (rows.Length == 0 && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        Wall[] walls = [.. rows.Take(WallWindow.MaxWalls).Select(row => ToDomain(request.InstrumentId, row))];
        string? next = rows.Length > WallWindow.MaxWalls ? new WallCursor(walls[^1].StartedAt, walls[^1].Side, walls[^1].Price).ToString() : null;

        return new OrderBookWallsInternal([.. walls.Select(wall => wall.ToInternal())], next);
    }

    // Storage keeps what the trades filled, which is all a read tells of them.
    private static Wall ToDomain(Guid instrumentId, WallDb row)
    {
        return new Wall(
            instrumentId,
            Enum.Parse<OrderBookSide>(row.Side),
            row.Price,
            row.StartedAt,
            row.EndedAt,
            row.End is null ? null : Enum.Parse<WallEnd>(row.End),
            row.Placed,
            row.Remaining,
            row.Filled,
            row.Fills,
            row.Threshold);
    }
}