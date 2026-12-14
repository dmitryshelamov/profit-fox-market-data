using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

internal sealed class GetTradeProfileQueryHandler : IRequestHandler<GetTradeProfileQuery, TradeProfileInternal>
{
    public Task<TradeProfileInternal> Handle(GetTradeProfileQuery request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new TradeProfileInternal(CoveredShare: 0m, []));
    }
}