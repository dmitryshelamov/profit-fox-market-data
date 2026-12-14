using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

internal sealed class GetLargeTradeCandlesQueryHandler : IRequestHandler<GetLargeTradeCandlesQuery, LargeTradeCandlesInternal>
{
    public Task<LargeTradeCandlesInternal> Handle(GetLargeTradeCandlesQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new LargeTradeCandlesInternal([]));
    }
}