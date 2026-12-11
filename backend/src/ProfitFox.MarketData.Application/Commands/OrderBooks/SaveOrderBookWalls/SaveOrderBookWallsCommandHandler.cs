using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookWalls;

internal sealed class SaveOrderBookWallsCommandHandler(IOrderBookWallRepository walls) : IRequestHandler<SaveOrderBookWallsCommand>
{
    public async Task Handle(SaveOrderBookWallsCommand request, CancellationToken cancellationToken)
    {
        await walls.SaveAsync(request.Walls, request.SavedAt, cancellationToken);
    }
}