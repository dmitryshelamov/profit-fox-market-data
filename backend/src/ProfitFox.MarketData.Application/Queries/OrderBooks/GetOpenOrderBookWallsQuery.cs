using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     The walls of every instrument storage holds as open, each with when it was saved the last time: what the collection of order books
///     goes on with after a start.
/// </summary>
public sealed record GetOpenOrderBookWallsQuery : IRequest<IReadOnlyList<StoredWall>>;