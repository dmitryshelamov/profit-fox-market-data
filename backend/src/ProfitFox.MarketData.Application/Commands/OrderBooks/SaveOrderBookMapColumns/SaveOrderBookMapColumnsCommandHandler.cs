using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMapColumns;

internal sealed class SaveOrderBookMapColumnsCommandHandler(IOrderBookMapRepository maps) : IRequestHandler<SaveOrderBookMapColumnsCommand>
{
    public async Task Handle(SaveOrderBookMapColumnsCommand request, CancellationToken cancellationToken)
    {
        await maps.SaveAsync(request.Columns, cancellationToken);
    }
}