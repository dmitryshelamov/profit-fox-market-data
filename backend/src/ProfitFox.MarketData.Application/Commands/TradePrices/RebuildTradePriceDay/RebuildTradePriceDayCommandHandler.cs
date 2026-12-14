using MediatR;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;

internal sealed class RebuildTradePriceDayCommandHandler : IRequestHandler<RebuildTradePriceDayCommand, RebuildTradePriceDayResult>
{
    public Task<RebuildTradePriceDayResult> Handle(RebuildTradePriceDayCommand request, CancellationToken cancellationToken)
    {
        return Task.FromResult(RebuildTradePriceDayResult.NothingLeft);
    }
}