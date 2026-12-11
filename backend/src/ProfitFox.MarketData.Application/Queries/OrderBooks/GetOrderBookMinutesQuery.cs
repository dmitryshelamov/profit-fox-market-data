using MediatR;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     The minutes of the order book storage holds for the instrument in the window, or with an interval their means by the interval,
///     each value weighted by the samples of its minutes; it loads nothing. An instrument whose book is not collected has no minutes.
/// </summary>
public sealed record GetOrderBookMinutesQuery(Guid InstrumentId, PointWindow Window) : IRequest<OrderBookMinutesInternal>;