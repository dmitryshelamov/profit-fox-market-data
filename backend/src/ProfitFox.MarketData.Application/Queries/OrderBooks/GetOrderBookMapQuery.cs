using MediatR;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     The columns of the map of the order book of the instrument storage holds in the window, oldest first; it loads nothing. The column
///     of a period that goes on is not stored, so it is not given.
/// </summary>
public sealed record GetOrderBookMapQuery(Guid InstrumentId, OrderBookMapWindow Window) : IRequest<OrderBookMapInternal>;