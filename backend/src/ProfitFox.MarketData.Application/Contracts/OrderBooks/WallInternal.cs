namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     A wall of an order book: its side, <c>bid</c> or <c>ask</c>, its price, when it started and ended, null while it stands, and how:
///     <c>filled</c>, <c>cancelled</c>, <c>outOfView</c> or <c>lost</c>. The sizes are in the base asset: what was placed on the level,
///     what remains, what the trades filled, what was cancelled, and how many trades filled it.
/// </summary>
public sealed record WallInternal(
    string Side,
    decimal Price,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string? End,
    decimal Placed,
    decimal Remaining,
    decimal Filled,
    decimal Cancelled,
    int Fills);