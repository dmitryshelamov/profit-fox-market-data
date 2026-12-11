using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     The order book of a pair as Bybit gave it on request: every level up to the depth asked for, the best first, and the time Bybit
///     took it at.
/// </summary>
public sealed record BybitOrderBookSnapshot(DateTimeOffset Time, IReadOnlyList<OrderBookLevel> Bids, IReadOnlyList<OrderBookLevel> Asks);