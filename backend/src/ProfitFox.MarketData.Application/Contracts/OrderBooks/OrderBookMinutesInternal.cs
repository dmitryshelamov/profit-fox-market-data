namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     The stored minutes of an order book in a window, oldest first. When the window holds more than an answer gives,
///     <see cref="ContinueFrom" /> is the time of the first minute left out, to ask the rest from; null when the answer gives all of
///     them.
/// </summary>
public sealed record OrderBookMinutesInternal(IReadOnlyList<OrderBookMinuteInternal> Minutes, DateTimeOffset? ContinueFrom);