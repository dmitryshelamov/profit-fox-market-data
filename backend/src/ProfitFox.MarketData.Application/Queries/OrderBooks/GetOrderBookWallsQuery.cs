using MediatR;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     The walls storage holds of the order book of the instrument that stood in the window, from the latest start back; it loads nothing.
///     Storage holds the walls that stood five minutes or more, for 90 days from their start.
/// </summary>
public sealed record GetOrderBookWallsQuery(Guid InstrumentId, WallWindow Window) : IRequest<OrderBookWallsInternal>;