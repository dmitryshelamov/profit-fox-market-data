using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

internal sealed class GetLargeTradesQueryHandler : IRequestHandler<GetLargeTradesQuery, LargeTradesInternal>
{
    public Task<LargeTradesInternal> Handle(GetLargeTradesQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new LargeTradesInternal([], Next: null));
    }
}