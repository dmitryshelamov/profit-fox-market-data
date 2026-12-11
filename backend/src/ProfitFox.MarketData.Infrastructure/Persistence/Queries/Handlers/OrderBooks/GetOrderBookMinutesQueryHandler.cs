using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

/// <summary>
///     Reads the stored minutes of the window.
/// </summary>
internal sealed class GetOrderBookMinutesQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection)
    : IRequestHandler<GetOrderBookMinutesQuery, OrderBookMinutesInternal>
{
    public Task<OrderBookMinutesInternal> Handle(GetOrderBookMinutesQuery request, CancellationToken cancellationToken)
    {
        _ = (instruments, connection);

        throw new NotImplementedException();
    }
}