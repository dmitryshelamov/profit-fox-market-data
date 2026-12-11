using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     A message of the order book of a linear contract of Bybit as its stream told it: a snapshot of the whole book or a change of it,
///     and when Bybit sent it. A level of a change with a size of zero is taken out of the book.
/// </summary>
public sealed record BybitOrderBookUpdate(
    string Symbol,
    bool IsSnapshot,
    DateTimeOffset Time,
    IReadOnlyList<OrderBookLevel> Bids,
    IReadOnlyList<OrderBookLevel> Asks);