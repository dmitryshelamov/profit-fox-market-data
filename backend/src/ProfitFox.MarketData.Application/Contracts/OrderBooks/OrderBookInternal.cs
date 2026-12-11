namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     The order book of an instrument now: the time of the sample its values are of, the best prices, the spread, the slippage of a market
///     buy and sell of 1000 of the quote asset, the reach of a side not visible whole, the depth in <see cref="Bands" />, the threshold of a
///     wall and the walls that stand, from the farthest ask to the farthest bid. A book that is not collected, or an instrument that has
///     none, gives no time, no values, no bands and no walls.
/// </summary>
public sealed record OrderBookInternal(
    DateTimeOffset? Time,
    decimal? Bid,
    decimal? Ask,
    double? Spread,
    double? BuySlippage,
    double? SellSlippage,
    double? BidReach,
    double? AskReach,
    IReadOnlyList<OrderBookBandInternal> Bands,
    decimal? WallThreshold,
    IReadOnlyList<WallInternal> Walls)
{
    /// <summary>
    ///     The answer for a book that is not collected or an instrument that has none.
    /// </summary>
    public static OrderBookInternal None { get; } = new OrderBookInternal(
        Time: null,
        Bid: null,
        Ask: null,
        Spread: null,
        BuySlippage: null,
        SellSlippage: null,
        BidReach: null,
        AskReach: null,
        [],
        WallThreshold: null,
        []);
}