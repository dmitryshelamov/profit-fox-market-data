using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.AddTradePriceCoverage;

internal sealed class AddTradePriceCoverageCommandHandler(ITradePriceCoverageRepository coverage) : IRequestHandler<AddTradePriceCoverageCommand>
{
    public async Task Handle(AddTradePriceCoverageCommand request, CancellationToken cancellationToken)
    {
        await coverage.AddAsync(request.Covered, cancellationToken);
    }
}