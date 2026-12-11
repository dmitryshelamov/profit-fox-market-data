namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     What a collected order book shows at one moment, a whole second of UTC: its best prices. A book with a side empty gives no
///     sample.
/// </summary>
public sealed record OrderBookSample
{
    public DateTimeOffset Time { get; }

    /// <summary>
    ///     The best price to buy at: the highest one of the buy orders.
    /// </summary>
    public decimal Bid { get; }

    /// <summary>
    ///     The best price to sell at: the lowest one of the sell orders.
    /// </summary>
    public decimal Ask { get; }

    /// <summary>
    ///     Halfway between the best prices.
    /// </summary>
    public decimal Mid => (Bid + Ask) / 2;

    public OrderBookSample(DateTimeOffset time, decimal bid, decimal ask)
    {
        Time = time;
        Bid = bid;
        Ask = ask;
    }
}