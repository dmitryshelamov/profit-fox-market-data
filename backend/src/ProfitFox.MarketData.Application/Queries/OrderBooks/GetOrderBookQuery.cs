using MediatR;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     The order book of the instrument now: for a perpetual contract of Bybit quoted in USDT, its last sample with the threshold and the
///     walls that stand, read from memory; for any other instrument, nothing.
/// </summary>
public sealed record GetOrderBookQuery(Guid InstrumentId) : IRequest<OrderBookInternal>;