using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookWalls;

/// <summary>
///     Stores the walls that changed since their last save, as they are now, all together; a stored wall is replaced. A wall comes
///     once.
/// </summary>
public sealed record SaveOrderBookWallsCommand(IReadOnlyCollection<Wall> Walls, DateTimeOffset SavedAt) : IRequest;