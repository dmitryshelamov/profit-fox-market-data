namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     A minute of an order book, or an interval of them: how many samples of the collected book it has and the mean of each value
///     over the samples it was in; null when it was in none, as the depth of a band wider than the reach of its side.
/// </summary>
public sealed record OrderBookMinuteInternal(
    DateTimeOffset Time,
    int Samples,
    double? Spread,
    double? BuySlippage,
    double? SellSlippage,
    double? BidReach,
    double? AskReach,
    IReadOnlyList<OrderBookBandInternal> Bands);