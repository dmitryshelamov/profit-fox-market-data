using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

internal sealed class GetLargeTradeSumsQueryHandler : IRequestHandler<GetLargeTradeSumsQuery, LargeTradeSumsInternal>
{
    public Task<LargeTradeSumsInternal> Handle(GetLargeTradeSumsQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new LargeTradeSumsInternal([]));
    }
}