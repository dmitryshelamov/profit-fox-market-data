using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.SaveLargeTrades;

internal sealed class SaveLargeTradesCommandHandler(ILargeTradeRepository trades) : IRequestHandler<SaveLargeTradesCommand>
{
    public async Task Handle(SaveLargeTradesCommand request, CancellationToken cancellationToken)
    {
        await trades.SaveAsync(request.Trades, cancellationToken);
    }
}