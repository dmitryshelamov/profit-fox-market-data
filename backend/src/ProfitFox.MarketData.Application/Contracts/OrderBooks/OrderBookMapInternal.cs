namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     The columns of the map of an order book in a window, oldest first, on rows <see cref="Step" /> of the price wide. When the window
///     holds more than an answer gives, <see cref="ContinueFrom" /> is the time of the first column left out; null otherwise.
/// </summary>
public sealed record OrderBookMapInternal(decimal Step, IReadOnlyList<OrderBookMapColumnInternal> Columns, DateTimeOffset? ContinueFrom);