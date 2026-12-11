using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMinutes;

internal sealed class SaveOrderBookMinutesCommandHandler(IOrderBookMinuteRepository minutes) : IRequestHandler<SaveOrderBookMinutesCommand>
{
    public async Task Handle(SaveOrderBookMinutesCommand request, CancellationToken cancellationToken)
    {
        await minutes.SaveAsync(request.Minutes, cancellationToken);
    }
}