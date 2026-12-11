using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

/// <summary>
///     Reads the stored columns of the window.
/// </summary>
internal sealed class GetOrderBookMapQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection)
    : IRequestHandler<GetOrderBookMapQuery, OrderBookMapInternal>
{
    public Task<OrderBookMapInternal> Handle(GetOrderBookMapQuery request, CancellationToken cancellationToken)
    {
        _ = (instruments, connection);

        throw new NotImplementedException();
    }
}