namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     A column of the map of an order book: its period starts at <see cref="Time" /> and had <see cref="Samples" /> samples, and each side
///     tells, row by row up from its first row, what its levels in the row were worth on average, in whole units of the quote asset. Row
///     <c>n</c> holds the prices from 1.001 to the power of <c>n</c> to 1.001 to the power of <c>n + 1</c>.
/// </summary>
public sealed record OrderBookMapColumnInternal(
    DateTimeOffset Time,
    int Samples,
    int BidFrom,
    IReadOnlyList<long> Bids,
    int AskFrom,
    IReadOnlyList<long> Asks);