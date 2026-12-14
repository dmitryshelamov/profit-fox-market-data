using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.SaveTradePriceMinutes;

internal sealed class SaveTradePriceMinutesCommandHandler(ITradePriceMinuteRepository minutes) : IRequestHandler<SaveTradePriceMinutesCommand>
{
    public async Task Handle(SaveTradePriceMinutesCommand request, CancellationToken cancellationToken)
    {
        await minutes.SaveAsync(request.Minutes, cancellationToken);
    }
}