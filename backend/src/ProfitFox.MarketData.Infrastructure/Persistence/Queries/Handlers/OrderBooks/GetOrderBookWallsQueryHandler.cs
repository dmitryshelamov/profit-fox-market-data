using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

/// <summary>
///     Reads the stored walls of the window.
/// </summary>
internal sealed class GetOrderBookWallsQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection, TimeProvider time)
    : IRequestHandler<GetOrderBookWallsQuery, OrderBookWallsInternal>
{
    public Task<OrderBookWallsInternal> Handle(GetOrderBookWallsQuery request, CancellationToken cancellationToken)
    {
        _ = (instruments, connection, time);

        throw new NotImplementedException();
    }
}