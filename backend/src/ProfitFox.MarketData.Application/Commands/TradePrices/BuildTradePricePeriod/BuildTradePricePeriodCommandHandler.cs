using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.BuildTradePricePeriod;

internal sealed class BuildTradePricePeriodCommandHandler(ITradePricePeriodRepository periods) : IRequestHandler<BuildTradePricePeriodCommand>
{
    public async Task Handle(BuildTradePricePeriodCommand request, CancellationToken cancellationToken)
    {
        await periods.BuildAsync(request.Period, request.Time, cancellationToken);
    }
}