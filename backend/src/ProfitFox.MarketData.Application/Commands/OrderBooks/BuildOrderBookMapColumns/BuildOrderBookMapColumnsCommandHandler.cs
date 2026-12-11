using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.BuildOrderBookMapColumns;

internal sealed class BuildOrderBookMapColumnsCommandHandler(IOrderBookMapRepository maps) : IRequestHandler<BuildOrderBookMapColumnsCommand>
{
    public Task Handle(BuildOrderBookMapColumnsCommand request, CancellationToken cancellationToken)
    {
        _ = maps;

        throw new NotImplementedException();
    }
}