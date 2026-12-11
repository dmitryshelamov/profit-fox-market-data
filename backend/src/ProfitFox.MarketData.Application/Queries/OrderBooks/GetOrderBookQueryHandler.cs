using MediatR;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

internal sealed class GetOrderBookQueryHandler(IInstrumentRepository instruments, ILiveOrderBooks books) : IRequestHandler<GetOrderBookQuery, OrderBookInternal>
{
    public Task<OrderBookInternal> Handle(GetOrderBookQuery request, CancellationToken cancellationToken)
    {
        _ = (instruments, books);

        throw new NotImplementedException();
    }
}