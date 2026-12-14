using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

internal sealed class GetFootprintQueryHandler : IRequestHandler<GetFootprintQuery, FootprintInternal>
{
    public Task<FootprintInternal> Handle(GetFootprintQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new FootprintInternal([]));
    }
}