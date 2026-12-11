using MediatR;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

internal sealed class GetOpenOrderBookWallsQueryHandler(IOrderBookWallRepository walls) : IRequestHandler<GetOpenOrderBookWallsQuery, IReadOnlyList<StoredWall>>
{
    public Task<IReadOnlyList<StoredWall>> Handle(GetOpenOrderBookWallsQuery request, CancellationToken cancellationToken)
    {
        return walls.GetOpenAsync(cancellationToken);
    }
}